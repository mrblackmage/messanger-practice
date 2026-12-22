using System.ComponentModel;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Messenger.DesktopClient.Services;
using Messenger.DesktopClient.ViewModels;

namespace Messenger.DesktopClient.Views;

public partial class ChatWindow : Window
{
    private readonly ChatViewModel _viewModel;
    private readonly ChatService _chatService;
    private bool _isClosing;

    public ChatWindow(ApiService apiService)
    {
        InitializeComponent();

        _chatService = App.Services.GetRequiredService<ChatService>();

        _viewModel = new ChatViewModel(apiService, _chatService);
        DataContext = _viewModel;

        Loaded += async (_, _) =>
        {
            await _viewModel.InitializeAsync();
        };

        Closing += OnClosing;
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_isClosing)
            return;

        e.Cancel = true;
        _isClosing = true;

        try
        {
            await _chatService.DisconnectAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Ошибка отключения: {ex.Message}",
                "Messenger",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            Closing -= OnClosing;
            Close();
        }
    }
}
