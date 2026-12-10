#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Acornima;
using Acornima.Ast;
using Expr = System.Linq.Expressions.Expression;

namespace InventoryRuleSorter;

/// <summary>A single numeric JavaScript return expression compiled for repeated item comparisons.</summary>
internal sealed class SimilarityScript
{
    private readonly Func<ItemFeatureDistance, ItemFeatureDistance, double> score;
    private readonly string[] fields;

    private SimilarityScript(Func<ItemFeatureDistance, ItemFeatureDistance, double> score, string[] fields)
    {
        this.score = score;
        this.fields = fields;
    }

    internal double Evaluate(ItemFeatureDistance left, ItemFeatureDistance right) => score(left, right);

    internal bool Equivalent(ItemFeatureDistance left, ItemFeatureDistance right)
    {
        foreach (string field in fields)
            if (left.Difference(right, field) != 0) return false;
        return true;
    }

    internal static SimilarityScript Compile(string script)
    {
        var value = ParseReturn(script);
        var left = Expr.Parameter(typeof(ItemFeatureDistance), "left");
        var right = Expr.Parameter(typeof(ItemFeatureDistance), "right");
        var fields = new HashSet<string>(StringComparer.Ordinal);
        var formula = Bind(value, 0, out _);
        var score = Expr.Lambda<Func<ItemFeatureDistance, ItemFeatureDistance, double>>(formula, left, right).Compile();
        return new SimilarityScript(score, fields.ToArray());

        Expr Bind(Expression node, int depth, out double maximum)
        {
            if (depth > 48) throw Error(node, "Expression nesting exceeds 48 levels.");
            switch (node)
            {
                case ParenthesizedExpression group:
                    return Bind(group.Expression, depth + 1, out maximum);
                case NumericLiteral number:
                    maximum = CheckNumber(number, number.Value);
                    return Expr.Constant(number.Value);
                case CallExpression call when !call.Optional && call.Callee is Identifier { Name: "distance" }:
                    if (call.Arguments.Count != 1 || call.Arguments[0] is not StringLiteral field)
                        throw Error(call, "distance expects one fixed field name, for example distance('Category').");
                    if (!ItemFeatureDistance.Supports(field.Value))
                        throw Error(field, $"Unknown distance field '{field.Value}'.");
                    fields.Add(field.Value);
                    maximum = 1; // Each field difference is normalized to [0, 1].
                    return Expr.Call(left, nameof(ItemFeatureDistance.Difference), null, right, Expr.Constant(field.Value));
                case BinaryExpression binary when binary.Operator is Operator.Addition or Operator.Multiplication:
                    var first = Bind(binary.Left, depth + 1, out double firstMax);
                    var second = Bind(binary.Right, depth + 1, out double secondMax);
                    // For nonnegative operands both operations attain their upper bound at the maxima.
                    bool add = binary.Operator == Operator.Addition;
                    maximum = CheckNumber(binary, add ? firstMax + secondMax : firstMax * secondMax);
                    return add ? Expr.Add(first, second) : Expr.Multiply(first, second);
                default:
                    throw Error(node, $"Expected a nonnegative number, distance('field'), + or *. Found {node.TypeText}.");
            }
        }
    }

    private static Expression ParseReturn(string script)
    {
        if (script == null) throw new FormatException("Similarity script is missing. Expected a return expression.");
        if (script.Length > 16384) throw new FormatException("Similarity script exceeds 16384 UTF-16 characters.");
        int tokens = 0;
        var parser = new Parser(new ParserOptions
        {
            EcmaVersion = EcmaVersion.ES2015,
            AllowReturnOutsideFunction = true,
            PreserveParens = true,
            RegExpParseMode = RegExpParseMode.Skip,
            OnToken = (in Token token) =>
            {
                if (++tokens > 512) throw Error(token.Location.Start, "Similarity script exceeds 512 JavaScript tokens.");
            },
        });
        Script root;
        try { root = parser.ParseScript(script, strict: true); }
        catch (ParseErrorException ex)
        {
            throw new FormatException($"JavaScript line {ex.LineNumber}, column {ex.Column + 1}: {ex.Description}", ex);
        }
        catch (InsufficientExecutionStackException ex)
        {
            throw new FormatException("Similarity script is too deeply nested.", ex);
        }
        if (root.Body.Count == 0 || root.Body[0] is not ReturnStatement { Argument: { } result })
            throw Error(root.Body.Count == 0 ? root.Location.End : root.Body[0].Location.Start, "Expected return followed by a numeric expression.");
        if (root.Body.Count > 1) throw Error(root.Body[1], "Only one return statement is allowed.");
        return result;
    }

    private static double CheckNumber(Node node, double value) => value >= 0 && !double.IsInfinity(value) ? value :
        throw Error(node, "The expression must stay finite and nonnegative for all item pairs.");

    private static FormatException Error(Node node, string message) => Error(node.Location.Start, message);

    private static FormatException Error(Position at, string message) =>
        new($"JavaScript line {at.Line}, column {at.Column + 1}: {message}");
}
