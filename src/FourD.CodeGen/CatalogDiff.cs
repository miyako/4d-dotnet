using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace FourD.CodeGen;

public sealed class CatalogDiffResult
{
    public List<string> AddedDataClasses { get; } = new();
    public List<string> RemovedDataClasses { get; } = new();
    public List<string> AddedAttributes { get; } = new();
    public List<string> RemovedAttributes { get; } = new();
    public List<string> AddedRelations { get; } = new();
    public List<string> RemovedRelations { get; } = new();
    public List<string> AddedFunctions { get; } = new();
    public List<string> RemovedFunctions { get; } = new();
    public bool HasChanges => AddedDataClasses.Count + RemovedDataClasses.Count + AddedAttributes.Count +
                              RemovedAttributes.Count + AddedRelations.Count + RemovedRelations.Count +
                              AddedFunctions.Count + RemovedFunctions.Count > 0;

    public string ToText()
    {
        var sb = new StringBuilder();
        Append(sb, "+ dataclass ", AddedDataClasses);
        Append(sb, "- dataclass ", RemovedDataClasses);
        Append(sb, "+ attribute ", AddedAttributes);
        Append(sb, "- attribute ", RemovedAttributes);
        Append(sb, "+ relation ", AddedRelations);
        Append(sb, "- relation ", RemovedRelations);
        Append(sb, "+ function ", AddedFunctions);
        Append(sb, "- function ", RemovedFunctions);
        return sb.Length == 0 ? "No schema changes." : sb.ToString().TrimEnd();
    }

    private static void Append(StringBuilder sb, string prefix, List<string> items)
    {
        foreach (var item in items) sb.AppendLine(prefix + item);
    }
}

public static class FourDCatalogDiff
{
    public static CatalogDiffResult Compare(CatalogModel oldModel, CatalogModel newModel)
    {
        var result = new CatalogDiffResult();
        var oldClasses = oldModel.DataClasses.ToDictionary(d => d.Name, StringComparer.OrdinalIgnoreCase);
        var newClasses = newModel.DataClasses.ToDictionary(d => d.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var name in newClasses.Keys.Where(n => !oldClasses.ContainsKey(n)).OrderBy(n => n, StringComparer.Ordinal))
            result.AddedDataClasses.Add(name);
        foreach (var name in oldClasses.Keys.Where(n => !newClasses.ContainsKey(n)).OrderBy(n => n, StringComparer.Ordinal))
            result.RemovedDataClasses.Add(name);

        foreach (var pair in oldClasses)
        {
            if (!newClasses.TryGetValue(pair.Key, out var newClass)) continue;
            var oldAttrs = new HashSet<string>(pair.Value.Attributes.Select(a => a.Name), StringComparer.OrdinalIgnoreCase);
            var newAttrs = new HashSet<string>(newClass.Attributes.Select(a => a.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var a in newAttrs.Except(oldAttrs, StringComparer.OrdinalIgnoreCase).OrderBy(a => a, StringComparer.Ordinal))
                result.AddedAttributes.Add($"{pair.Key}.{a}");
            foreach (var a in oldAttrs.Except(newAttrs, StringComparer.OrdinalIgnoreCase).OrderBy(a => a, StringComparer.Ordinal))
                result.RemovedAttributes.Add($"{pair.Key}.{a}");

            var oldRels = new HashSet<string>(pair.Value.Relations.Select(r => r.Name), StringComparer.OrdinalIgnoreCase);
            var newRels = new HashSet<string>(newClass.Relations.Select(r => r.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var r in newRels.Except(oldRels, StringComparer.OrdinalIgnoreCase).OrderBy(r => r, StringComparer.Ordinal))
                result.AddedRelations.Add($"{pair.Key}.{r}");
            foreach (var r in oldRels.Except(newRels, StringComparer.OrdinalIgnoreCase).OrderBy(r => r, StringComparer.Ordinal))
                result.RemovedRelations.Add($"{pair.Key}.{r}");

            var oldFns = new HashSet<string>(pair.Value.Functions.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            var newFns = new HashSet<string>(newClass.Functions.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var f in newFns.Except(oldFns, StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.Ordinal))
                result.AddedFunctions.Add($"{pair.Key}.{f}");
            foreach (var f in oldFns.Except(newFns, StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.Ordinal))
                result.RemovedFunctions.Add($"{pair.Key}.{f}");
        }

        var oldGlobalFns = new HashSet<string>(oldModel.Functions.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        var newGlobalFns = new HashSet<string>(newModel.Functions.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var f in newGlobalFns.Except(oldGlobalFns, StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.Ordinal))
            result.AddedFunctions.Add(f);
        foreach (var f in oldGlobalFns.Except(newGlobalFns, StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.Ordinal))
            result.RemovedFunctions.Add(f);
        return result;
    }

    public static CatalogDiffResult Compare(string oldJson, string newJson) =>
        Compare(CatalogReader.Read(oldJson), CatalogReader.Read(newJson));
}
