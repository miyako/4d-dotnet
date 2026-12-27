using ConsoleSample;
using FourD.Core;

// The catalog is compiled into typed models and AppDataStore by the FourD source generator.
var profile = new FourDProfileBuilder()
    .ServerUri(new Uri("https://localhost:8443/rest/"))
    .Authentication(FourDAuthentication.Directory())
    .AllowInsecureHttp(true) // Development only.
    .Build() with { Name = "development" };

await using var client = new FourDClient(profile);
var login = await client.SignInAsync(FourDCredentials.FromDirectory("demo",
    Environment.GetEnvironmentVariable("FOURD_PASSWORD") ?? ""));
if (login.State != FourDAuthenticationState.Authenticated)
{
    Console.Error.WriteLine("Sign-in did not complete: " + login.StatusText);
    return;
}

var store = new AppDataStore(client);
var page = await store.Customer.Query().OrderBy("name").Top(5).ExecuteAsync();
foreach (var customer in page.Items)
    Console.WriteLine($"{customer.Key}: {customer.Name} (revenue {customer.AnnualRevenue})");

// Catalog functions are exposed as dynamic JSON unless an explicit action manifest was generated.
var result = await store.Customer.InvokeRecalculateScoreAsync(new object?[] { page.Items.FirstOrDefault()?.Key });
Console.WriteLine(result.GetRawText());
