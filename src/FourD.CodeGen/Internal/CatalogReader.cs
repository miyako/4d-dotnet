using System;
using System.Collections.Generic;
using System.Text.Json;

namespace FourD.CodeGen;

public static class CatalogReader
{
    public static CatalogModel Read(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind == JsonValueKind.Object && TryGet(root, "__entity", out var entity))
            root = entity;
        var model = new CatalogModel
        {
            Version = GetString(root, "__version") ?? GetString(root, "version")
        };

        var classes = Find(root, "DataClasses", "dataClasses", "dataclasses", "dataClass");
        if (classes.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in classes.EnumerateArray()) model.DataClasses.Add(ReadDataClass(item));
        }
        else if (classes.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in classes.EnumerateObject())
            {
                var dc = ReadDataClass(prop.Value);
                if (string.IsNullOrEmpty(dc.Name)) dc.Name = prop.Name;
                model.DataClasses.Add(dc);
            }
        }

        model.Functions.AddRange(ReadFunctions(root));
        var singletons = Find(root, "Singletons", "singletons");
        if (singletons.ValueKind == JsonValueKind.Array)
        {
            foreach (var s in singletons.EnumerateArray())
            {
                var name = s.ValueKind == JsonValueKind.String ? s.GetString() : GetString(s, "name");
                if (!string.IsNullOrEmpty(name)) model.Singletons.Add(name!);
            }
        }
        else if (singletons.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in singletons.EnumerateObject())
                model.Singletons.Add(p.Name);
        }
        return model;
    }

    private static DataClassModel ReadDataClass(JsonElement element)
    {
        if (TryGet(element, "__entity", out var unwrapped)) element = unwrapped;
        var name = GetString(element, "name") ?? GetString(element, "__name") ?? "";
        var model = new DataClassModel { Name = name };

        var attrs = Find(element, "Attributes", "attributes");
        if (attrs.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in attrs.EnumerateArray())
            {
                var attrName = GetString(a, "name") ?? GetString(a, "__name");
                if (string.IsNullOrEmpty(attrName)) continue;
                model.Attributes.Add(new AttributeModel
                {
                    Name = attrName!,
                    Type = GetString(a, "type") ?? GetString(a, "fieldType"),
                    Mandatory = IsTrue(a, "mandatory") || IsTrue(a, "required")
                });
            }
        }
        else if (attrs.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in attrs.EnumerateObject())
                model.Attributes.Add(new AttributeModel
                {
                    Name = p.Name,
                    Type = p.Value.ValueKind == JsonValueKind.Object ? GetString(p.Value, "type") : p.Value.ToString()
                });
        }

        var relations = Find(element, "Relations", "relations");
        if (relations.ValueKind == JsonValueKind.Array)
        {
            foreach (var r in relations.EnumerateArray())
            {
                var relName = GetString(r, "name") ?? GetString(r, "__name");
                if (string.IsNullOrEmpty(relName)) continue;
                model.Relations.Add(new RelationModel
                {
                    Name = relName!,
                    RelatedDataClass = GetString(r, "relatedDataClass") ?? GetString(r, "relatedDataclass") ?? GetString(r, "dataClass"),
                    RelationType = GetString(r, "relationType") ?? GetString(r, "type")
                });
            }
        }

        model.Functions.AddRange(ReadFunctions(element));
        return model;
    }

    private static List<FunctionModel> ReadFunctions(JsonElement element)
    {
        var result = new List<FunctionModel>();
        var array = Find(element, "Functions", "functions", "Methods", "methods");
        if (array.ValueKind != JsonValueKind.Array) return result;
        foreach (var f in array.EnumerateArray())
        {
            var name = f.ValueKind == JsonValueKind.String ? f.GetString() : GetString(f, "name") ?? GetString(f, "__name");
            if (string.IsNullOrEmpty(name)) continue;
            var model = new FunctionModel
            {
                Name = name!,
                Scope = GetString(f, "scope"),
                ApplyTo = GetString(f, "applyTo"),
                ReturnType = GetString(f, "returnType") ?? GetString(f, "return")
            };
            var parameters = Find(f, "Parameters", "parameters", "arguments");
            if (parameters.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in parameters.EnumerateArray())
                {
                    var pname = p.ValueKind == JsonValueKind.String ? p.GetString() : GetString(p, "name");
                    if (string.IsNullOrEmpty(pname)) continue;
                    model.Parameters.Add(new FunctionParameterModel
                    {
                        Name = pname!,
                        Type = p.ValueKind == JsonValueKind.Object
                            ? GetString(p, "type") ?? GetString(p, "dataType") : null
                    });
                }
            }
            result.Add(model);
        }
        return result;
    }

    private static JsonElement Find(JsonElement element, params string[] names)
    {
        foreach (var name in names)
            if (TryGet(element, name, out var value)) return value;
        return default;
    }

    internal static bool TryGet(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty(name, out value)) return true;
            foreach (var p in element.EnumerateObject())
            {
                if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    value = p.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }

    internal static string? GetString(JsonElement element, string name) =>
        TryGet(element, name, out var v)
            ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString())
            : null;

    private static bool IsTrue(JsonElement element, string name)
    {
        if (!TryGet(element, name, out var v)) return false;
        return v.ValueKind == JsonValueKind.True ||
               (v.ValueKind == JsonValueKind.String && bool.TryParse(v.GetString(), out var b) && b);
    }
}
