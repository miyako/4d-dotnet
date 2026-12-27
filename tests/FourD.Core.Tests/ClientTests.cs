using System.Net.Http;
using System.Text.Json;
using FourD.Core;
using Xunit;

namespace FourD.Tests;

public sealed class ClientTests
{
    [Fact]
    public async Task Directory_login_sends_headers_and_stores_cookie()
    {
        var transport = new FakeTransport((request, context) =>
        {
            Assert.Equal("$directory/login", request.RelativePath);
            Assert.Equal("alice", context.AuthenticationHeaders["4D-USERNAME"]);
            Assert.Equal("s3cret", context.AuthenticationHeaders["4D-PASSWORD"]);
            return FakeTransport.Json(200, new { userIdentity = "alice", userInfo = new { lang = "en" } },
                "WASID4D=token123; Path=/; HttpOnly");
        });
        var store = new InMemoryFourDSecureStore();
        await using var client = new FourDClient(TestProfiles.Create(), transport, store);
        var result = await client.SignInAsync(FourDCredentials.FromDirectory("alice", "s3cret"));
        Assert.Equal(FourDAuthenticationState.Authenticated, result.State);
        Assert.Equal("alice", result.UserIdentity);
        Assert.Equal("token123", client.Session!.CookieValue);
        Assert.NotNull(await store.GetAsync(client.SessionManager.StorageKey));
        Assert.Equal("alice", client.Context.Current.User?.Identity);
    }

    [Fact]
    public async Task Concurrent_sign_in_is_single_flight()
    {
        var loginCalls = 0;
        var transport = new FakeTransport((request, context) =>
        {
            Interlocked.Increment(ref loginCalls);
            Thread.Sleep(50);
            return FakeTransport.Json(200, new { userIdentity = "bob" }, "WASID4D=abc; Path=/");
        });
        await using var client = new FourDClient(TestProfiles.Create(), transport);
        var tasks = Enumerable.Range(0, 8)
            .Select(_ => client.SignInAsync(FourDCredentials.FromDirectory("bob", "pw"))).ToArray();
        await Task.WhenAll(tasks);
        Assert.Equal(1, loginCalls);
    }

    [Fact]
    public async Task Unauthenticated_401_is_not_retried()
    {
        var transport = new FakeTransport((request, context) => FakeTransport.Json(401,
            new { __STATUS = new { status = 401, message = "Not authenticated" } }));
        await using var client = new FourDClient(TestProfiles.Create(), transport);
        var request = FourDRequest.Get("Customer('1')");
        var ex = await Assert.ThrowsAsync<FourDAuthenticationException>(() => client.SendAsync(request));
        Assert.Equal(401, ex.HttpStatusCode);
        Assert.Single(transport.Requests);
    }

    [Fact]
    public async Task State_changing_requests_are_never_retried()
    {
        var transport = new FakeTransport((request, context) => FakeTransport.Json(503,
            new { __STATUS = new { status = 503, message = "Unavailable" } }));
        await using var client = new FourDClient(TestProfiles.Create(), transport);
        var profile = TestProfiles.Create() with { MaxRetries = 3, InitialRetryDelay = TimeSpan.Zero };
        await using var clientWithRetries = new FourDClient(profile, transport);
        var request = FourDRequest.Post("Customer", new { name = "A" });
        await Assert.ThrowsAsync<FourDServerException>(() => clientWithRetries.SendAsync(request));
        Assert.Single(transport.Requests);
    }

    [Fact]
    public async Task Protocol_status_in_body_maps_to_validation_error()
    {
        var transport = new FakeTransport((request, context) => FakeTransport.Json(200,
            new { __STATUS = new { status = 400, message = "Invalid value" }, __entity = new { name = "A" } }));
        await using var client = new FourDClient(TestProfiles.Create(), transport);
        await Assert.ThrowsAsync<FourDValidationException>(() => client.SendAsync(FourDRequest.Post("Customer", new { name = "A" })));
    }

    [Fact]
    public async Task Download_rejects_cross_origin_url()
    {
        var transport = new FakeTransport((request, context) => FakeTransport.Json(200, new { }));
        await using var client = new FourDClient(TestProfiles.Create(), transport);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.DownloadAsync("https://evil.example/file.png"));
        Assert.Empty(transport.Requests);
    }

    [Fact]
    public async Task Retry_policy_retries_only_idempotent_requests()
    {
        var policy = new FourDRetryPolicy { MaxRetries = 2, InitialDelay = TimeSpan.Zero };
        Assert.True(policy.IsRetryable(FourDRequest.Get("x"), 503));
        Assert.False(policy.IsRetryable(FourDRequest.Post("x"), 503));
        Assert.False(policy.IsRetryable(FourDRequest.Get("x"), 400));
    }

    [Fact]
    public async Task Catalog_parses_fields_relations_and_raises_drift()
    {
        var calls = 0;
        var transport = new FakeTransport((request, context) =>
        {
            Interlocked.Increment(ref calls);
            return FakeTransport.Json(200, calls == 1
                ? new { dataClasses = new[] { new { name = "Customer", attributes = new[] { new { name = "name", type = "string" } } } } }
                : new { dataClasses = new[] { new { name = "Customer" }, new { name = "Order" } } });
        });
        await using var client = new FourDClient(TestProfiles.Create(), transport);
        var first = await client.Catalog.GetAsync();
        Assert.Single(first.DataClasses);
        Assert.Equal("name", first.FindDataClass("Customer")!.Attributes[0].Name);
        FourDSchemaChangedEventArgs? changed = null;
        client.Catalog.SchemaChanged += (_, e) => changed = e;
        await client.Catalog.RefreshAsync();
        Assert.NotNull(changed);
        Assert.Contains("Order", changed!.AddedDataClasses);
    }

    [Fact]
    public void Profiles_reject_http_without_explicit_opt_in()
    {
        var profile = new FourDProfile { ServerUri = new Uri("http://example.test") };
        Assert.Throws<InvalidOperationException>(() => profile.Validate());
        var optedIn = profile with { AllowInsecureHttp = true };
        optedIn.Validate();
    }
}
