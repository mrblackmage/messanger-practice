using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using Messenger.DesktopClient.Services;
using Messenger.DesktopClient.ViewModels;

namespace Messenger.DesktopClient.Views;

public partial class LoginWindow : Window
{
    public LoginWindow()
    {
        InitializeComponent();
        DataContext = new LoginViewModel(App.Services.GetRequiredService<ApiService>());
    }

    private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is LoginViewModel vm)
        {
            vm.Password = ((PasswordBox)sender).Password;
            System.Diagnostics.Debug.WriteLine($"[DEBUG] Пароль изменён: {vm.Password.Length} символов");
        }
    }
}