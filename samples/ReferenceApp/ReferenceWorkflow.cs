using System.Text.Json;
using FourD.Core;
using FourD.Offline;
using FourD.Maui;

namespace ReferenceApp;

/// <summary>
/// Platform-neutral reference workflow covering the acceptance scenarios that do not require a
/// MAUI device. A MAUI page or service binds to these calls; no business rule is implemented here.
/// No endpoint is called unless it is part of the public REST SDK surface or a server-configured
/// exposed function/action.
/// </summary>
public sealed class ReferenceWorkflow
{
    private readonly IFourDClientFactory _factory;
    private readonly string _installationId;
    private readonly FourDSyncOptions _sync;
    private FourDOfflineManager? _offline;

    public ReferenceWorkflow(IFourDClientFactory factory, string installationId, FourDSyncOptions? sync = null)
    {
        _factory = factory;
        _installationId = installationId;
        _sync = sync ?? new FourDSyncOptions()
            .Define("Customer", d => d.Filter("salesRep = :1").ParametersFromUserInfo("salesRep"));
    }

    public IFourDClient Client(string? profile = null) => _factory.GetClient(profile);
    public FourDOfflineManager Offline => _offline ?? throw new InvalidOperationException("Open offline first.");
    public FourDOutboxProcessor Outbox(string? profile = null) => new(Client(profile), Offline.Store);

    public async Task<FourDAuthResult> SignInAsync(string? profile, string username, string password,
        CancellationToken ct = default) =>
        await ((FourDClient)Client(profile)).SignInAsync(
            FourDCredentials.FromDirectory(username, password), ct).ConfigureAwait(false);

    public async Task<FourDSession?> RestoreSessionAsync(string? profile = null, CancellationToken ct = default) =>
        await ((FourDClient)Client(profile)).RestoreSessionAsync(ct).ConfigureAwait(false);

    public async Task<FourDCatalog> InspectCatalogAsync(string? profile = null, CancellationToken ct = default) =>
        await Client(profile).Catalog.GetAsync(ct).ConfigureAwait(false);

    public async Task<FourDPage<JsonElement>> LoadCustomerPageAsync(string? profile, string filter,
        object? parameter, int skip = 0, int top = 20, CancellationToken ct = default) =>
        await Client(profile).DataClass("Customer").QueryAsync(new FourDQuery
        {
            Filter = filter, Parameters = [parameter], Skip = skip, Top = top, OrderBy = "name"
        }, ct).ConfigureAwait(false);

    public Task<JsonElement> LoadCustomerDetailAsync(string? profile, object key, CancellationToken ct = default) =>
        Client(profile).DataClass("Customer").GetEntityAsync(key, new[] { "orders" }, ct);

    public Task<JsonElement> CreateCustomerAsync(string? profile, object customer, CancellationToken ct = default) =>
        Client(profile).DataClass("Customer").CreateAsync(customer, ct);

    public Task<JsonElement> UpdateCustomerAsync(string? profile, object key, object patch, string? stamp,
        CancellationToken ct = default) =>
        Client(profile).DataClass("Customer").UpdateAsync(key, patch, stamp, ct);

    public Task DeleteCustomerAsync(string? profile, object key, string? stamp, CancellationToken ct = default) =>
        Client(profile).DataClass("Customer").DeleteAsync(key, stamp, ct);

    public Task<JsonElement> InvokeCustomerFunctionAsync(string? profile, string function,
        IReadOnlyList<object?> arguments, CancellationToken ct = default) =>
        Client(profile).DataClass("Customer").InvokeFunctionAsync(function, arguments, ct);

    public async Task<FourDMediaContent> DownloadCustomerImageAsync(string? profile, object key,
        CancellationToken ct = default) =>
        await Client(profile).DownloadAsync($"/rest/Customer({key})/picture", ct).ConfigureAwait(false);

    public Task<FourDUploadedFile> UploadAsync(string? profile, Stream stream, string fileName, string contentType,
        CancellationToken ct = default) =>
        Client(profile).UploadAsync(stream, fileName, contentType, ct);

    public async Task OpenOfflineAsync(string? profile, string root, CancellationToken ct = default)
    {
        var client = Client(profile);
        await ((FourDClient)client).RestoreSessionAsync(ct).ConfigureAwait(false);
        _offline = await FourDOfflineBootstrap.CreateAsync(client, _sync, root, _installationId, ct)
            .ConfigureAwait(false);
    }

    public Task<FourDPage<JsonElement>> ReadCachedCustomersAsync(int top = 50, CancellationToken ct = default) =>
        Offline.ReadCachedPageAsync("Customer", 0, top, ct);

    public Task PullCustomersAsync(CancellationToken ct = default) =>
        Offline.PullAsync("Customer", ct);

    public Task<string> QueueCustomerUpdateAsync(object key, object patch, string? stamp,
        CancellationToken ct = default) =>
        Offline.EnqueueAsync(FourDOperationKind.Update, "Customer",
            new { key, patch, stamp }, ct: ct);

    public Task ProcessOutboxAsync(string? profile = null, CancellationToken ct = default) =>
        Outbox(profile).ProcessAsync(ct);

    public Task<IReadOnlyList<FourDOperation>> GetConflictsAsync(CancellationToken ct = default) =>
        Offline.Store.GetOperationsAsync(FourDOutboxState.Conflict, 100, ct);

    public async Task<IReadOnlyList<FourDOperation>> GetRejectedAsync(CancellationToken ct = default) =>
        await Offline.Store.GetOperationsAsync(FourDOutboxState.Rejected, 100, ct).ConfigureAwait(false);

    public async Task EditAndResubmitRejectedAsync(string operationId, object newParameters,
        CancellationToken ct = default)
    {
        await Offline.Store.EditRejectedAsync(operationId, FourDJson.ToElement(newParameters), ct)
            .ConfigureAwait(false);
        await Offline.Store.ResubmitAsync(operationId, ct).ConfigureAwait(false);
    }

    public async Task SignOutAndKeepCacheAsync(string? profile = null, CancellationToken ct = default)
    {
        await ((FourDClient)Client(profile)).SignOutAsync(ct: ct).ConfigureAwait(false);
        // Cache and outbox intentionally stay on disk for the signed-in identity; use a different
        // installation/profile partition to avoid crossing identities.
    }

    public async ValueTask DisposeAsync()
    {
        if (_offline is not null) await _offline.DisposeAsync().ConfigureAwait(false);
        await _factory.DisposeAsync().ConfigureAwait(false);
    }
}
