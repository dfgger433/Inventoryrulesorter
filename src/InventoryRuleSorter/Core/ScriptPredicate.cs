#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Acornima.Ast;
using Newtonsoft.Json;

namespace InventoryRuleSorter;

/// <summary>A single built-in JavaScript test shared by the visual editors.</summary>
internal sealed class ScriptPredicate
{
    internal static readonly IReadOnlyList<string> Functions = Array.AsReadOnly(new[]
        { "tag", "group", "role", "quality", "hasQuality", "matches", "rule", "ruleGroup" });
    internal static readonly IReadOnlyList<RuleMatchField> Fields = Array.AsReadOnly(Enum.GetValues(typeof(RuleMatchField))
        .Cast<RuleMatchField>().Where(f => f != RuleMatchField.CustomTag).ToArray());
    private static readonly Dictionary<string, RuleMatchField> FieldNames = Fields.ToDictionary(f => f.ToString(), StringComparer.OrdinalIgnoreCase);

    internal ScriptPredicate(string function, string first = "", string second = "")
    {
        Function = function ?? throw new ArgumentNullException(nameof(function));
        First = (first ?? throw new ArgumentNullException(nameof(first))).Trim();
        Second = (second ?? throw new ArgumentNullException(nameof(second))).Trim();
        var problem = Validate(Function, First, Second);
        if (problem != Problem.None) throw new ArgumentException($"Invalid {Function} predicate: {problem}.");
    }

    internal string Function { get; }
    internal string First { get; }
    internal string Second { get; }

    internal string ToScript()
    {
        static string Quote(string value) => JsonConvert.ToString(value);
        return Arity(Function) switch
        {
            0 => Function + "()",
            1 => Function + "(" + Quote(First) + ")",
            _ => Function + "(" + Quote(First) + ", " + Quote(Second) + ")",
        };
    }

    internal static int Arity(string function) => function switch
    {
        "hasQuality" => 0, "role" or "quality" or "tag" or "group" or "rule" => 1,
        "ruleGroup" or "matches" => 2, _ => -1,
    };

    internal enum Problem { None, UnknownFunction, MissingValue, UnexpectedValue, InvalidRole, InvalidField, SlashInName, NotBoolean, NotNumber }

    internal static bool TryGetField(string name, out RuleMatchField field) => FieldNames.TryGetValue(name, out field);

    internal static Problem Validate(string function, string first, string second)
    {
        int count = Arity(function);
        if (count < 0) return Problem.UnknownFunction;
        if ((count > 0 && string.IsNullOrWhiteSpace(first)) || (count > 1 && string.IsNullOrWhiteSpace(second))) return Problem.MissingValue;
        if ((count == 0 && first.Length != 0) || (count < 2 && second.Length != 0)) return Problem.UnexpectedValue;
        if (function == "role" && !string.Equals(first, "tool", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(first, "material", StringComparison.OrdinalIgnoreCase)) return Problem.InvalidRole;
        if (function == "ruleGroup" && (first.Contains("/") || second.Contains("/"))) return Problem.SlashInName;
        if (function != "matches") return Problem.None;
        if (!TryGetField(first, out var field)) return Problem.InvalidField;
        if (field is RuleMatchField.HasAmmo or RuleMatchField.HasBattery or RuleMatchField.HasLiquid)
            return bool.TryParse(second, out _) ? Problem.None : Problem.NotBoolean;
        if (field is RuleMatchField.AmmoRounds or RuleMatchField.AmmoMaxRounds or RuleMatchField.BatteryCharge or
            RuleMatchField.BatteryMaxCharge or RuleMatchField.LiquidTotal or RuleMatchField.LiquidCapacity)
            return double.TryParse(second, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) &&
                !double.IsNaN(value) && !double.IsInfinity(value) ? Problem.None : Problem.NotNumber;
        return Problem.None;
    }

    // An unsupported call remains the source editor's responsibility; never partially import it.
    internal static bool TryReadCall(Expression? expression, out ScriptPredicate predicate)
    {
        predicate = null!;
        if (expression is not CallExpression call || call.Optional || call.Callee is not Identifier id ||
            call.Arguments.Count != Arity(id.Name)) return false;
        string first = "", second = "";
        for (int i = 0; i < call.Arguments.Count; i++)
        {
            if (call.Arguments[i] is not StringLiteral text) return false;
            if (i == 0) first = text.Value.Trim(); else second = text.Value.Trim();
        }
        if (Validate(id.Name, first, second) != Problem.None) return false;
        predicate = new ScriptPredicate(id.Name, first, second);
        return true;
    }
}
