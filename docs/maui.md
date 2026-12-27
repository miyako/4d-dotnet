# MAUI integration

`FourD.Maui` is split behind platform seams so the library compiles without the MAUI workload.

## DI

```csharp
builder.Services.AddSingleton<IFourDPlatformSecureStorage, MauiPlatformSecureStorage>();
builder.Services.AddFourD(options =>
{
    options.DefaultProfile = "development";
    options.AddProfile("development", p => p
        .ServerUri(new Uri("https://localhost:8443/rest/"))
        .Authentication(FourDAuthentication.Directory())
        .AllowInsecureHttp(true));
});
var client = builder.Services.BuildServiceProvider()
    .GetRequiredService<IFourDClientFactory>().GetClient();
```

Partitioned clients are available through the factory for scenarios that need more than one
profile/session in the same process.

## Provided adapters

- `FourDMauiClientFactory`: resolves a configured profile and wraps its client.
- `IFourDPlatformSecureStorage` / `FourDMauiSecureStore`: session persistence seam.
- `IFourDInstallationIdProvider`: stable installation ID used in offline partitions.
- Connectivity and lifecycle observers trigger sync callbacks; they do not run sync themselves.
- `FourDMediaLoader`: authenticated same-origin media download for Image sources.
- Shell route to `FourDNavigationContext` conversion.
- `FourDWebViewBridge`: origin allowlist and message redaction for embedded web content.

## Controls package

`FourD.Maui.Controls` provides platform-neutral view models (implementing
`INotifyPropertyChanged`) for login/verification, server-function forms and sync/outbox status.
They do not contain business rules and do not call undocumented endpoints. A XAML page binds to
these view models; no generated code is required.

## Not validated

No MAUI workload or device was available in this repository. The pages and platform wiring of
the template have not been run on a device. The SDK-view-model and seam contracts are covered
by build/tests, but do not treat them as device-verified.
