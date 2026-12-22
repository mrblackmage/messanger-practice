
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

        services.AddSingleton<HttpClient>(_ => new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30)
        });

        services.AddSingleton<ApiService>();
        services.AddTransient<ChatService>();

        Services = services.BuildServiceProvider();

        var loginWindow = new LoginWindow();
        MainWindow = loginWindow;
        loginWindow.Show();
    }
}
