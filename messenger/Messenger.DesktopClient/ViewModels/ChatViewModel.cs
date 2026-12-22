using System.Collections.ObjectModel;
using System.Timers;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Messenger.DesktopClient.Models.Dto;
using Messenger.DesktopClient.Services;

namespace Messenger.DesktopClient.ViewModels;

public partial class ChatViewModel : ObservableObject
{
    private readonly ApiService _apiService;
    private readonly ChatService _chatService;
    private readonly System.Timers.Timer _refreshTimer;

    [ObservableProperty] private string _userName = "";
    [ObservableProperty] private string _connectionStatus = "";
    [ObservableProperty] private ObservableCollection<UserDto> _users = new();
    [ObservableProperty] private UserDto? _selectedUser;
    [ObservableProperty] private ObservableCollection<MessageDto> _messages = new();
    [ObservableProperty] private string _newMessage = "";

    public ChatViewModel(ApiService apiService, ChatService chatService)
    {
        _apiService = apiService;
        _chatService = chatService;

        _refreshTimer = new System.Timers.Timer(5000);
        _refreshTimer.Elapsed += async (_, _) => await RefreshUsersAsync();
        _refreshTimer.AutoReset = true;
    }

    public async Task InitializeAsync()
    {
        Console.WriteLine($"[ChatVM] InitializeAsync called, token null? {_apiService.CurrentToken == null}");

        if (_apiService.CurrentToken == null)
        {
            ConnectionStatus = "Error: no token";
            return;
        }

        UserName = _apiService.CurrentToken.UserName;

        _chatService.MessageReceived += OnMessageReceived;

        _chatService.StatusChanged += status =>
        {
            Console.WriteLine($"[ChatVM] StatusChanged: {status}");
            ConnectionStatus = status;
            if (status.Contains("Connected") || status.Contains("✅"))
            {
                _ = RefreshUsersAsync();
                _refreshTimer.Start();
            }
        };

        _chatService.UserConnected += user =>
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                if (!Users.Any(u => u.Id == user.Id))
                    Users.Add(user);
            });
        };

        _chatService.UserDisconnected += userId =>
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                var userToRemove = Users.FirstOrDefault(u => u.Id == userId);
                if (userToRemove != null)
                    Users.Remove(userToRemove);
            });
        };

        try
        {
            await _chatService.ConnectAsync(_apiService.CurrentToken.Token);
            Console.WriteLine("[ChatVM] ConnectAsync completed");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ChatVM] ConnectAsync FAILED: {ex.Message}");
            ConnectionStatus = $"Error: {ex.Message}";
        }
    }

    private async Task RefreshUsersAsync()
    {
        try
        {
            var users = await _apiService.GetUsersAsync();
            Application.Current.Dispatcher.Invoke(() =>
            {
                var currentSelectedId = SelectedUser?.Id;
                Users.Clear();
                foreach (var u in users)
                    Users.Add(u);

                if (currentSelectedId != null)
                    SelectedUser = Users.FirstOrDefault(u => u.Id == currentSelectedId);
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ChatVM] RefreshUsers error: {ex.Message}");
        }
    }

    private void OnMessageReceived(MessageDto message)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            Console.WriteLine($"[ChatVM] OnMessageReceived: {message.Content}");
            Messages.Add(message);
        });
    }

    [RelayCommand]
    private async Task SendMessageAsync()
    {
        Console.WriteLine($"[ChatVM] SendMessage: SelectedUser={SelectedUser?.Name}, text='{NewMessage}'");

        if (SelectedUser == null || string.IsNullOrWhiteSpace(NewMessage))
        {
            Console.WriteLine("[ChatVM] ABORT: no user or empty text");
            return;
        }

        try
        {
            await _chatService.SendMessageAsync(SelectedUser.Id, NewMessage);

            Messages.Add(new MessageDto
            {
                Id = Guid.NewGuid().ToString(),
                SenderId = _apiService.CurrentToken?.UserId ?? "",
                SenderName = UserName,
                Content = NewMessage,
                Timestamp = DateTime.UtcNow
            });

            NewMessage = "";
            Console.WriteLine("[ChatVM] Message sent OK");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ChatVM] SendMessage FAILED: {ex.Message}");
            ConnectionStatus = $"Send error: {ex.Message}";
        }
    }

    public void Dispose()
    {
        _refreshTimer?.Stop();
        _refreshTimer?.Dispose();
        _chatService.Dispose();
    }
}