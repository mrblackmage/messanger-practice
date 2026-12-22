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
    partial void OnSelectedUserChanged(UserDto? value)
    {
        _ = LoadMessagesAsync(value);
    }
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
    private async Task LoadMessagesAsync(UserDto? user)
    {
        if (user == null)
        {
            Messages.Clear();
            return;
        }

        try
        {
            var messages = await _apiService.GetMessagesAsync(user.Id);

            Application.Current.Dispatcher.Invoke(() =>
            {
                // Не показываем историю, если за время запроса
                // пользователь уже переключился на другой чат.
                if (SelectedUser?.Id != user.Id)
                    return;

                Messages.Clear();

                foreach (var message in messages)
                    Messages.Add(message);
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ChatVM] LoadMessages error: {ex.Message}");
            ConnectionStatus = $"Ошибка загрузки сообщений: {ex.Message}";
        }
    }

    private void OnMessageReceived(MessageDto message)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            Console.WriteLine(
                $"[ChatVM] OnMessageReceived: {message.Content}, " +
                $"From={message.SenderId}, To={message.ReceiverId}");

            var currentUserId = _apiService.CurrentToken?.UserId;

            if (SelectedUser == null || currentUserId == null)
                return;

            // Проверяем, относится ли сообщение к открытому чату.
            var isCurrentChat =
                (message.SenderId == SelectedUser.Id &&
                 message.ReceiverId == currentUserId) ||
                (message.SenderId == currentUserId &&
                 message.ReceiverId == SelectedUser.Id);

            if (!isCurrentChat)
                return;

            // Защита от повторного добавления.
            if (Messages.Any(m => m.Id == message.Id))
                return;

            Messages.Add(message);
        });
    }

    [RelayCommand]
    private async Task SendMessageAsync()
    {
        if (SelectedUser == null || string.IsNullOrWhiteSpace(NewMessage))
            return;

        var receiverId = SelectedUser.Id;
        var content = NewMessage.Trim();

        try
        {
            await _chatService.SendMessageAsync(receiverId, content);

            // Если пользователь переключился во время отправки,
            // не добавляем сообщение в другой чат.
            if (SelectedUser?.Id != receiverId)
                return;

            Messages.Add(new MessageDto
            {
                Id = Guid.NewGuid().ToString(),
                SenderId = _apiService.CurrentToken?.UserId ?? "",
                ReceiverId = receiverId,
                SenderName = UserName,
                Content = content,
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