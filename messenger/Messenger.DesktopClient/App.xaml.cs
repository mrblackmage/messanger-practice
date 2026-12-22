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

        services.AddSingleton(new HttpClient
        {
            BaseAddress = new Uri("http://localhost:5021")
        });

        services.AddSingleton<ApiService>();
        services.AddTransient<ChatService>();   // ✅ БЫЛО AddSingleton, СТАЛО AddTransient

        Services = services.BuildServiceProvider();

        var loginWindow = new LoginWindow();
        loginWindow.Show();
    }
}