using System.Text;
using System.Text.Json;

namespace FourD.Core.QMobile;

/// <summary>Registry of QMobile wire capabilities. Nothing is available until a fixture capture proves it.</summary>
public sealed class FourDQMobileCapabilityRegistry
{
    private readonly Dictionary<string, FourDCompatibilityStatus> _capabilities = new(StringComparer.OrdinalIgnoreCase);

    public static FourDQMobileCapabilityRegistry Default { get; } = CreateDefault();

    public FourDCompatibilityStatus GetStatus(string capability) =>
        _capabilities.TryGetValue(capability, out var status) ? status : FourDCompatibilityStatus.Unsupported;

    public void Register(string capability, FourDCompatibilityStatus status, string? fixture = null)
    {
        _capabilities[capability] = status;
        if (fixture is not null) _fixtures[capability] = fixture;
    }

    private readonly Dictionary<string, string> _fixtures = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyDictionary<string, string> Fixtures => _fixtures;

    public void EnsureAvailable(string capability)
    {
        var status = GetStatus(capability);
        if (status is FourDCompatibilityStatus.Verified or FourDCompatibilityStatus.FixtureVerified) return;
        throw new FourDProtocolException(
            $"QMobile capability '{capability}' is {status}. Capture and verify the wire contract before use.");
    }

    private static FourDQMobileCapabilityRegistry CreateDefault()
    {
        var r = new FourDQMobileCapabilityRegistry();
        foreach (var capability in new[]
                 {
                     "auth.guest", "auth.email", "action.metadata", "action.invoke",
                     "context.header", "sync.delta", "webview.dismiss", "webview.status", "webview.logger"
                 })
            r.Register(capability, FourDCompatibilityStatus.Unsupported);
        return r;
    }
}

public static class FourDQMobileContextHeader
{
    public const string HeaderName = "X-QMobile-Context";

    /// <summary>Builds the documented Open URL context header shape (base64 JSON). Provisional until captured.</summary>
    public static string Encode(FourDNavigationContext context)
    {
        var payload = new Dictionary<string, object?>
        {
            ["dataClass"] = context.DataClass,
            ["entityPrimaryKey"] = context.EntityPrimaryKey,
            ["relationName"] = context.RelationName,
            ["parentPrimaryKey"] = context.ParentPrimaryKey,
            ["parentRelationName"] = context.ParentRelationName,
            ["parentDataClass"] = context.ParentDataClass
        };
        var json = JsonSerializer.Serialize(payload, FourDJson.Options);
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }

    public static FourDNavigationContext Decode(string base64)
    {
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(base64));
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        return new FourDNavigationContext(
            FourDJson.GetString(root, "dataClass") ?? "",
            FourDJson.GetString(root, "entityPrimaryKey"),
            FourDJson.GetString(root, "relationName"),
            FourDJson.GetString(root, "parentPrimaryKey"),
            FourDJson.GetString(root, "parentRelationName"),
            FourDJson.GetString(root, "parentDataClass"));
    }
}

public static class FourDCapabilities
{
    public static readonly IReadOnlyDictionary<string, (FourDCompatibilityStatus Status, string Note)> Default =
        new Dictionary<string, (FourDCompatibilityStatus, string)>(StringComparer.OrdinalIgnoreCase)
        {
            ["rest.root-and-uri"] = (FourDCompatibilityStatus.FixtureVerified, "Fake-handler coverage; needs real-server smoke test."),
            ["rest.directory-login"] = (FourDCompatibilityStatus.Provisional, "Header names and success payload need capture."),
            ["rest.authentify"] = (FourDCompatibilityStatus.Provisional, "Configurable exposed function; success semantics unverified."),
            ["rest.catalog"] = (FourDCompatibilityStatus.FixtureVerified, "Flexible parser for $catalog/$all."),
            ["rest.query"] = (FourDCompatibilityStatus.FixtureVerified, "$filter/$params/$orderby serialization covered by fixtures."),
            ["rest.entity-crud"] = (FourDCompatibilityStatus.Provisional, "Paths and stamp protection need real-server verification."),
            ["rest.entity-set"] = (FourDCompatibilityStatus.Provisional, "Creation/continuation/release syntax unverified."),
            ["rest.functions"] = (FourDCompatibilityStatus.Provisional, "JSON-array POST and result envelope unverified."),
            ["rest.upload"] = (FourDCompatibilityStatus.Provisional, "$upload body format and flags unverified."),
            ["rest.media"] = (FourDCompatibilityStatus.Provisional, "Authenticated download path/options need fixtures."),
            ["rest.date-time"] = (FourDCompatibilityStatus.Provisional, "Converter based on study examples, not captured values."),
            ["rest.expiry-recovery"] = (FourDCompatibilityStatus.Provisional, "401 single-flight retry is a starting point only."),
            ["qmobile.all"] = (FourDCompatibilityStatus.Unsupported, "Requires captured mobile traffic and a compatibility matrix.")
        };
}
