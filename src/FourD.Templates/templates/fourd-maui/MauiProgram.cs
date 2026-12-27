using FourD.Core;
using FourD.Maui;
using FourDApp.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Hosting;

namespace FourDApp;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts => { });

        // Secrets stay in the platform SecureStorage; never put passwords in source control.
        builder.Services.AddSingleton<IFourDPlatformSecureStorage, MauiPlatformSecureStorage>();
        builder.Services.AddSingleton<IFourDSecureStore, PlatformFourDSecureStore>();
        builder.Services.AddFourD(options =>
        {
            options.DefaultProfile = "development";
            options.AddProfile("development", profile => profile
                .ServerUri(new Uri("https://localhost:8443/rest/"))
                .Authentication(FourDAuthentication.Directory())
                .AllowInsecureHttp(true)); // Development only. Remove for production.
        });
        builder.Services.AddSingleton<CustomerService>();

#if DEBUG
        builder.Logging.AddDebug();
#endif
        return builder.Build();
    }
}
