using System.Net.Http;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Messenger.DesktopClient.Services;
using Messenger.DesktopClient.Views;

namespace Messenger.DesktopClient;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var services = new ServiceCollection();

        var httpClient = new HttpClient
        {
            BaseAddress = new Uri("https://78fxtfhk-7046.jpe1.devtunnels.ms")
        };

        httpClient.DefaultRequestHeaders.Add("X-Tunnel-Skip-AntiPhishing-Page", "true");
        services.AddSingleton(httpClient);

        services.AddSingleton<ApiService>();
        services.AddTransient<ChatService>(); 

        Services = services.BuildServiceProvider();

        var loginWindow = new LoginWindow();
        loginWindow.Show();
    }
}