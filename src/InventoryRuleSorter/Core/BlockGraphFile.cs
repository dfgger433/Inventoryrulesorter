#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace InventoryRuleSorter;

// A trailing JS comment travels with either a tag or a rule through the existing profile API.
// The executable remains authoritative if someone edits the script outside the canvas.
internal static class BlockGraphFile
{
    private const string Marker = "\n// @irs-graph-v1 ";
    private const int MaxEncodedLength = 512 * 1024;
    private static readonly char[] LineTerminators = { '\r', '\n', '\u2028', '\u2029' };

    internal static BlockGraph Starter() => new();

    private static int LayoutStart(string source)
    {
        int pos = source.LastIndexOf(Marker, StringComparison.Ordinal);
        if (pos < 0) return -1;
        int data = pos + Marker.Length;
        int end = source.Length;
        while (end > data && (source[end - 1] == '\r' || source[end - 1] == '\n')) end--;
        return end - data <= MaxEncodedLength && source.IndexOfAny(LineTerminators, data, end - data) < 0 ? pos : -1;
    }

    internal static string Executable(string source)
    {
        int pos = LayoutStart(source);
        return pos < 0 ? source : source.Substring(0, pos);
    }

    internal static string Pack(BlockGraph graph, string generated)
    {
        string json = Snapshot(graph);
        string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
        if (encoded.Length > MaxEncodedLength) throw new ArgumentException("Graph layout exceeds the storage limit.");
        return generated + Marker + encoded;
    }

    private static JObject Encode(BlockGraph graph)
    {
        var nodes = new JArray();
        foreach (var node in graph.Nodes)
        {
            var record = new JObject { ["id"] = node.Id, ["kind"] = node.Kind.ToString(), ["x"] = node.X, ["y"] = node.Y };
            if (node.Name != node.Kind.ToString()) record["name"] = node.Name;
            if (node.IsBoundary) record["signal"] = node.Signal.ToString();
            if (node.AllItems) record["allItems"] = true;
            if (node.Text != null) record["text"] = node.Text;
            if (node.Kind == GraphKind.Source && node.Preset != InputPreset.None) record["preset"] = node.Preset.ToString();
            if (node.Kind == GraphKind.Branch && node.Logic != BranchMode.And) record["logic"] = node.Logic.ToString();
            if (node.Predicate is ScriptPredicate test) record["test"] = new JArray(test.Function, test.First, test.Second);
            if (node.Body is BlockGraph body) record["body"] = Encode(body);
            nodes.Add(record);
        }
        return new JObject { ["nodes"] = nodes, ["wires"] = new JArray(graph.Edges.Select(e => new JArray(e.From, e.Output, e.To, e.Input))) };
    }

    internal static string Snapshot(BlockGraph graph)
    {
        graph.Validate();
        return Encode(graph).ToString(Formatting.None);
    }

    internal static BlockGraph Restore(string snapshot)
    {
        using var input = new StringReader(snapshot);
        using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None, MaxDepth = 48 };
        var document = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read()) throw InvalidLayout();
        var graph = new BlockGraph();
        Decode(document, graph);
        graph.Validate();
        return graph;
    }

    internal static bool TryOpen(string? source, out BlockGraph graph)
    {
        graph = new BlockGraph();
        if (source == null) return false;
        int pos = LayoutStart(source);
        if (pos < 0) return false;
        try
        {
            byte[] bytes = Convert.FromBase64String(source.Substring(pos + Marker.Length));
            var candidate = Restore(new UTF8Encoding(false, true).GetString(bytes));
            if (BlockGraphCompiler.Build(candidate) != source.Substring(0, pos).Replace("\r\n", "\n").TrimEnd()) return false;
            graph = candidate;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or FormatException or OverflowException or InvalidDataException or InvalidOperationException or InvalidCastException)
        {
            return false;
        }
    }

    private static void Decode(JObject obj, BlockGraph graph)
    {
        if (obj["nodes"] is not JArray nodes || obj["wires"] is not JArray wires) throw InvalidLayout();
        foreach (var token in nodes)
        {
            if (token is not JObject record) throw InvalidLayout();
            var kind = EnumValue<GraphKind>(record["kind"]);
            var node = graph.Add(Integer(record["id"]), kind, Coordinate(record["x"]), Coordinate(record["y"]));
            if (record["name"] is JToken name) node.Name = Text(name);
            if (record["signal"] is JToken signal)
            {
                if (!node.IsBoundary) throw InvalidLayout();
                node.Signal = EnumValue<GraphSignal>(signal);
            }
            if (record["allItems"] is JToken binding)
            {
                if (kind != GraphKind.Source || binding.Type != JTokenType.Boolean) throw InvalidLayout();
                node.AllItems = (bool)binding;
            }
            if (record["text"] is JToken literal)
            {
                if (kind != GraphKind.Text) throw InvalidLayout();
                node.Text = Text(literal);
            }
            if (record["logic"] is JToken logic)
            {
                if (kind != GraphKind.Branch) throw InvalidLayout();
                node.Logic = EnumValue<BranchMode>(logic);
            }
            if (record["preset"] is JToken preset)
            {
                if (kind != GraphKind.Source) throw InvalidLayout();
                node.Preset = EnumValue<InputPreset>(preset);
            }
            if (record["test"] is JToken test)
            {
                if (kind is not (GraphKind.Predicate or GraphKind.Source or GraphKind.Condition or GraphKind.Branch) ||
                    node.AllItems || test is not JArray { Count: 3 } args) throw InvalidLayout();
                node.Predicate = new ScriptPredicate(Text(args[0]), Text(args[1]), Text(args[2]));
            }
            if (node.Body != null) Decode(record["body"] as JObject ?? throw InvalidLayout(), node.Body);
        }
        // Module interface nodes have all been restored before parent wires are connected.
        foreach (var token in wires)
        {
            if (token is not JArray { Count: 4 } wire) throw InvalidLayout();
            int to = Integer(wire[2]), input = Integer(wire[3]);
            if (graph.Edges.Any(e => e.To == to && e.Input == input)) throw InvalidLayout();
            graph.Connect(Integer(wire[0]), Integer(wire[1]), to, input);
        }
    }

    private static string Text(JToken? token) => token?.Type == JTokenType.String ? (string)token! : throw InvalidLayout();
    private static int Integer(JToken? token) => token?.Type == JTokenType.Integer ? (int)token : throw InvalidLayout();
    private static float Coordinate(JToken? token) => token?.Type is JTokenType.Float or JTokenType.Integer ? (float)token! : throw InvalidLayout();
    private static T EnumValue<T>(JToken? token) where T : struct, Enum =>
        Enum.TryParse(Text(token), out T value) && value.ToString() == Text(token) && Enum.IsDefined(typeof(T), value) ? value : throw InvalidLayout();
    private static InvalidDataException InvalidLayout() => new("Invalid block graph layout.");
}
