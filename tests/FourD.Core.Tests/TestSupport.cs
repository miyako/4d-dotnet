using System.Net.Http;
using System.Text;
using System.Text.Json;
using FourD.Core;

namespace FourD.Tests;

internal sealed class FakeTransport : IFourDTransport
{
    private readonly Func<FourDRequest, FourDRequestContext, FourDResponse> _handler;
    public FakeTransport(Func<FourDRequest, FourDRequestContext, FourDResponse> handler) => _handler = handler;
    public List<FourDRequest> Requests { get; } = new();
    public List<string?> CorrelationIds { get; } = new();
    public Task<FourDResponse> SendAsync(FourDRequest request, FourDRequestContext context,
        CancellationToken cancellationToken = default)
    {
        lock (Requests)
        {
            Requests.Add(request);
            CorrelationIds.Add(context.CorrelationId);
        }
        return Task.FromResult(_handler(request, context));
    }

    public static FourDResponse Json(int status, object body, params string[] setCookies) => new()
    {
        StatusCode = status,
        RequestUri = new Uri("https://example.test/rest/"),
        Body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(body)),
        ContentType = "application/json",
        SetCookies = setCookies
    };
}

internal static class TestProfiles
{
    public static FourDProfile Create(bool allowInsecure = true, string auth = "directory") => new FourDProfileBuilder()
        .ServerUri(new Uri("https://example.test"))
        .Authentication(auth == "authentify"
            ? FourDAuthentication.Authentify("$catalog/authentify")
            : FourDAuthentication.Directory())
        .AllowInsecureHttp(allowInsecure)
        .Build() with
        {
            Name = "test", MaxRetries = 0,
            Session = new FourDSessionOptions { Persistence = FourDSessionPersistence.Secure }
        };
}
