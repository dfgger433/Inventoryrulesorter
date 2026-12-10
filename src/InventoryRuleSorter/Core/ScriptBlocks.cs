#nullable enable

using System;
using Acornima;
using Acornima.Ast;

namespace InventoryRuleSorter;

internal enum ScriptBlockKind { True, False, Predicate, And, Or, Not, If }

/// <summary>An immutable expression in the visual rule editor. Each operator has a fixed set of sockets.</summary>
internal sealed class ScriptBlock
{
    internal const int MaxLevels = 12;
    internal const int MaxBlocks = 64;
    private const int MaxScriptLength = 16384;
    private readonly ScriptBlock[] children;

    private ScriptBlock(ScriptBlockKind kind, ScriptPredicate? predicate, params ScriptBlock[] children)
    {
        Kind = kind;
        Predicate = predicate;
        this.children = children;
        Count = Levels = 1;
        foreach (ScriptBlock child in children)
        {
            Count += child.Count;
            Levels = Math.Max(Levels, 1 + child.Levels);
        }
        if (Levels > MaxLevels || Count > MaxBlocks)
            throw new ArgumentException($"A visual rule can have up to {MaxBlocks} blocks and {MaxLevels} levels.");
    }

    internal ScriptBlockKind Kind { get; }
    internal ScriptPredicate? Predicate { get; }
    internal int Count { get; }
    internal int Levels { get; }
    internal int ChildCount => children.Length;
    internal ScriptBlock ChildAt(int index) => children[index];

    internal static ScriptBlock Literal(bool value) => new(value ? ScriptBlockKind.True : ScriptBlockKind.False, null);
    internal static ScriptBlock Test(ScriptPredicate predicate) => new(ScriptBlockKind.Predicate,
        predicate ?? throw new ArgumentNullException(nameof(predicate)));
    internal static ScriptBlock And(ScriptBlock a, ScriptBlock b) => new(ScriptBlockKind.And, null, a, b);
    internal static ScriptBlock Or(ScriptBlock a, ScriptBlock b) => new(ScriptBlockKind.Or, null, a, b);
    internal static ScriptBlock Not(ScriptBlock input) => new(ScriptBlockKind.Not, null, input);
    internal static ScriptBlock If(ScriptBlock condition, ScriptBlock thenValue, ScriptBlock elseValue) =>
        new(ScriptBlockKind.If, null, condition, thenValue, elseValue);

    internal ScriptBlock WithChild(int index, ScriptBlock replacement)
    {
        var updated = (ScriptBlock[])children.Clone();
        updated[index] = replacement;
        return new ScriptBlock(Kind, Predicate, updated);
    }

    internal string BuildScript()
    {
        string script = "return " + ExpressionText() + ";";
        if (script.Length > MaxScriptLength) throw new ArgumentException($"Script exceeds {MaxScriptLength} UTF-16 characters.");
        return script;
    }

    private string ExpressionText() => Kind switch
    {
        ScriptBlockKind.True => "true",
        ScriptBlockKind.False => "false",
        ScriptBlockKind.Predicate => Predicate!.ToScript(),
        ScriptBlockKind.Not => "!" + children[0].ExpressionText(),
        ScriptBlockKind.And => $"({children[0].ExpressionText()} && {children[1].ExpressionText()})",
        ScriptBlockKind.Or => $"({children[0].ExpressionText()} || {children[1].ExpressionText()})",
        ScriptBlockKind.If => $"({children[0].ExpressionText()} ? {children[1].ExpressionText()} : {children[2].ExpressionText()})",
        _ => throw new ArgumentException("Unknown script block."),
    };

    // Only report success for a complete, representable function body. Never import a prefix.
    internal static bool TryImport(string? source, out ScriptBlock root)
    {
        root = Literal(false);
        if (string.IsNullOrWhiteSpace(source) || source!.Length > MaxScriptLength) return false;
        int tokens = 0;
        var parser = new Parser(new ParserOptions
        {
            AllowReturnOutsideFunction = true,
            EcmaVersion = EcmaVersion.ES2015,
            OnToken = (in Token _) => { if (++tokens > 512) throw Unsupported(); },
        });
        try
        {
            var candidate = ReadBody(parser.ParseScript(source, strict: true).Body, 0);
            candidate.BuildScript(); // Escaped strings can make the generated script longer than its input.
            root = candidate;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or ParseErrorException or InsufficientExecutionStackException)
        {
            return false;
        }
    }

    private static ScriptBlock ReadBody(in NodeList<Statement> body, int depth)
    {
        if (body.Count == 1) return ReadStatement(body[0], depth);
        if (body.Count == 2 && body[0] is IfStatement guard && guard.Alternate == null)
            return If(ReadValue(guard.Test, depth + 1), ReadStatement(guard.Consequent, depth + 1), ReadStatement(body[1], depth + 1));
        throw Unsupported();
    }

    private static ScriptBlock ReadStatement(Statement statement, int depth)
    {
        if (depth > 48) throw Unsupported(); // Also bound transparent blocks, which do not become visual nodes.
        return statement switch
        {
            BlockStatement block => ReadBody(block.Body, depth + 1),
            ReturnStatement result when result.Argument != null => ReadValue(result.Argument, depth + 1),
            IfStatement branch when branch.Alternate != null => If(ReadValue(branch.Test, depth + 1),
                ReadStatement(branch.Consequent, depth + 1), ReadStatement(branch.Alternate, depth + 1)),
            _ => throw Unsupported(),
        };
    }

    private static ScriptBlock ReadValue(Expression expression, int depth)
    {
        if (depth > 48) throw Unsupported();
        return expression switch
        {
            BooleanLiteral boolean => Literal(boolean.Value),
            UnaryExpression unary when unary.Operator == Operator.LogicalNot => Not(ReadValue(unary.Argument, depth + 1)),
            BinaryExpression binary when binary.Operator == Operator.LogicalAnd => And(ReadValue(binary.Left, depth + 1), ReadValue(binary.Right, depth + 1)),
            BinaryExpression binary when binary.Operator == Operator.LogicalOr => Or(ReadValue(binary.Left, depth + 1), ReadValue(binary.Right, depth + 1)),
            ConditionalExpression branch => If(ReadValue(branch.Test, depth + 1), ReadValue(branch.Consequent, depth + 1), ReadValue(branch.Alternate, depth + 1)),
            CallExpression call when ScriptPredicate.TryReadCall(call, out var predicate) => Test(predicate),
            _ => throw Unsupported(),
        };
    }

    private static ArgumentException Unsupported() => new("The script cannot be represented by visual blocks.");
}
