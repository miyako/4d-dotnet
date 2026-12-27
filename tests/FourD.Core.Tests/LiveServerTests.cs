using System.Text.Json;
using FourD.Core;
using Xunit;

namespace FourD.Tests;

/// <summary>
/// Opt-in integration tests against tests/FourDTestServer. They are skipped unless
/// FOURD_LIVE_REST_URI is set (for example http://127.0.0.1:18081/rest/).
/// </summary>
public sealed class LiveServerTests
{
    private static string? RestUri => Environment.GetEnvironmentVariable("FOURD_LIVE_REST_URI");

    private static FourDProfile CreateProfile()
    {
        return new FourDProfileBuilder()
            .ServerUri(new Uri(RestUri!))
            .Authentication(FourDAuthentication.Directory())
            .AllowInsecureHttp()
            .Session(s => s.Persistence(FourDSessionPersistence.Memory))
            .Build() with { Name = "live", MaxRetries = 0 };
    }

    [Fact]
    [Trait("Category", "Live")]
    public async Task Live_catalog_login_query_crud_and_function()
    {
        if (string.IsNullOrWhiteSpace(RestUri)) return;

        await using var client = new FourDClient(CreateProfile());
        var login = await client.SignInAsync(FourDCredentials.FromDirectory("Administrator", ""));
        Assert.Equal(FourDAuthenticationState.Authenticated, login.State);
        Assert.NotNull(client.Session);
        Assert.StartsWith("4DSID_", client.Session!.CookieName);

        var catalog = await client.Catalog.GetAsync();
        Assert.Contains(catalog.DataClasses, d => d.Name == "Customer");
        Assert.Contains(catalog.DataClasses, d => d.Name == "Order");

        var page = await client.DataClass("Customer").QueryAsync(new FourDQuery
        {
            Filter = "name = :1",
            Parameters = ["Acme"],
            Attributes = ["name", "city", "points"],
            Top = 10
        });
        Assert.Equal(1, page.Count);
        Assert.NotEmpty(page.Items);
        Assert.Equal("Acme", FourDJson.GetString(page.Items[0], "name"));

        var detail = await client.DataClass("Customer").GetEntityAsync(1, ["orders"]);
        Assert.True(FourDJson.TryGetProperty(detail, "orders", out var orders));
        Assert.True(FourDJson.TryGetProperty(orders, "__ENTITIES", out var orderItems));
        Assert.Equal(JsonValueKind.Array, orderItems.ValueKind);

        var created = await client.DataClass("Customer").CreateAsync(new
        {
            name = "SDK Live " + Guid.NewGuid().ToString("N"),
            city = "Tokyo",
            salesRep = "alice",
            points = 1,
            active = true
        });
        var key = FourDJson.EntityKey(created) ?? throw new Xunit.Sdk.XunitException("Missing __KEY.");
        var stamp = FourDJson.EntityStamp(created);
        try
        {
            var updated = await client.DataClass("Customer").UpdateAsync(key, new { points = 7 }, stamp);
            Assert.Equal(7, FourDJson.GetInt64(updated, "points"));

            var echoed = await client.DataClass("Customer")
                .InvokeFunctionAsync("echoText", ["hello from live test"]);
            Assert.Equal("hello from live test", echoed.GetString());

            var incremented = await client.DataClass("Customer")
                .InvokeEntityFunctionAsync(key, "addPoints", [2.5]);
            Assert.Equal(9.5, incremented.GetProperty("points").GetDouble());
        }
        finally
        {
            var current = await client.DataClass("Customer").GetEntityAsync(key);
            var currentStamp = FourDJson.EntityStamp(current) ?? stamp;
            await client.DataClass("Customer").DeleteAsync(key, currentStamp);
        }
    }
}
