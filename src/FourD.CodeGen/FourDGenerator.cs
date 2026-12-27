using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace FourD.CodeGen;

/// <summary>Roslyn incremental generator that reads catalog JSON additional files.</summary>
[Generator]
public sealed class FourDGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var catalogs = context.AdditionalTextsProvider
            .Where(static file => IsCatalog(file.Path))
            .Select(static (file, ct) => file.GetText(ct)?.ToString())
            .Where(static text => !string.IsNullOrWhiteSpace(text))
            .Collect();

        var options = context.AnalyzerConfigOptionsProvider.Select(static (provider, _) =>
        {
            provider.GlobalOptions.TryGetValue("build_property.FourDNamespace", out var ns);
            if (string.IsNullOrWhiteSpace(ns))
                provider.GlobalOptions.TryGetValue("build_property.RootNamespace", out ns);
            provider.GlobalOptions.TryGetValue("build_property.FourDNullable", out var nullable);
            return new FourDCodeGenOptions
            {
                Namespace = string.IsNullOrWhiteSpace(ns) ? "FourD.Generated" : ns!,
                Nullable = nullable == null || !nullable.Equals("false", StringComparison.OrdinalIgnoreCase)
            };
        });

        context.RegisterSourceOutput(catalogs.Combine(options), static (context, input) =>
        {
            var (catalogTexts, codeOptions) = input;
            var index = 0;
            foreach (var text in catalogTexts.OrderBy(static t => t, StringComparer.Ordinal))
            {
                try
                {
                    var result = FourDCodeGenerator.Generate(text!, codeOptions);
                    foreach (var file in result.Files)
                        context.AddSource($"FourDGenerated_{index++}.g.cs", SourceText.From(file.Content, Encoding.UTF8));
                    foreach (var warning in result.Warnings)
                        context.ReportDiagnostic(Diagnostic.Create(
                            new DiagnosticDescriptor("FOURD001", "FourD code generation warning", "{0}", "FourD",
                                DiagnosticSeverity.Warning, true), Location.None, warning));
                }
                catch (Exception ex)
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        new DiagnosticDescriptor("FOURD002", "FourD code generation failed", "{0}", "FourD",
                            DiagnosticSeverity.Error, true), Location.None, ex.Message));
                }
            }
        });
    }

    private static bool IsCatalog(string path)
    {
        var name = System.IO.Path.GetFileName(path);
        return name.EndsWith(".fourdcatalog.json", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("catalog.json", StringComparison.OrdinalIgnoreCase);
    }
}
