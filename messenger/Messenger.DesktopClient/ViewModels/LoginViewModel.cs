using System.Net.Http;
using System.Net.Mail;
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
    [ObservableProperty] private bool _isBusy;

    public LoginViewModel(ApiService apiService)
    {
        _apiService = apiService;
    }

    [RelayCommand]
    private async Task SubmitAsync()
    {
        System.Diagnostics.Debug.WriteLine(
            $"[REGISTER DEBUG] SubmitCommand вызван. Режим регистрации: {IsRegisterMode}");

        if (IsBusy)
            return;

        ErrorMessage = "";

        // Проверка обязательных полей
        if (string.IsNullOrWhiteSpace(Email))
        {
            ErrorMessage = "Введите email";
            return;
        }

        if (string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Введите пароль";
            return;
        }

        if (!IsValidEmail(Email))
        {
            ErrorMessage = "Введите корректный email";
            return;
        }

        if (IsRegisterMode)
        {
            if (string.IsNullOrWhiteSpace(Name))
            {
                ErrorMessage = "Введите имя";
                return;
            }

            if (Password.Length < 8 || !Password.Any(char.IsDigit))
            {
                ErrorMessage = "Пароль должен содержать минимум 8 символов и хотя бы одну цифру";
                return;
            }
        }

        try
        {
            IsBusy = true;

            TokenDto? token;

            if (IsRegisterMode)
            {
                token = await _apiService.RegisterAsync(
                    Name.Trim(),
                    Email.Trim(),
                    Password);
            }
            else
            {
                token = await _apiService.LoginAsync(
                    Email.Trim(),
                    Password);
            }

            if (token == null || string.IsNullOrWhiteSpace(token.Token))
            {
                ErrorMessage = "Сервер не вернул токен авторизации";
                return;
            }

            var chatWindow = new Views.ChatWindow(_apiService);
            Application.Current.MainWindow = chatWindow;
            chatWindow.Show();

            // Закрываем окно авторизации после успешного входа
            foreach (Window window in Application.Current.Windows)
            {
                if (window != chatWindow &&
                    window is Views.LoginWindow)
                {
                    window.Close();
                    break;
                }
            }
        }
        catch (HttpRequestException ex)
        {
            ErrorMessage = $"Ошибка соединения с сервером: {ex.Message}";
        }
        catch (TaskCanceledException)
        {
            ErrorMessage = "Сервер не ответил вовремя. Проверьте подключение к туннелю.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Ошибка: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ToggleMode()
    {
        IsRegisterMode = !IsRegisterMode;
        ErrorMessage = "";
    }

    private static bool IsValidEmail(string email)
    {
        try
        {
            var address = new MailAddress(email);
            return address.Address == email.Trim();
        }
        catch
        {
            return false;
        }
    }
}
