using System.Text.Json;
using FourD.Core;
using FourD.Maui;

namespace FourDApp.Services;

/// <summary>Sample application service. Business rules and permissions stay on 4D Server.</summary>
public sealed class CustomerService
{
    private readonly IFourDClient _client;
    public CustomerService(IFourDClientFactory factory) => _client = factory.GetClient();

    public async Task SignInAsync(CancellationToken ct = default)
    {
        var result = await ((FourDClient)_client).SignInAsync(
            new FourDCredentials { Username = "demo", Password = "" }, ct);
        if (result.State != FourDAuthenticationState.Authenticated)
            throw new InvalidOperationException("Sign-in requires attention: " + result.StatusText);
    }

    public async Task<JsonElement> FirstCustomerAsync(CancellationToken ct = default)
    {
        var page = await _client.DataClass("Customer")
            .Query().OrderBy("name").Top(1).ExecuteAsync(ct);
        return page.Items.Count > 0 ? page.Items[0] : FourDJson.EmptyObject();
    }
}
