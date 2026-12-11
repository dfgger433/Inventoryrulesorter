using System;
using System.Collections.Generic;
using ParameterExpression = System.Linq.Expressions.ParameterExpression;
using LabelTarget = System.Linq.Expressions.LabelTarget;
using Acornima;
using Acornima.Ast;
using Expr = System.Linq.Expressions.Expression;
using JsExpression = Acornima.Ast.Expression;

namespace InventoryRuleSorter;

/// <summary>A JavaScript membership rule evaluated for individual inventory snapshots.</summary>
/// <remarks>Rule files and the in-game editor use <c>function matches(item, context)</c>.
/// The constructor also accepts V1 function bodies for existing programmatic callers.</remarks>
public sealed class DynamicTagCondition
{
    private readonly Func<Func<string, bool>, bool>? predicate;
    private readonly JavaScriptRule? javaScript;
    internal bool UsesItemSnapshot => javaScript != null;
    internal string EditorSource => UsesItemSnapshot ? Script : BlockGraphFile.Executable(Script);
    internal readonly IReadOnlyDictionary<string, RegexItemFilter> RegexFilters;

    /// <summary>Compiles a rule for a custom tag or sorting group.</summary>
    /// <param name="script">A matches function, or a V1 function body for an in-memory client.</param>
    public DynamicTagCondition(string script) : this(script, allowLegacy: true) { }

    /// <summary>Compiles a standard JavaScript rule from the editor or a rule file.</summary>
    /// <param name="script">JavaScript source defining a synchronous matches function that returns a boolean.</param>
    /// <returns>The compiled condition with the supplied source preserved.</returns>
    public static DynamicTagCondition FromJavaScript(string script) => new(script, allowLegacy: false);

    private DynamicTagCondition(string script, bool allowLegacy)
    {
        Script = script ?? throw new ArgumentNullException(nameof(script));
        if (!allowLegacy || !LegacyRuleSource.IsRetired(script))
        {
            javaScript = JavaScriptRule.Compile(script);
            References = javaScript.References;
            RegexFilters = EmptyFilters;
            return;
        }

        string executable = BlockGraphFile.Executable(script);
        if (executable.Length > 16384) throw Failure(Position.From(1, 0), "Script exceeds 16384 UTF-16 characters.");
        var compiler = new Compiler();
        predicate = compiler.Compile(executable);
        References = compiler.Tokens.AsReadOnly();
        RegexFilters = compiler.RegexFilters;
    }

    /// <summary>Gets the original source, including whitespace and comments.</summary>
    public string Script { get; }

    /// <summary>Gets distinct, statically known lookup tokens from all branches in source order.</summary>
    public IReadOnlyList<string> References { get; }

    private static readonly IReadOnlyDictionary<string, RegexItemFilter> EmptyFilters = new Dictionary<string, RegexItemFilter>();

    internal bool Evaluate(ItemInfo item, Func<string, bool> lookup) => javaScript != null ? javaScript.Evaluate(item, lookup) : Evaluate(lookup);

    // V1 conditions depend exclusively on named lookups. A JS matches function also needs the snapshot.
    internal bool Evaluate(Func<string, bool> lookup)
    {
        if (predicate == null) throw new InvalidOperationException("This rule needs an item snapshot.");
        return predicate(lookup ?? throw new ArgumentNullException(nameof(lookup)));
    }

    private static ArgumentException Failure(Position position, string message) =>
        new ArgumentException($"JavaScript line {position.Line}, column {position.Column + 1}: {message}", "script");

    private sealed class Compiler
    {
        private static readonly HashSet<string> Builtins = new HashSet<string>(StringComparer.Ordinal)
            { "quality", "hasQuality", "role", "tag", "group", "rule", "ruleGroup", "matches", "textIds", "regex" };
        private static readonly HashSet<string> Fields = new HashSet<string>(Enum.GetNames(typeof(RuleMatchField)), StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string, RegexItemFilter> RegexFilters = new(StringComparer.Ordinal);
        internal readonly List<string> Tokens = new List<string>();
        private readonly ParameterExpression lookup = Expr.Parameter(typeof(Func<string, bool>), "lookup");
        private readonly LabelTarget result = Expr.Label(typeof(bool), "result");
        private readonly Dictionary<string, ParameterExpression> locals = new Dictionary<string, ParameterExpression>(StringComparer.Ordinal);
        private int tokenCount;

        internal Func<Func<string, bool>, bool> Compile(string script)
        {
            // Parse as strict JavaScript, with exactly the return permission of a function body.
            var parser = new Parser(new ParserOptions
            {
                EcmaVersion = EcmaVersion.ES2015,
                AllowReturnOutsideFunction = true,
                OnToken = LimitTokens,
            });
            Script root;
            try { root = parser.ParseScript(script, strict: true); }
            catch (ParseErrorException ex)
            {
                throw new ArgumentException($"JavaScript line {ex.LineNumber}, column {ex.Column + 1}: {ex.Description}", "script", ex);
            }
            catch (InsufficientExecutionStackException ex)
            {
                throw new ArgumentException("JavaScript line 1, column 1: script is too deeply nested.", "script", ex);
            }
            var body = Block(root.Body, 0, out bool returns);
            if (!returns) throw Failure(root.Location.End, "Every path must return a boolean.");
            return Expr.Lambda<Func<Func<string, bool>, bool>>(
                Expr.Block(body, Expr.Label(result, Expr.Constant(false))), lookup).Compile();
        }

        private void LimitTokens(in Token token)
        {
            if (++tokenCount > 512) throw Failure(token.Location.Start, "Script exceeds 512 JavaScript tokens.");
        }

        private static void CheckDepth(Node node, int depth)
        {
            if (depth > 48) throw Failure(node.Location.Start, "Expression or statement nesting exceeds 48 levels.");
        }

        private Expr Block(in NodeList<Statement> body, int depth, out bool returns)
        {
            var declared = new List<ParameterExpression>();
            var statements = new List<Expr>();
            returns = false;
            foreach (var statement in body)
            {
                var expression = Statement(statement, depth, declared, out bool finishes);
                statements.Add(expression);
                returns |= finishes;
            }
            foreach (var variable in declared) locals.Remove(variable.Name!);
            return Expr.Block(typeof(void), declared, statements);
        }

        private Expr Statement(Statement node, int depth, List<ParameterExpression> declared, out bool returns)
        {
            CheckDepth(node, depth);
            returns = false;
            switch (node)
            {
                case EmptyStatement _: return Expr.Empty();
                case BlockStatement block: return Block(block.Body, depth + 1, out returns);
                case ReturnStatement ret when ret.Argument != null:
                    returns = true;
                    return Expr.Return(result, Value(ret.Argument, depth + 1));
                case ReturnStatement _: throw Failure(node.Location.Start, "A return value must be boolean.");
                case IfStatement branch:
                    var test = Value(branch.Test, depth + 1);
                    var yes = Statement(branch.Consequent, depth + 1, declared, out bool yesReturns);
                    if (branch.Alternate == null) return Expr.IfThen(test, yes);
                    var no = Statement(branch.Alternate, depth + 1, declared, out bool noReturns);
                    returns = yesReturns && noReturns;
                    return Expr.IfThenElse(test, yes, no);
                case VariableDeclaration decl when decl.Kind is VariableDeclarationKind.Const or VariableDeclarationKind.Let:
                    var assignments = new List<Expr>();
                    foreach (var item in decl.Declarations)
                    {
                        if (item.Id is not Identifier id || item.Init == null)
                            throw Failure(item.Location.Start, "Use const/let with a name and a boolean initializer.");
                        if (Builtins.Contains(id.Name) || locals.ContainsKey(id.Name))
                            throw Failure(id.Location.Start, $"Local '{id.Name}' cannot shadow a built-in or local.");
                        var initializer = Value(item.Init, depth + 1);
                        var variable = Expr.Variable(typeof(bool), id.Name);
                        locals.Add(id.Name, variable);
                        declared.Add(variable);
                        assignments.Add(Expr.Assign(variable, initializer));
                    }
                    return Expr.Block(typeof(void), assignments);
                default: throw Failure(node.Location.Start, $"Unsupported statement: {node.TypeText}.");
            }
        }

        private Expr Value(JsExpression node, int depth)
        {
            CheckDepth(node, depth);
            switch (node)
            {
                case BooleanLiteral boolean: return Expr.Constant(boolean.Value);
                case Identifier id when locals.TryGetValue(id.Name, out var variable): return variable;
                case Identifier id: throw Failure(id.Location.Start, $"Unknown or uninitialized boolean local '{id.Name}'.");
                case UnaryExpression unary when unary.Operator == Operator.LogicalNot:
                    return Expr.Not(Value(unary.Argument, depth + 1));
                case BinaryExpression binary when binary.Operator is Operator.LogicalAnd or Operator.LogicalOr or Operator.StrictEquality or Operator.StrictInequality:
                    var left = Value(binary.Left, depth + 1);
                    var right = Value(binary.Right, depth + 1);
                    return binary.Operator switch
                    {
                        Operator.LogicalAnd => Expr.AndAlso(left, right), Operator.LogicalOr => Expr.OrElse(left, right),
                        Operator.StrictEquality => Expr.Equal(left, right), _ => Expr.NotEqual(left, right),
                    };
                case ConditionalExpression conditional:
                    return Expr.Condition(Value(conditional.Test, depth + 1), Value(conditional.Consequent, depth + 1), Value(conditional.Alternate, depth + 1));
                case CallExpression call when !call.Optional && call.Callee is Identifier builtin && Builtins.Contains(builtin.Name):
                    if (builtin.Name == "regex") return RegexCall(call);
                    string token = TokenFor(call, builtin.Name);
                    if (seen.TryGetValue(token, out string? canonical)) token = canonical;
                    else { seen.Add(token); Tokens.Add(token); }
                    return Expr.Invoke(lookup, Expr.Constant(token));
                default: throw Failure(node.Location.Start, $"Expected a boolean expression, local, or built-in predicate; found {node.TypeText}.");
            }
        }

        private static string Literal(CallExpression call, int index, string function) =>
            call.Arguments[index] is StringLiteral literal ? literal.Value :
                throw Failure(call.Arguments[index].Location.Start, $"{function} requires fixed string literals.");

        private Expr RegexCall(CallExpression call)
        {
            if (call.Arguments.Count is not (1 or 2))
                throw Failure(call.Location.Start, "regex expects a pattern and an optional field name.");
            string pattern = Literal(call, 0, "regex");
            RuleMatchField? field = null;
            if (call.Arguments.Count == 2)
            {
                string scope = Literal(call, 1, "regex");
                try { field = RegexItemFilter.ParseScope(scope); }
                catch (ArgumentException ex) { throw Failure(call.Arguments[1].Location.Start, ex.Message); }
            }
            // The field is a closed vocabulary. Everything after its delimiter is the entire,
            // unmodified pattern, compared ordinally: e.g. \d and \D must never share a binding.
            string token = "regex:" + (field?.ToString() ?? "*") + ":" + pattern;
            if (!RegexFilters.ContainsKey(token))
            {
                try { RegexFilters.Add(token, new RegexItemFilter(pattern, field)); }
                catch (ArgumentException ex) { throw Failure(call.Arguments[0].Location.Start, ex.Message); }
                Tokens.Add(token);
            }
            return Expr.Invoke(lookup, Expr.Constant(token));
        }

        private static string TokenFor(CallExpression call, string function)
        {
            int count = function switch { "hasQuality" => 0, "ruleGroup" or "matches" => 2, _ => 1 };
            if (call.Arguments.Count != count) throw Failure(call.Location.Start, $"{function} expects {count} string argument(s).");
            if (count == 0) return "has:quality";
            if (function == "textIds") return "textIds:" + Literal(call, 0, function);
            string Arg(int index)
            {
                if (call.Arguments[index] is not StringLiteral literal || string.IsNullOrWhiteSpace(literal.Value))
                    throw Failure(call.Arguments[index].Location.Start, $"{function} requires fixed, nonblank string literals.");
                return literal.Value.Trim();
            }
            var name = Arg(0);
            if (function == "ruleGroup")
            {
                string group = Arg(1);
                if (name.Contains("/") || group.Contains("/")) throw Failure(call.Location.Start, "ruleGroup names cannot contain '/'.");
                return "rulegroup:" + name + "/" + group;
            }
            if (function == "matches")
            {
                if (!Fields.Contains(name) || !Enum.TryParse<RuleMatchField>(name, true, out var field) || field == RuleMatchField.CustomTag)
                    throw Failure(call.Arguments[0].Location.Start, "Unknown match field, or CustomTag (use group instead).");
                return "field:" + field + ":" + Arg(1);
            }
            if (function == "role")
            {
                name = name.ToLowerInvariant();
                if (name != "tool" && name != "material") throw Failure(call.Arguments[0].Location.Start, "role must be 'tool' or 'material'.");
            }
            return (function == "group" ? "custom" : function) + ":" + name;
        }
    }
}
