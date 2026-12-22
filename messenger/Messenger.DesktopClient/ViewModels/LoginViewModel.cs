using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Messenger.DesktopClient.Models.Dto;
using Messenger.DesktopClient.Services;

namespace Messenger.DesktopClient.ViewModels;

public partial class LoginViewModel : ObservableObject
{
    private readonly ApiService _apiService;

    [ObservableProperty] private string _email = "";
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private bool _isRegisterMode;
    [ObservableProperty] private string _errorMessage = "";

    public LoginViewModel(ApiService apiService)
    {
        _apiService = apiService;
    }

    [RelayCommand]
    private async Task SubmitAsync()
    {
        ErrorMessage = "";

        Console.WriteLine($"[Login] Mode: {(IsRegisterMode ? "Register" : "Login")}");
        Console.WriteLine($"[Login] Email: {Email}, Name: {Name}");

        try
        {
            TokenDto? token;

            if (IsRegisterMode)
            {
                if (string.IsNullOrWhiteSpace(Name))
                {
                    ErrorMessage = "Введите имя";
                    Console.WriteLine("[Login] ERROR: имя пустое");
                    return;
                }
                Console.WriteLine("[Login] Calling RegisterAsync...");
                token = await _apiService.RegisterAsync(Name, Email, Password);
            }
            else
            {
                Console.WriteLine("[Login] Calling LoginAsync...");
                token = await _apiService.LoginAsync(Email, Password);
            }

            Console.WriteLine($"[Login] Token received: {token != null}");
            Console.WriteLine($"[Login] Token.UserName: {token?.UserName}");

            if (token == null)
            {
                ErrorMessage = "Неверные данные или ошибка сервера";
                Console.WriteLine("[Login] ERROR: Token is null");
                return;
            }

            Console.WriteLine("[Login] Opening ChatWindow...");
            var chatWindow = new Views.ChatWindow(_apiService);
            chatWindow.Show();

            Application.Current.MainWindow?.Close();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Ошибка: {ex.Message}";
            Console.WriteLine($"[Login] EXCEPTION: {ex}");
        }
    }

    [RelayCommand]
    private void ToggleMode() => IsRegisterMode = !IsRegisterMode;
}