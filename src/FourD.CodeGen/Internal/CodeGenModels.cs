using System;
using System.Collections.Generic;

namespace FourD.CodeGen;

public sealed class FourDCodeGenOptions
{
    public string Namespace { get; set; } = "FourD.Generated";
    public bool Nullable { get; set; } = true;
    public bool GenerateStore { get; set; } = true;
    public string GeneratedFileName { get; set; } = "FourDGeneratedModels.g.cs";
}

public sealed class FourDGeneratedFile
{
    public string Name { get; set; } = "";
    public string Content { get; set; } = "";
}

public sealed class FourDCodeGenerationResult
{
    public List<FourDGeneratedFile> Files { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public string CombinedSource => string.Join("\n", Files.ConvertAll(f => f.Content));
}

public sealed class CatalogModel
{
    public string? Version { get; set; }
    public List<DataClassModel> DataClasses { get; set; } = new();
    public List<FunctionModel> Functions { get; set; } = new();
    public List<string> Singletons { get; set; } = new();
}

public sealed class DataClassModel
{
    public string Name { get; set; } = "";
    public List<AttributeModel> Attributes { get; set; } = new();
    public List<RelationModel> Relations { get; set; } = new();
    public List<FunctionModel> Functions { get; set; } = new();
}

public sealed class AttributeModel
{
    public string Name { get; set; } = "";
    public string? Type { get; set; }
    public bool Mandatory { get; set; }
}

public sealed class RelationModel
{
    public string Name { get; set; } = "";
    public string? RelatedDataClass { get; set; }
    public string? RelationType { get; set; }
}

public sealed class FunctionModel
{
    public string Name { get; set; } = "";
    public string? Scope { get; set; }
    /// <summary>Live 4D 21.2 catalog uses "dataClass" or "entity" in this field.</summary>
    public string? ApplyTo { get; set; }
    public string? ReturnType { get; set; }
    public List<FunctionParameterModel> Parameters { get; set; } = new();
}

public sealed class FunctionParameterModel
{
    public string Name { get; set; } = "";
    public string? Type { get; set; }
}
