namespace FourD.Core;

/// <summary>Secure persistence abstraction. MAUI implements this with SecureStorage.</summary>
public interface IFourDSecureStore
{
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);
    Task SetAsync(string key, string value, CancellationToken cancellationToken = default);
    Task RemoveAsync(string key, CancellationToken cancellationToken = default);
}

/// <summary>Process-local store. Never use for production session persistence.</summary>
public sealed class InMemoryFourDSecureStore : IFourDSecureStore
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(_values.TryGetValue(key, out var v) ? v : null);
    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        _values[key] = value;
        return Task.CompletedTask;
    }
    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        _values.Remove(key);
        return Task.CompletedTask;
    }
}

public sealed record FourDCredentials
{
    public string? Username { get; init; }
    public string? Password { get; init; }
    public string? Email { get; init; }
    public System.Text.Json.JsonElement? Payload { get; init; }
    public static FourDCredentials FromDirectory(string username, string password) =>
        new() { Username = username, Password = password };
    public static FourDCredentials FromEmail(string email) => new() { Email = email };
}

public interface IFourDSession
{
    string Id { get; }
    string ProfileName { get; }
    string CookieName { get; }
    string CookieValue { get; }
    DateTimeOffset? ExpiresAt { get; }
    string? UserIdentity { get; }
    System.Text.Json.JsonElement? UserInfo { get; }
    string CookieHeader { get; }
    bool IsExpired(DateTimeOffset? now = null);
}

public sealed record FourDSession : IFourDSession
{
    public required string Id { get; init; }
    public required string ProfileName { get; init; }
    public required string CookieName { get; init; }
    public required string CookieValue { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }
    public string? UserIdentity { get; init; }
    public System.Text.Json.JsonElement? UserInfo { get; init; }
    public string? StatusText { get; init; }
    public bool IsExpired(DateTimeOffset? now = null) =>
        ExpiresAt is not null && ExpiresAt <= (now ?? DateTimeOffset.UtcNow);
    public string CookieHeader => $"{CookieName}={CookieValue}";
}
