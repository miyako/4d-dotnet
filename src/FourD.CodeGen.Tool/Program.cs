using System.Text.Json;
using System.Text.Json.Nodes;
using FourD.CodeGen;
using FourD.Core;

return await FourDCommandLine.RunAsync(args);

internal static class FourDCommandLine
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "--help" or "-h" or "help")
        {
            PrintHelp();
            return 0;
        }
        if (args[0] is "--version")
        {
            Console.WriteLine("fourd 0.1.0-alpha");
            return 0;
        }
        try
        {
            return args[0] switch
            {
                "catalog" when args.Length > 1 && args[1] == "fetch" => await FetchAsync(args.Skip(2).ToArray()),
                "catalog" when args.Length > 1 && args[1] == "diff" => Diff(args.Skip(2).ToArray()),
                "codegen" => CodeGen(args.Skip(1).ToArray()),
                _ => Unknown(args)
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"fourd: {ex.Message}");
            return 1;
        }
    }

    private static int Unknown(string[] args)
    {
        Console.Error.WriteLine($"fourd: unknown command '{string.Join(' ', args)}'.");
        return 2;
    }

    private static async Task<int> FetchAsync(string[] args)
    {
        var options = Parse(args);
        var profileName = options.GetValueOrDefault("profile");
        ProjectProfile? configured = null;
        if (profileName is not null)
            configured = ProjectConfig.Load(Environment.CurrentDirectory, profileName);
        var server = options.GetValueOrDefault("server") ?? configured?.Server
                     ?? throw new InvalidOperationException("--server or --profile with fourd.json is required.");
        var output = options.GetValueOrDefault("output") ??
                     throw new InvalidOperationException("--output is required.");
        var authKind = options.GetValueOrDefault("auth") ??
                       (configured?.Authentication ?? "directory");
        var insecure = options.ContainsKey("insecure") || (configured?.AllowInsecureHttp ?? false);
        var builder = new FourDProfileBuilder()
            .ServerUri(new Uri(server))
            .Protocol(FourDProtocol.Rest)
            .AllowInsecureHttp(insecure);
        if (authKind.Equals("authentify", StringComparison.OrdinalIgnoreCase))
            builder = builder.Authentication(FourDAuthentication.Authentify(
                options.GetValueOrDefault("authentify-path") ?? configured?.AuthentifyPath ?? "$catalog/authentify"));
        else
            builder = builder.Authentication(FourDAuthentication.Directory());
        if (configured is not null)
        {
            if (!string.IsNullOrWhiteSpace(configured.ApplicationName))
                builder = builder.Header("X-4D-Application", configured.ApplicationName!);
        }
        foreach (var header in GetAll(args, "--header"))
        {
            var parts = header.Split('=', 2);
            if (parts.Length == 2) builder = builder.Header(parts[0], parts[1]);
        }
        var profile = builder.Build() with { Name = profileName ?? "cli" };

        await using var client = new FourDClient(profile);
        var username = options.GetValueOrDefault("username") ?? configured?.Username;
        var password = options.GetValueOrDefault("password") ?? ResolvePassword(configured?.PasswordEnv);
        if (username is not null || (authKind.Equals("authentify", StringComparison.OrdinalIgnoreCase) && password is not null))
        {
            var credentials = new FourDCredentials
            {
                Username = username,
                Email = options.GetValueOrDefault("email"),
                Password = password
            };
            var result = await client.SignInAsync(credentials);
            if (result.State != FourDAuthenticationState.Authenticated)
                throw new InvalidOperationException($"Authentication did not complete (state: {result.State}).");
        }

        var catalog = await client.Catalog.GetAllAsync();
        var json = FourDJson.IndentedOptions;
        if (args.Contains("--write-catalog-all"))
            json = FourDJson.IndentedOptions;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        await File.WriteAllTextAsync(output, JsonSerializer.Serialize(catalog, json));
        Console.WriteLine($"Catalog written to {output}.");
        return 0;
    }

    private static int CodeGen(string[] args)
    {
        var options = Parse(args);
        var catalogPath = options.GetValueOrDefault("catalog") ??
                          throw new InvalidOperationException("--catalog is required.");
        var output = options.GetValueOrDefault("output") ?? throw new InvalidOperationException("--output is required.");
        var ns = options.GetValueOrDefault("namespace") ?? "FourD.Generated";
        var json = File.ReadAllText(catalogPath);
        var result = FourDCodeGenerator.Generate(json, new FourDCodeGenOptions
        {
            Namespace = ns,
            Nullable = !options.ContainsKey("no-nullable"),
            GenerateStore = !options.ContainsKey("no-store")
        });
        Directory.CreateDirectory(output);
        foreach (var file in result.Files)
            File.WriteAllText(Path.Combine(output, file.Name), file.Content);
        var actionsPath = options.GetValueOrDefault("actions");
        if (actionsPath is not null)
        {
            var actions = File.ReadAllText(actionsPath);
            File.WriteAllText(Path.Combine(output, "FourDActions.g.cs"),
                FourDActionModelGenerator.Generate(actions, ns));
        }
        foreach (var warning in result.Warnings) Console.Error.WriteLine($"warning: {warning}");
        Console.WriteLine($"Generated {result.Files.Count} file(s) in {output}.");
        return 0;
    }

    private static int Diff(string[] args)
    {
        var options = Parse(args);
        var oldPath = options.GetValueOrDefault("old") ?? throw new InvalidOperationException("--old is required.");
        var newPath = options.GetValueOrDefault("new") ?? throw new InvalidOperationException("--new is required.");
        var result = FourDCatalogDiff.Compare(File.ReadAllText(oldPath), File.ReadAllText(newPath));
        if (options.ContainsKey("json"))
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                result.AddedDataClasses, result.RemovedDataClasses, result.AddedAttributes,
                result.RemovedAttributes, result.AddedRelations, result.RemovedRelations,
                result.AddedFunctions, result.RemovedFunctions, result.HasChanges
            }, FourDJson.IndentedOptions));
        else
            Console.WriteLine(result.ToText());
        return 0;
    }

    private static string? ResolvePassword(string? envName)
    {
        if (string.IsNullOrWhiteSpace(envName)) return null;
        return Environment.GetEnvironmentVariable(envName);
    }

    private static Dictionary<string, string> Parse(string[] args)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i][2..];
            var eq = key.IndexOf('=');
            if (eq >= 0)
            {
                result[key[..eq]] = key[(eq + 1)..];
                continue;
            }
            if (i + 1 < args.Length && !args[i + 1].StartsWith("--"))
            {
                result[key] = args[++i];
            }
            else
            {
                result[key] = "";
            }
        }
        return result;
    }

    private static IEnumerable<string> GetAll(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
            if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase)) yield return args[i + 1];
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            fourd - 4D .NET SDK catalog and code generation tool

            Commands:
              fourd catalog fetch --profile <name> --output <catalog.json>
                                  [--server <url>] [--auth directory|authentify]
                                  [--username <name>] [--password <value>] [--insecure]
              fourd catalog fetch --server <url> --output <catalog.json> [...]
              fourd catalog diff --old <catalog.json> --new <catalog.json> [--json]
              fourd codegen --catalog <catalog.json> --namespace <ns> --output <dir>
                            [--actions <actions.json>] [--no-store] [--no-nullable]

            Credentials should be provided through FOURD_PASSWORD (or fourd.json passwordEnv),
            never committed to source control.
            """);
    }
}

internal sealed record ProjectProfile(
    string Server, string Authentication, string? AuthentifyPath, string? Username,
    string? PasswordEnv, bool AllowInsecureHttp, string? ApplicationName);

internal static class ProjectConfig
{
    public static ProjectProfile Load(string directory, string profileName)
    {
        var path = Path.Combine(directory, "fourd.json");
        if (!File.Exists(path))
            throw new FileNotFoundException($"fourd.json was not found in '{directory}'.", path);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (!FourDJson.TryGetProperty(doc.RootElement, "profiles", out var profiles) ||
            !FourDJson.TryGetProperty(profiles, profileName, out var profile))
            throw new InvalidOperationException($"Profile '{profileName}' was not found in fourd.json.");
        return new ProjectProfile(
            FourDJson.GetString(profile, "server") ?? throw new InvalidOperationException("profile.server is required."),
            FourDJson.GetString(profile, "authentication") ?? "directory",
            FourDJson.GetString(profile, "authentifyPath"),
            FourDJson.GetString(profile, "username"),
            FourDJson.GetString(profile, "passwordEnv"),
            profile.TryGetProperty("allowInsecureHttp", out var insecure) && insecure.ValueKind == JsonValueKind.True,
            FourDJson.GetString(profile, "applicationName"));
    }
}
