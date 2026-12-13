using System;

namespace InventoryRuleSorter;

// Keep the API's original exception types and messages. Only the editor renders these details.
internal sealed class SortDiagnostic(string key, object[] args)
{
    internal string Key { get; } = key;
    internal object[] Args { get; } = args;

    internal static T Describe<T>(T error, string key, params object[] args) where T : Exception
    {
        error.Data[typeof(SortDiagnostic)] = new SortDiagnostic(key, args);
        return error;
    }
}
