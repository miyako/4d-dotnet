# FourD MAUI sample

This sample mirrors `dotnet new fourd-maui`: it configures DI, a platform secure-storage seam
and a page that signs in and calls a server function. It was not built here because the MAUI
workload is not installed in this environment. Add the following to the project file if you
want catalog code generation:

```xml
<AdditionalFiles Include="catalog.json" />
<ProjectReference Include="../../src/FourD.CodeGen/FourD.CodeGen.csproj"
                  OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
<CompilerVisibleProperty Include="FourDNamespace" />
```

Create the app with the template in `src/FourD.Templates`, then replace the package references
with project references for local development.
