using System.Text.Json;
using System.Text.Json.Nodes;

namespace FourD.Core;

public sealed record FourDUser(string Identity, string? DisplayName = null, string? Email = null);

public sealed record FourDNavigationContext(
    string DataClass, object? EntityPrimaryKey = null,
    string? RelationName = null, object? ParentPrimaryKey = null,
    string? ParentRelationName = null, string? ParentDataClass = null);

/// <summary>Immutable per-request context snapshot. Later identity/navigation changes never mutate it.</summary>
public sealed record FourDContext
{
    public required string ProfileName { get; init; }
    public FourDSession? Session { get; init; }
    public FourDUser? User { get; init; }
    public JsonObject? UserInfo { get; init; }
    public FourDDeviceInfo? Device { get; init; }
    public FourDApplicationInfo? Application { get; init; }
    public string? Language { get; init; }
    public FourDNavigationContext? Navigation { get; init; }
    public required string CorrelationId { get; init; }

    public static JsonObject? ToJsonObject(JsonElement? element)
    {
        if (element is not { ValueKind: JsonValueKind.Object } e) return null;
        return JsonNode.Parse(e.GetRawText()) as JsonObject;
    }

    public static JsonElement? ToElement(JsonObject? node) =>
        node is null ? null : JsonSerializer.SerializeToElement(node, FourDJson.Options);
}

public interface IFourDContextAccessor
{
    FourDContext Current { get; }
    IDisposable BeginScope(FourDContext context);
    void SetNavigation(FourDNavigationContext? navigation);
    void SetUserInfo(JsonObject? userInfo);
    FourDContext CreateSnapshot(string? profileName = null);
    event EventHandler<FourDContext>? ContextChanged;
    event EventHandler? AuthenticationChanged;
    event EventHandler? SessionChanged;
    event EventHandler? UserInfoChanged;
    event EventHandler? SyncChanged;
}

public sealed class FourDContextAccessor : IFourDContextAccessor
{
    private readonly AsyncLocal<FourDContext?> _ambient = new();
    private FourDContext _root;

    public FourDContextAccessor(FourDProfile profile)
    {
        _root = new FourDContext
        {
            ProfileName = profile.Name ?? profile.ServerUri.Host,
            Device = profile.Device,
            Application = profile.Application,
            Language = profile.Device?.Locale,
            CorrelationId = Guid.NewGuid().ToString("N")
        };
    }

    public FourDContext Current => _ambient.Value ?? _root;

    public IDisposable BeginScope(FourDContext context) => new Scope(this, _ambient.Value, context);

    public void SetNavigation(FourDNavigationContext? navigation)
    {
        if (_ambient.Value is not null)
        {
            _ambient.Value = _ambient.Value with { Navigation = navigation };
            ContextChanged?.Invoke(this, _ambient.Value);
            return;
        }
        _root = _root with { Navigation = navigation };
        ContextChanged?.Invoke(this, _root);
    }

    public void SetUserInfo(JsonObject? userInfo)
    {
        if (JsonNode.DeepEquals(_root.UserInfo, userInfo)) return;
        if (_ambient.Value is not null)
        {
            _ambient.Value = _ambient.Value with { UserInfo = userInfo };
        }
        else
        {
            _root = _root with { UserInfo = userInfo };
        }
        UserInfoChanged?.Invoke(this, EventArgs.Empty);
        ContextChanged?.Invoke(this, Current);
    }

    public void UpdateSession(FourDSession? session)
    {
        var user = session?.UserIdentity is null ? null : new FourDUser(session.UserIdentity);
        var userInfo = FourDContext.ToJsonObject(session?.UserInfo);
        if (_ambient.Value is not null)
            _ambient.Value = _ambient.Value with { Session = session, User = user, UserInfo = userInfo };
        else
            _root = _root with { Session = session, User = user, UserInfo = userInfo };
        SessionChanged?.Invoke(this, EventArgs.Empty);
        AuthenticationChanged?.Invoke(this, EventArgs.Empty);
        ContextChanged?.Invoke(this, Current);
    }

    public void RaiseSyncChanged() => SyncChanged?.Invoke(this, EventArgs.Empty);

    public FourDContext CreateSnapshot(string? profileName = null)
    {
        var current = Current;
        return current with
        {
            ProfileName = profileName ?? current.ProfileName,
            CorrelationId = Guid.NewGuid().ToString("N")
        };
    }

    public event EventHandler<FourDContext>? ContextChanged;
    public event EventHandler? AuthenticationChanged;
    public event EventHandler? SessionChanged;
    public event EventHandler? UserInfoChanged;
    public event EventHandler? SyncChanged;

    private sealed class Scope : IDisposable
    {
        private readonly FourDContextAccessor _owner;
        private readonly FourDContext? _previous;
        private bool _disposed;
        public Scope(FourDContextAccessor owner, FourDContext? previous, FourDContext context)
        {
            _owner = owner;
            _previous = previous;
            _owner._ambient.Value = context;
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _owner._ambient.Value = _previous;
        }
    }
}
