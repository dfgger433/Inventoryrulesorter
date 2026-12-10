#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Acornima;
using Acornima.Ast;

namespace InventoryRuleSorter;

/// <summary>Three optional filters: require every ALL test, at least one ANY test, and no NONE tests.</summary>
internal sealed class ScriptOptions
{
    // A full group of this size fits both the depth and token budgets of DynamicTagCondition.
    internal const int MaxConditions = 40;
    internal const int MaxScriptLength = 16384;
    internal List<ScriptPredicate> All { get; } = new();
    internal List<ScriptPredicate> Any { get; } = new();
    internal List<ScriptPredicate> None { get; } = new();
    internal int Count => All.Count + Any.Count + None.Count;

    internal string BuildScript()
    {
        if (Count == 0) return "return true;";
        // Keep all three operands so even a single predicate can be put back in its original group.
        return $"return ({Join(All, " && ", "true")})\n    && ({Join(Any, " || ", "true")})\n    && !({Join(None, " || ", "false")});";
    }

    private static string Join(List<ScriptPredicate> group, string op, string empty) =>
        group.Count == 0 ? empty : string.Join(op, group.Select(test => test.ToScript()));

    internal static bool TryImport(string? source, out ScriptOptions options)
    {
        options = new ScriptOptions();
        if (string.IsNullOrWhiteSpace(source) || source!.Length > MaxScriptLength) return false;
        try
        {
            int tokens = 0;
            var parser = new Parser(new ParserOptions
            {
                EcmaVersion = EcmaVersion.ES2015,
                AllowReturnOutsideFunction = true,
                OnToken = (in Token _) => { if (++tokens > 512) throw new ArgumentException("Script exceeds token budget."); },
            });
            var body = parser.ParseScript(source, strict: true).Body;
            if (body.Count != 1 || body[0] is not ReturnStatement ret) return false;
            if (ret.Argument is BooleanLiteral { Value: true }) return true;
            if (ret.Argument is not BinaryExpression { Operator: Operator.LogicalAnd } root ||
                root.Left is not BinaryExpression { Operator: Operator.LogicalAnd } include ||
                root.Right is not UnaryExpression { Operator: Operator.LogicalNot } exclude) return false;

            var parsed = new ScriptOptions();
            if (!ReadGroup(include.Left, Operator.LogicalAnd, true, parsed.All) ||
                !ReadGroup(include.Right, Operator.LogicalOr, true, parsed.Any) ||
                !ReadGroup(exclude.Argument, Operator.LogicalOr, false, parsed.None) || parsed.Count > MaxConditions ||
                parsed.BuildScript().Length > MaxScriptLength) return false;
            options = parsed;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or ParseErrorException or InsufficientExecutionStackException)
        {
            return false;
        }
    }

    private static bool ReadGroup(Expression expression, Operator op, bool empty, List<ScriptPredicate> result)
    {
        if (expression is BooleanLiteral literal) return literal.Value == empty;
        var pending = new Stack<Expression>();
        pending.Push(expression);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node is BinaryExpression binary && binary.Operator == op)
            {
                pending.Push(binary.Right);
                pending.Push(binary.Left);
            }
            else if (result.Count < MaxConditions && ScriptPredicate.TryReadCall(node, out var predicate)) result.Add(predicate);
            else return false;
        }
        return true;
    }
}
