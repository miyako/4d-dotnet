using System.Text.Json;
using FourD.CodeGen;
using Xunit;

namespace FourD.Tests;

public sealed class CodeGenTests
{
    private const string Catalog = """
    {
      "__entity": {
        "dataClasses": [
          {
            "name": "Customer",
            "attributes": [
              { "name": "name", "type": "string" },
              { "name": "age", "type": "long" },
              { "name": "class", "type": "string" }
            ],
            "relations": [ { "name": "orders", "relatedDataClass": "Order" } ],
            "functions": [ { "name": "recalculate" }, { "name": "send email" } ]
          },
          { "name": "Order", "attributes": [ { "name": "total", "type": "real" } ] }
        ],
        "functions": [ { "name": "rebuildIndex" } ]
      }
    }
    """;

    [Fact]
    public void Generation_is_deterministic_and_maps_catalog_types()
    {
        var first = FourDCodeGenerator.Generate(Catalog, new FourDCodeGenOptions { Namespace = "MyApp.Models" });
        var second = FourDCodeGenerator.Generate(Catalog, new FourDCodeGenOptions { Namespace = "MyApp.Models" });
        Assert.Equal(first.CombinedSource, second.CombinedSource);
        var source = first.CombinedSource;
        Assert.Contains("public sealed partial class Customer : global::FourD.Core.IFourDEntity", source);
        Assert.Contains("[JsonPropertyName(\"name\")]", source);
        Assert.Contains("public string? Name { get; set; }", source);
        Assert.Contains("public long? Age { get; set; }", source);
        Assert.Contains("[JsonPropertyName(\"class\")]", source);
        Assert.Contains("InvokeRecalculateAsync", source);
        Assert.Contains("InvokeSendEmailAsync", source);
        Assert.Contains("public CustomerDataClass Customer { get; }", source);
        Assert.Contains("public sealed class CustomerSelection", source);
        Assert.Contains("typeof(Customer),", source);
        Assert.Contains("FourDGeneratedSerialization", source);
        Assert.Contains("namespace MyApp.Models;", source);
    }

    [Fact]
    public void Live_catalog_methods_select_dataclass_or_entity_wrapper()
    {
        const string catalog = """
        {
          "dataClasses": [
            {
              "name": "Customer",
              "attributes": [ { "name": "name", "type": "string" } ],
              "methods": [
                { "name": "echoText", "applyTo": "dataClass", "scope": "public", "exposed": true },
                { "name": "addPoints", "applyTo": "entity", "scope": "public", "exposed": true }
              ]
            }
          ]
        }
        """;
        var source = FourDCodeGenerator.Generate(catalog, new FourDCodeGenOptions { Namespace = "MyApp.Models" })
            .CombinedSource;
        Assert.Contains("InvokeEchoTextAsync(IReadOnlyList<object?>? arguments", source);
        Assert.Contains("InvokeAddPointsAsync(object key, IReadOnlyList<object?>? arguments", source);
        Assert.Contains("InvokeEntityFunctionAsync(key, \"addPoints\"", source);
    }

    [Fact]
    public void Diff_reports_added_and_removed_schema_elements()
    {
        var oldCatalog = """{ "dataClasses": [ { "name": "Customer", "attributes": [ { "name": "name" } ] } ] }""";
        var newCatalog = """{ "dataClasses": [ { "name": "Customer", "attributes": [ { "name": "name" }, { "name": "email" } ], "functions": [ { "name": "notify" } ] }, { "name": "Order" } ] }""";
        var diff = FourDCatalogDiff.Compare(oldCatalog, newCatalog);
        Assert.True(diff.HasChanges);
        Assert.Contains("Customer.email", diff.AddedAttributes);
        Assert.Contains("Order", diff.AddedDataClasses);
        Assert.Contains("Customer.notify", diff.AddedFunctions);
        Assert.False(FourDCatalogDiff.Compare(oldCatalog, oldCatalog).HasChanges);
    }

    [Fact]
    public void Action_models_require_an_explicit_manifest()
    {
        var manifest = """{ "actions": [ { "name": "cancel order", "dataClass": "Order", "parameters": ["id", "reason"] } ] }""";
        var source = FourDActionModelGenerator.Generate(manifest, "MyApp.Actions");
        Assert.Contains("public sealed record CancelOrderAction", source);
        Assert.Contains("ParameterNames", source);
        Assert.Contains("\"reason\"", source);
    }
}
