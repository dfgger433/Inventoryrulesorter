using System;
using System.Collections.Generic;
using Acornima;
using Acornima.Ast;
using Jint;
using Jint.Native;
using Jint.Native.Function;
using Jint.Runtime;
using Jint.Runtime.Descriptors;
using Jint.Runtime.Interop;

namespace InventoryRuleSorter;

/// <summary>A prepared, strict JavaScript program with one synchronous boolean entry point.</summary>
internal sealed class JavaScriptRule
{
    private static readonly TimeSpan RegexBudget = TimeSpan.FromMilliseconds(50);
    private readonly Prepared<Script> program;
    private readonly FunctionDeclaration entry;
    private readonly string? contextName;
    private readonly Dictionary<string, string> tokens = new(StringComparer.OrdinalIgnoreCase);
    internal IReadOnlyList<string> References { get; }

    private JavaScriptRule(Prepared<Script> program, FunctionDeclaration entry)
    {
        this.program = program;
        this.entry = entry;
        contextName = entry.Params.Count == 2 ? ((Identifier)entry.Params[1]).Name : null;
        var references = new List<string>();
        if (contextName != null) Validate(entry, 0, references);
        References = references.AsReadOnly();
    }

    internal static JavaScriptRule Compile(string script, string entryName = "matches")
    {
        if (script == null) throw new ArgumentNullException(nameof(script));
        if (script.Length > 65536) throw new ArgumentException("JavaScript exceeds 65536 UTF-16 characters.", nameof(script));
        Prepared<Script> prepared;
        try
        {
            prepared = Prepare(script, "rule.js");
        }
        catch (ScriptPreparationException ex) when (ex.InnerException is ParseErrorException parse)
        {
            throw SortDiagnostic.Describe(new ArgumentException($"JavaScript line {parse.LineNumber}, column {parse.Column + 1}: {parse.Description}", nameof(script), ex),
                "tag.syntaxAt", parse.LineNumber, parse.Column + 1);
        }
        catch (Exception ex) when (ex is JintException or ParseErrorException or InsufficientExecutionStackException)
        {
            throw new ArgumentException("Invalid JavaScript: " + ex.Message, nameof(script), ex);
        }

        FunctionDeclaration? entry = null;
        foreach (var statement in prepared.Program!.Body)
        {
            if (statement is not FunctionDeclaration function || function.Id?.Name != entryName) continue;
            if (entry != null || function.Async || function.Generator || function.Params.Count is < 1 or > 2 ||
                function.Params[0] is RestElement || (function.Params.Count == 2 && function.Params[1] is not Identifier))
                throw Invalid(function, $"Declare one ordinary function {entryName}(item) or {entryName}(item, context).");
            entry = function;
        }
        return new JavaScriptRule(prepared, entry ?? throw SortDiagnostic.Describe(
            Invalid(prepared.Program, $"Missing top-level function {entryName}(item, context)."), "tag.missingFunction", entryName + "(item, context)"));
    }

    internal static Prepared<Script> Prepare(string script, string sourceName) =>
        Engine.PrepareScript(script, sourceName, strict: true, options: new ScriptPreparationOptions
        {
            FoldConstants = false, // Preserve the distinction between a literal and an expression.
            ParsingOptions = new ScriptParsingOptions { RegexTimeout = RegexBudget, Tolerant = false }
        });

    internal static Engine CreateEngine() => new(o =>
    {
        o.Strict().DisableStringCompilation().LimitRecursion(32).MaxStatements(10000)
            .LimitMemory(8 * 1024 * 1024).TimeoutInterval(TimeSpan.FromMilliseconds(250));
        o.Constraints.StackOverflowGuard = true;
        o.Constraints.MaxArraySize = 65536;
        o.Constraints.RegexTimeout = RegexBudget;
        o.AgentCanSuspend = false;
    });

    internal bool Evaluate(ItemInfo item, Func<string, bool> lookup)
    {
        var value = EvaluateValue(item, lookup);
        if (!value.IsBoolean()) throw Invalid(entry, "matches must return a boolean (true or false).");
        return value.AsBoolean();
    }

    internal JsValue EvaluateValue(ItemInfo item, Func<string, bool> lookup)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        if (lookup == null) throw new ArgumentNullException(nameof(lookup));
        // Prepared programs are thread-safe; a JS realm (including its mutable prototypes) is not.
        using var engine = CreateEngine();
        try
        {
            var snapshot = ScriptItemData.ToJsObject(engine, item);
            engine.Execute(program);
            string name = entry.Id!.Name;
            if (engine.GetValue(name) is not ScriptFunction fn || !ReferenceEquals(fn.FunctionDeclaration, entry))
                throw Invalid(entry, $"The declared {name} function must not be replaced.");
            var args = entry.Params.Count == 1 ? new[] { snapshot } : new[] { snapshot, Context(engine, lookup) };
            return engine.Call(fn, args);
        }
        catch (JavaScriptException ex)
        {
            throw new ArgumentException($"JavaScript line {ex.Location.Start.Line}, column {ex.Location.Start.Column + 1}: {ex.Message}", "script", ex);
        }
        catch (Exception ex) when (ex is JintException or TimeoutException)
        {
            throw new ArgumentException("JavaScript execution stopped: " + ex.Message, "script", ex);
        }
    }

    private JsObject Context(Engine engine, Func<string, bool> lookup)
    {
        var context = new JsObject(engine);
        foreach (var name in new[] { "group", "rule", "ruleGroup" })
        {
            int arity = name == "ruleGroup" ? 2 : 1;
            var method = new ClrFunction(engine, name, (_, args) =>
            {
                if (args.Length != arity || !args[0].IsString() || arity == 2 && !args[1].IsString())
                    throw Invalid(entry, "Invalid context lookup.");
                var token = Token(name, args[0].AsString(), arity == 2 ? args[1].AsString() : null);
                // No host call may refer to anything not bound during compilation.
                if (!tokens.TryGetValue(token, out var bound)) throw Invalid(entry, "Unbound context lookup.");
                return lookup(bound);
            }, arity);
            context.DefineOwnProperty(name, new PropertyDescriptor(method, false, true, false));
        }
        context.PreventExtensions();
        return context;
    }

    private void Validate(Node node, int depth, List<string> references)
    {
        if (depth > 128) throw Invalid(node, "Script nesting exceeds 128 levels.");
        if (node is Identifier id && !ReferenceEquals(node, entry.Params[1]))
        {
            if (id.Name == contextName) throw Invalid(node, $"Use {contextName} only in direct group/rule/ruleGroup calls with fixed string literals.");
            if (id.Name == "arguments") throw Invalid(node, "Use named parameters, not arguments, in a rule with context.");
        }
        if (node is CallExpression { Optional: false, Callee: MemberExpression { Computed: false, Optional: false,
                Object: Identifier receiver, Property: Identifier member } } call && receiver.Name == contextName)
        {
            int arity = member.Name switch { "group" or "rule" => 1, "ruleGroup" => 2, _ => 0 };
            if (arity == 0 || call.Arguments.Count != arity) throw Invalid(node, "Expected context.group(name), rule(name) or ruleGroup(rule, group).");
            string Arg(int i) => call.Arguments[i] is StringLiteral text && !string.IsNullOrWhiteSpace(text.Value)
                ? text.Value.Trim() : throw Invalid(call.Arguments[i], "Context names must be fixed, nonblank string literals.");
            string first = Arg(0);
            string? second = arity == 2 ? Arg(1) : null;
            if (second != null && (first.Contains("/") || second.Contains("/"))) throw Invalid(node, "ruleGroup names cannot contain '/'.");
            string token = Token(member.Name, first, second);
            if (tokens.TryAdd(token, token)) references.Add(token);
            return;
        }
        foreach (var child in node.ChildNodes)
        {
            // Literal keys are names, not references to the parameter; shorthand uses its value.
            if (node is MemberExpression { Computed: false } m && ReferenceEquals(child, m.Property)) continue;
            if (node is IProperty { Computed: false } p && ReferenceEquals(child, p.Key) && !ReferenceEquals(child, p.Value)) continue;
            Validate(child, depth + 1, references);
        }
    }

    private static string Token(string name, string first, string? second) => name switch
    {
        "group" => "custom:" + first.Trim(), "rule" => "rule:" + first.Trim(), _ => "rulegroup:" + first.Trim() + "/" + second!.Trim()
    };

    private static ArgumentException Invalid(Node node, string message) => SortDiagnostic.Describe(
        new ArgumentException($"JavaScript line {node.Location.Start.Line}, column {node.Location.Start.Column + 1}: {message}", "script"),
        "tag.invalidAt", node.Location.Start.Line, node.Location.Start.Column + 1);
}
