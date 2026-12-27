using FourD.Core;

var profile = new FourDProfileBuilder()
    .ServerUri(new Uri("https://localhost:8443/rest/"))
    .Authentication(FourDAuthentication.Directory())
    .AllowInsecureHttp(true) // Development only.
    .Build() with { Name = "development" };

await using var client = new FourDClient(profile);
var login = await client.SignInAsync(FourDCredentials.FromDirectory("demo",
    Environment.GetEnvironmentVariable("FOURD_PASSWORD") ?? ""));
if (login.State != FourDAuthenticationState.Authenticated)
    Console.Error.WriteLine($"Login needs attention: {login.StatusText}");
else
    Console.WriteLine($"Connecting to {profile.ServerUri} as {login.UserIdentity}.");

var page = await client.DataClass("Customer").Query().Top(5).ExecuteAsync();
foreach (var entity in page.Items) Console.WriteLine(entity.GetRawText());
