#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Acornima;
using Acornima.Ast;
using Jint;
using Jint.Native;
using Jint.Runtime;
using Jint.Runtime.Interop;
using Expr = System.Linq.Expressions.Expression;

namespace InventoryRuleSorter;

/// <summary>A prepared visual rule with a symmetric numeric scorer and an independent item classifier.</summary>
internal sealed class SimilarityScript
{
    private const int MaxDepth = 48;
    private const string ClassifierName = "classifyItem";
    private readonly Func<ItemFeatureDistance, ItemFeatureDistance, double> score;
    private readonly string[] fields;
    private readonly ToolPredicate? tool;
    private readonly ItemClassifier? classifier;

    private SimilarityScript(Func<ItemFeatureDistance, ItemFeatureDistance, double> score, HashSet<string> fields, ToolPredicate? tool, ItemClassifier? classifier = null)
    {
        this.score = score;
        this.fields = fields.ToArray();
        this.tool = tool;
        this.classifier = classifier;
    }

    internal static bool IsDefaultTool(ItemInfo item) => SortProfile.Empty.HasCustomTag(item, BuiltInTags.ToolPath);

    internal bool IsTool(ItemInfo item) => tool?.Evaluate(item) ?? IsDefaultTool(item);

    internal VisualItemKind? ClassifyItem(ItemInfo item, SortProfile profile) => classifier?.Evaluate(item, profile);

    internal bool HasItemClassifier => classifier != null;
    internal IReadOnlyList<string> References => classifier?.References ?? Array.Empty<string>();

    internal double Evaluate(ItemFeatureDistance left, ItemFeatureDistance right) => score(left, right);

    internal bool Equivalent(ItemFeatureDistance left, ItemFeatureDistance right)
    {
        foreach (string field in fields)
            if (left.Difference(right, field) != 0) return false;
        return true;
    }

    internal static SimilarityScript Compile(string script)
    {
        var root = Parse(script);
        var fields = new HashSet<string>(StringComparer.Ordinal);
        if (root.Body.Count == 1 && root.Body[0] is ReturnStatement { Argument: { } legacy })
        {
            // Disk loading filters this exact historical dialect. Do not broaden the API's bare-body
            // grammar to newer syntax that would slip past the disk format discriminator.
            if (!LegacyRuleSource.IsRetired(script)) throw Error(legacy, "Use function score(distance) for new JavaScript syntax.");
            var formula = CompileFormula(legacy, fields) ?? throw Error(legacy, "Expected a nonnegative weight expression in a legacy return body.");
            return new SimilarityScript(formula, fields, null);
        }

        var toolEntry = FindClassifier(root, "isTool");
        var itemEntry = FindClassifier(root, ClassifierName);
        if (itemEntry != null && toolEntry != null)
            throw Error(itemEntry, "Declare either classifyItem(item, context) or isTool(item).");
        var classifierEntry = itemEntry ?? toolEntry;
        var tool = toolEntry == null ? null : new ToolPredicate(script, toolEntry);
        var classifier = itemEntry == null ? null : new ItemClassifier(script, itemEntry);
        if (classifierEntry != null)
            root = (Script)root.UpdateWith(NodeList.From(root.Body.Where(statement => statement != classifierEntry)));
        FunctionDeclaration? entry = null;
        foreach (var statement in root.Body)
        {
            if (statement is FunctionDeclaration { Id.Name: "score" } function)
            {
                if (entry != null || function.Async || function.Generator || function.Params.Count != 1 ||
                    function.Params[0] is not Identifier { Name: "distance" })
                    throw Error(function, "Declare one ordinary function score(distance).");
                entry = function;
            }
            else if (statement is not (FunctionDeclaration or VariableDeclaration))
                throw Error(statement, "Expected function score(distance), helper declarations or local constants.");
        }
        if (entry == null) throw SortDiagnostic.Describe(Error(root, "Missing top-level function score(distance)."),
            "tag.missingFunction", "score(distance)");
        if (root.Body.Count == 1 && entry.Body.Body.Count == 1 && entry.Body.Body[0] is ReturnStatement { Argument: { } result })
        {
            var compiled = CompileFormula(result, fields);
            if (compiled != null) return new SimilarityScript(compiled, fields, tool, classifier);
        }

        Validate(root, entry, fields, new HashSet<string>(StringComparer.Ordinal), 0);
        if (classifierEntry != null)
        {
            // Preserve locations while removing the classifier from the per-pair JS wrapper.
            char[] source = script.ToCharArray();
            for (int i = classifierEntry.Start; i < classifierEntry.End; i++)
                if (source[i] is not ('\r' or '\n' or '\u2028' or '\u2029')) source[i] = ' ';
            script = new string(source);
        }
        var runtime = new ScriptRuntime(script, entry);
        return new SimilarityScript(runtime.Evaluate, fields, tool, classifier);
    }

    private static FunctionDeclaration? FindClassifier(Script root, string name)
    {
        string signature = name == ClassifierName ? "classifyItem(item, context)" : "isTool(item)";
        FunctionDeclaration? entry = null;
        foreach (var statement in root.Body)
        {
            if (statement is VariableDeclaration vars && vars.Declarations.Any(v => v.Id is Identifier id && id.Name == name))
                throw Error(statement, $"Declare {name} as function {signature}.");
            if (statement is not FunctionDeclaration function || function.Id?.Name != name) continue;
            if (entry != null || function.Async || function.Generator ||
                function.Params.Count != (name == ClassifierName ? 2 : 1) ||
                function.Params[0] is not Identifier { Name: "item" } ||
                (name == ClassifierName && function.Params[1] is not Identifier { Name: "context" }))
                throw Error(function, $"Declare one ordinary function {signature}.");
            entry = function;
        }
        return entry;
    }

    private static Script Parse(string script)
    {
        if (script == null) throw new FormatException("Similarity script is missing. Expected function score(distance).");
        if (script.Length > 16384) throw new FormatException("Similarity script exceeds 16384 UTF-16 characters.");
        int tokens = 0;
        var parser = new Parser(new ParserOptions
        {
            AllowReturnOutsideFunction = true, // Only the C# compatibility path accepts a single top-level return.
            PreserveParens = true,
            OnToken = (in Token token) =>
            {
                if (++tokens > 512) throw Error(token.Location.Start, "Similarity script exceeds 512 JavaScript tokens.");
            },
        });
        try { return parser.ParseScript(script, strict: true); }
        catch (ParseErrorException ex)
        {
            throw SortDiagnostic.Describe(new FormatException($"JavaScript line {ex.LineNumber}, column {ex.Column + 1}: {ex.Description}", ex),
                "tag.syntaxAt", ex.LineNumber, ex.Column + 1);
        }
        catch (InsufficientExecutionStackException ex) { throw new FormatException("Similarity script is too deeply nested.", ex); }
    }

    // Addition and multiplication of nonnegative values attain their maxima at the input maxima.
    // Unsupported syntax is not an error for a named function: Jint will check its actual result.
    private static Func<ItemFeatureDistance, ItemFeatureDistance, double>? CompileFormula(Expression value, HashSet<string> fields)
    {
        var left = Expr.Parameter(typeof(ItemFeatureDistance), "left");
        var right = Expr.Parameter(typeof(ItemFeatureDistance), "right");
        var formula = Bind(value, 0, out _);
        return formula == null ? null : Expr.Lambda<Func<ItemFeatureDistance, ItemFeatureDistance, double>>(formula, left, right).Compile();

        Expr? Bind(Expression node, int depth, out double maximum)
        {
            if (depth > MaxDepth) throw Error(node, "Expression nesting exceeds 48 levels.");
            maximum = 0;
            switch (node)
            {
                case ParenthesizedExpression group:
                    return Bind(group.Expression, depth + 1, out maximum);
                case NumericLiteral number:
                    maximum = CheckNumber(number, number.Value);
                    return Expr.Constant(number.Value);
                case CallExpression { Optional: false, Callee: Identifier { Name: "distance" } } call:
                    string field = Field(call);
                    fields.Add(field);
                    maximum = 1;
                    return Expr.Call(left, nameof(ItemFeatureDistance.Difference), null, right, Expr.Constant(field));
                case BinaryExpression binary when binary.Operator is Operator.Addition or Operator.Multiplication:
                    var first = Bind(binary.Left, depth + 1, out double firstMax);
                    var second = Bind(binary.Right, depth + 1, out double secondMax);
                    if (first == null || second == null) return null;
                    bool add = binary.Operator == Operator.Addition;
                    maximum = CheckNumber(binary, add ? firstMax + secondMax : firstMax * secondMax);
                    return add ? Expr.Add(first, second) : Expr.Multiply(first, second);
                default: return null;
            }
        }
    }

    // The same pair must always cost the same. Permit local numeric JS and ordinary functions,
    // but no ambient time/randomness, prototype mutation or dynamic field dependencies.
    private static void Validate(Node node, FunctionDeclaration entry, HashSet<string> fields, HashSet<string> names, int depth)
    {
        if (depth > MaxDepth) throw Error(node, "Script nesting exceeds 48 levels.");
        void Visit(Node child) => Validate(child, entry, fields, names, depth + 1);
        void Declare(Node? target)
        {
            if (target is not Identifier id || id.Name is "distance" or "Math" or "arguments" or "__fieldDistance")
                throw Error(target ?? node, "Expected a local name other than a reserved scorer binding.");
            names.Add(id.Name);
        }
        switch (node)
        {
            case Script or BlockStatement:
                names = new HashSet<string>(names, StringComparer.Ordinal);
                foreach (var statement in node.ChildNodes)
                {
                    if (statement is FunctionDeclaration fn) Declare(fn.Id);
                    if (statement is VariableDeclaration vars)
                        foreach (var variable in vars.Declarations) Declare(variable.Id);
                }
                break;
            case IFunction fn:
                if (fn.Async || fn.Generator) throw Error(node, "Use synchronous, non-generator helpers.");
                names = new HashSet<string>(names, StringComparer.Ordinal);
                if (fn.Id != null) Declare(fn.Id);
                foreach (var param in fn.Params)
                    if (ReferenceEquals(fn, entry)) names.Add("distance"); else Declare(param);
                Visit(fn.Body);
                return;
            case CallExpression { Optional: false, Callee: Identifier { Name: "distance" } } call when names.Contains("distance"):
                fields.Add(Field(call));
                return;
            case CallExpression { Optional: false, Callee: MemberExpression { Computed: false, Optional: false,
                    Object: Identifier { Name: "Math" }, Property: Identifier method } } math:
                if (method.Name is not ("abs" or "min" or "max" or "round" or "ceil" or "floor" or "trunc" or "sqrt" or "pow" or "hypot"))
                    throw Error(method, "Expected a supported deterministic Math function.");
                foreach (var arg in math.Arguments) Visit(arg);
                return;
            case Identifier id:
                if (id.Name == "distance" || !names.Contains(id.Name) && id.Name is not ("NaN" or "Infinity" or "undefined"))
                    throw Error(id, $"Unknown or restricted scorer binding '{id.Name}'.");
                return;
            case VariableDeclaration declaration when declaration.Kind != VariableDeclarationKind.Var:
            case VariableDeclarator:
            case CallExpression { Optional: false, Callee: Identifier }:
            case AssignmentExpression { Left: Identifier }:
            case UpdateExpression { Argument: Identifier }:
            case ParenthesizedExpression or BinaryExpression or UnaryExpression or ConditionalExpression:
            case ReturnStatement or IfStatement or WhileStatement or ExpressionStatement or EmptyStatement:
            case NumericLiteral or StringLiteral or BooleanLiteral or NullLiteral:
                break;
            default: throw Error(node, $"Unsupported in a deterministic numeric scorer: {node.TypeText}.");
        }
        foreach (var child in node.ChildNodes) Visit(child);
    }

    private static string Field(CallExpression call)
    {
        if (call.Arguments.Count != 1 || call.Arguments[0] is not StringLiteral field)
            throw Error(call, "distance expects one fixed field name, for example distance('Category').");
        if (!ItemFeatureDistance.Supports(field.Value)) throw Error(field, $"Unknown distance field '{field.Value}'.");
        return field.Value;
    }

    private sealed class ItemClassifier
    {
        private const string TagReference = "custom:";
        private readonly JavaScriptRule script;
        internal IReadOnlyList<string> References => script.References;
        private readonly FunctionDeclaration entry;
        private readonly ConditionalWeakTable<SortProfile, ConditionalWeakTable<ItemInfo, object>> results = new();

        internal ItemClassifier(string source, FunctionDeclaration entry)
        {
            this.entry = entry;
            try
            {
                string declaration = new string('\n', entry.Location.Start.Line - 1) +
                    new string(' ', entry.Location.Start.Column) + source.Substring(entry.Start, entry.End - entry.Start);
                script = JavaScriptRule.Compile(declaration, ClassifierName);
            }
            catch (ArgumentException ex) { throw new FormatException(ex.Message, ex); }
            if (script.References.Any(reference => !reference.StartsWith(TagReference, StringComparison.Ordinal)))
                throw Error(entry, "classifyItem supports context.group('tag name') lookups.");
        }

        internal VisualItemKind Evaluate(ItemInfo item, SortProfile profile)
        {
            var cache = results.GetOrCreateValue(profile);
            if (cache.TryGetValue(item, out var saved)) return (VisualItemKind)saved;

            JsValue value;
            try
            {
                value = script.EvaluateValue(item, reference => profile.HasCustomTag(item, reference.Substring(TagReference.Length)));
            }
            catch (ArgumentException ex) { throw new FormatException("classifyItem: " + ex.Message, ex); }
            VisualItemKind kind = (value.IsString() ? value.AsString() : null) switch
            {
                "equipment" => VisualItemKind.Equipment,
                "tool" => VisualItemKind.Tool,
                "container" => VisualItemKind.Container,
                "liquid-container" => VisualItemKind.LiquidContainer,
                "fallback" => VisualItemKind.Fallback,
                "material" => VisualItemKind.Material,
                "material-recipe" => VisualItemKind.MaterialRecipe,
                "vanilla" => VisualItemKind.Vanilla,
                "other" => VisualItemKind.Other,
                _ => throw Error(entry, "classifyItem must return 'equipment', 'tool', 'container', 'liquid-container', 'fallback', 'material-recipe', 'material', 'vanilla' or 'other'."),
            };
            return (VisualItemKind)cache.GetValue(item, _ => kind);
        }
    }

    private sealed class ToolPredicate
    {
        private readonly Prepared<Script> program;
        private readonly FunctionDeclaration entry;
        private readonly ConditionalWeakTable<ItemInfo, JsValue> results = new();
        private readonly ConditionalWeakTable<ItemInfo, JsValue>.CreateValueCallback classify;

        internal ToolPredicate(string source, FunctionDeclaration entry)
        {
            this.entry = entry;
            classify = EvaluateUncached;
            // Evaluating a function expression exposes neither the classifier nor its argument as a global.
            // The padding keeps diagnostics on the same source lines as the combined rule file.
            string expression = "(" + new string('\n', entry.Location.Start.Line - 1) +
                new string(' ', entry.Location.Start.Column) + source.Substring(entry.Start, entry.End - entry.Start) + ")";
            try { program = JavaScriptRule.Prepare(expression, "visual-similarity.js"); }
            catch (Exception ex) when (ex is JintException or ParseErrorException or InsufficientExecutionStackException)
            { throw new FormatException("JavaScript isTool compilation failed: " + ex.Message, ex); }
        }

        internal bool Evaluate(ItemInfo item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            return results.GetValue(item, classify).AsBoolean();
        }

        private JsValue EvaluateUncached(ItemInfo item)
        {
            // A first classification gets its own realm. Subsequent sorts, comparisons and outline
            // draws reuse the primitive boolean for as long as the immutable snapshot is alive.
            using var engine = JavaScriptRule.CreateEngine();
            try
            {
                var function = engine.Evaluate(program);
                var value = engine.Call(function, new[] { ScriptItemData.ToJsObject(engine, item) });
                if (!value.IsBoolean()) throw Error(entry, "isTool must return a boolean (true or false).");
                return value;
            }
            catch (JavaScriptException ex)
            { throw new FormatException($"JavaScript isTool line {ex.Location.Start.Line}, column {ex.Location.Start.Column + 1}: {ex.Message}", ex); }
            catch (Exception ex) when (ex is JintException or TimeoutException)
            { throw Error(entry, "JavaScript isTool execution stopped: " + ex.Message); }
        }
    }

    private sealed class ScriptRuntime
    {
        private readonly Engine engine = new(o =>
        {
            o.Strict().DisableStringCompilation().LimitRecursion(16).MaxStatements(512)
                .LimitMemory(1024 * 1024).TimeoutInterval(TimeSpan.FromMilliseconds(50));
            o.Constraints.StackOverflowGuard = true;
            o.AgentCanSuspend = false;
        });
        private readonly JsValue invoke;
        private readonly JsValue[] args;
        private readonly Node location;
        private ItemFeatureDistance? left, right;

        internal ScriptRuntime(string script, Node location)
        {
            this.location = location;
            // Fresh lexical bindings (including top-level helpers/constants) per pair, one realm per rule.
            // Keeping the wrapper prefix on the first line preserves source line numbers for JS errors.
            invoke = engine.Evaluate("(function(__fieldDistance){" + script + "\nreturn score(__fieldDistance); })");
            args = new JsValue[] { new ClrFunction(engine, "distance", (_, a) => left!.Difference(right!, a[0].AsString()), 1) };
        }

        internal double Evaluate(ItemFeatureDistance first, ItemFeatureDistance second)
        {
            lock (engine) // A rule can be shared across independent sorts; a Jint realm cannot.
            {
                left = first;
                right = second;
                try
                {
                    var value = engine.Call(invoke, args);
                    if (!value.IsNumber()) throw Error(location, "score must return a finite, nonnegative number.");
                    return CheckNumber(location, value.AsNumber());
                }
                catch (JavaScriptException ex) { throw new FormatException($"JavaScript line {ex.Location.Start.Line}: {ex.Message}", ex); }
                catch (Exception ex) when (ex is JintException or TimeoutException)
                { throw new FormatException("JavaScript scoring stopped: " + ex.Message, ex); }
                finally { left = right = null; }
            }
        }
    }

    private static double CheckNumber(Node node, double value) => value >= 0 && !double.IsInfinity(value) ? value :
        throw Error(node, "The score must be a finite, nonnegative number.");

    private static FormatException Error(Node node, string message) => Error(node.Location.Start, message);
    private static FormatException Error(Position at, string message) => SortDiagnostic.Describe(
        new FormatException($"JavaScript line {at.Line}, column {at.Column + 1}: {message}"), "tag.invalidAt", at.Line, at.Column + 1);
}
