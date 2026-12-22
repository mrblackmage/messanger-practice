using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Messenger.DesktopClient.Services;
using Messenger.DesktopClient.ViewModels;

namespace Messenger.DesktopClient.Views;

public partial class ChatWindow : Window
{
    private readonly ChatViewModel _viewModel;
    private readonly ChatService _chatService;

    public ChatWindow(ApiService apiService)
    {
        InitializeComponent();

        // ✅ Создаём НОВЫЙ ChatService для каждого окна
        _chatService = App.Services.GetRequiredService<ChatService>();
        _viewModel = new ChatViewModel(apiService, _chatService);
        DataContext = _viewModel;

        Loaded += async (s, e) => await _viewModel.InitializeAsync();
        Closing += async (s, e) => await _chatService.DisconnectAsync();
    }
}