# Catalog-driven code generation

## CLI

```bash
fourd catalog fetch --profile development --output catalog.json
fourd catalog diff --old old.json --new new.json
fourd codegen --catalog catalog.json --namespace MyApp.Models --output Generated
```

`--profile` reads `fourd.json`:

```json
{
  "profiles": {
    "development": {
      "server": "https://localhost:8443/rest/",
      "authentication": "directory",
      "username": "demo",
      "passwordEnv": "FOURD_PASSWORD",
      "allowInsecureHttp": true
    }
  }
}
```

`--password` is accepted for scripted setups but environment variables are preferred. Catalog
fetch uses the same public REST client; it does not bypass authentication.

An action manifest can be passed with `--actions actions.json`. Action forms are generated only
from an explicit manifest; the SDK never guesses action parameters.

## Source generator

Reference `FourD.CodeGen` as an analyzer and add the catalog:

```xml
<ItemGroup>
  <AdditionalFiles Include="catalog.json" />
  <ProjectReference Include="path/to/FourD.CodeGen.csproj"
                    OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
  <CompilerVisibleProperty Include="FourDNamespace" />
</ItemGroup>
<PropertyGroup>
  <FourDNamespace>MyApp.Models</FourDNamespace>
</PropertyGroup>
```

Generated for each data class:

- A sealed partial model with `Key`/`Stamp`, attributes mapped from catalog types, and
  relations as `JsonElement?` (the exact expanded shape is server-defined).
- A data-class wrapper with `Query()`, `GetAsync`, `CreateAsync`, `UpdateAsync`, `DeleteAsync`
  and dynamic JSON function wrappers.
- `AppDataStore` with wrappers, singleton accessors and datastore function wrappers.
- `FourDGeneratedSerialization` listing entity types.

Function signatures are deliberately dynamic (`IReadOnlyList<object?>?` / `JsonElement`) because
the catalog does not reliably expose parameter types. Typed function signatures require an
explicit manifest.

Generated output is deterministic for a given catalog and namespace. The CLI and generator use
the same emitter.
