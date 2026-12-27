using System.Text.Json;
using FourD.Core;

var server = Environment.GetEnvironmentVariable("FOURD_SERVER")
             ?? throw new InvalidOperationException("FOURD_SERVER is required.");
var username = Environment.GetEnvironmentVariable("FOURD_USERNAME")
               ?? throw new InvalidOperationException("FOURD_USERNAME is required.");
var password = Environment.GetEnvironmentVariable("FOURD_PASSWORD")
               ?? throw new InvalidOperationException("FOURD_PASSWORD is required.");
var output = args.Length > 0 ? args[0] : "capture.jsonl";
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);

var profile = new FourDProfileBuilder()
    .ServerUri(new Uri(server))
    .Authentication(FourDAuthentication.Directory())
    .AllowInsecureHttp(string.Equals(Environment.GetEnvironmentVariable("FOURD_ALLOW_INSECURE"), "true",
        StringComparison.OrdinalIgnoreCase))
    .Build() with { Name = "capture" };

using var http = new HttpFourDTransport();
var recording = new RecordingTransport(http, output);
await using var client = new FourDClient(profile, recording);
var login = await client.SignInAsync(FourDCredentials.FromDirectory(username, password));
Console.WriteLine($"Capture sign-in state: {login.State}");
await client.Catalog.GetAllAsync();
Console.WriteLine($"Capture written to {output}. Review for sensitive data before committing.");

internal sealed class RecordingTransport : IFourDTransport
{
    private readonly IFourDTransport _inner;
    private readonly StreamWriter _writer;

    public RecordingTransport(IFourDTransport inner, string path)
    {
        _inner = inner;
        _writer = new StreamWriter(path, append: true) { AutoFlush = true };
    }

    public async Task<FourDResponse> SendAsync(FourDRequest request, FourDRequestContext context,
        CancellationToken cancellationToken = default)
    {
        var response = await _inner.SendAsync(request, context, cancellationToken).ConfigureAwait(false);
        var record = new
        {
            capturedAt = DateTimeOffset.UtcNow,
            provenance = "captured by eng/protocol-capture; review before use",
            request = new
            {
                method = request.Method.Method,
                relativePath = request.RelativePath,
                query = request.Query,
                body = request.JsonBody?.GetRawText()
            },
            response = new
            {
                status = response.StatusCode,
                contentType = response.ContentType,
                setCookieCount = response.SetCookies.Count,
                body = response.Text
            },
            note = "Credential and cookie headers are not recorded. Redact userInfo before committing."
        };
        await _writer.WriteLineAsync(JsonSerializer.Serialize(record)).ConfigureAwait(false);
        return response;
    }
}
