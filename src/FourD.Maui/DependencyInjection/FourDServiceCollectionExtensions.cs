using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FourD.Maui;

public interface IFourDClientFactory : IAsyncDisposable
{
    IFourDClient GetClient(string? profileName = null);
    IReadOnlyCollection<string> ConfiguredProfiles { get; }
}

/// <summary>
/// DI integration for MAUI (or any .NET host). One client/session instance is maintained per profile;
/// profile and identity isolation is preserved by design.
/// </summary>
public static class FourDServiceCollectionExtensions
{
    public static IServiceCollection AddFourD(this IServiceCollection services, Action<FourDOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        var options = new FourDOptions();
        configure(options);
        options.GetProfile(); // validates default profile selection early
        services.AddSingleton(options);
        services.TryAddSingleton<IFourDSecureStore, InMemoryFourDSecureStore>();
        services.TryAddSingleton<IFourDDiagnostics, NullFourDDiagnostics>();
        services.TryAddSingleton<IFourDClientFactory, FourDMauiClientFactory>();
        services.TryAddSingleton(provider =>
        {
            var factory = provider.GetRequiredService<IFourDClientFactory>();
            var profileName = options.DefaultProfile;
            return provider.GetService<IFourDProfileSelection>()?.SelectedProfile ?? profileName ?? options.Profiles.Keys.First();
        });
        return services;
    }

    public static IServiceCollection AddFourD(this IServiceCollection services, Action<FourDOptions> configure,
        IFourDTransport transport)
    {
        services.AddFourD(configure);
        services.AddSingleton(transport);
        return services;
    }
}

public interface IFourDProfileSelection
{
    string? SelectedProfile { get; set; }
}

public sealed class FourDProfileSelection : IFourDProfileSelection
{
    public string? SelectedProfile { get; set; }
}

public sealed class FourDMauiClientFactory : IFourDClientFactory
{
    private readonly FourDOptions _options;
    private readonly IFourDSecureStore _secureStore;
    private readonly IFourDDiagnostics _diagnostics;
    private readonly IFourDTransport? _transport;
    private readonly Dictionary<string, FourDClient> _clients = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public FourDMauiClientFactory(FourDOptions options, IFourDSecureStore secureStore,
        IFourDDiagnostics diagnostics, IFourDTransport? transport = null)
    {
        _options = options;
        _secureStore = secureStore;
        _diagnostics = diagnostics;
        _transport = transport;
    }

    public IReadOnlyCollection<string> ConfiguredProfiles => _options.Profiles.Keys.ToArray();

    public IFourDClient GetClient(string? profileName = null)
    {
        var name = profileName ?? _options.DefaultProfile ??
                   throw new InvalidOperationException("No default FourD profile is configured.");
        lock (_gate)
        {
            if (_clients.TryGetValue(name, out var existing)) return existing;
            var profile = _options.GetProfile(name);
            var client = new FourDClient(profile, _transport, _secureStore, _diagnostics);
            _clients[name] = client;
            return client;
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients.Values)
            await client.DisposeAsync().ConfigureAwait(false);
        _clients.Clear();
    }
}
