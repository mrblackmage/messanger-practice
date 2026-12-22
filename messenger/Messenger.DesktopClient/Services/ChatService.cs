using Microsoft.AspNetCore.SignalR.Client;
using Messenger.DesktopClient.Models;
using Messenger.DesktopClient.Models.Dto;

namespace Messenger.DesktopClient.Services;

public class ChatService : IDisposable
{
    private HubConnection? _connection;

    public event Action<MessageDto>? MessageReceived;
    public event Action<string>? StatusChanged;
    public event Action<UserDto>? UserConnected;
    public event Action<string>? UserDisconnected;

    //public async Task ConnectAsync(string token)
    //{
    //    //Console.WriteLine($"[ChatService] Starting connection to http://localhost:5021/chatHub");
    //    Console.WriteLine($"[ChatService] Starting connection to {hubUrl}");
    //    Console.WriteLine($"[ChatService] Token: {token?.Substring(0, 20)}...");

    //    _connection = new HubConnectionBuilder()
    //        .WithUrl("https://78fxtfhk-7046.jpe1.devtunnels.ms", options =>
    //        {
    //            options.AccessTokenProvider = () => Task.FromResult<string?>(token);
    //            options.Headers.Add("X-Tunnel-Skip-AntiPhishing-Page", "true");
    //        })
    //        .WithAutomaticReconnect()
    //        .Build();

    public async Task ConnectAsync(string token)
    {
        var hubUrl = $"{ApiService.BaseUrl.TrimEnd('/')}/chatHub";
        System.Diagnostics.Debug.WriteLine(
            $"[ChatService DEBUG] Starting connection to {hubUrl}");

        //Console.WriteLine($"[ChatService] Token: {token?.Substring(0, 20)}...");

        _connection = new HubConnectionBuilder()
            .WithUrl(hubUrl, options =>
            {
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
                options.Headers.Add("X-Tunnel-Skip-AntiPhishing-Page", "true");
            })
            .WithAutomaticReconnect()
            .Build();

        _connection.On<MessageDto>("ReceiveMessage", message =>
        {
            Console.WriteLine($"[ChatService] Message received: {message.Content}");
            MessageReceived?.Invoke(message);
        });

        _connection.On<dynamic>("UserConnected", user =>
        {
            Console.WriteLine($"[ChatService] User connected: {user.userName}");
            UserConnected?.Invoke(new UserDto
            {
                Id = (string)user.userId,
                Name = (string)user.userName,
                Email = ""
            });
        });

        _connection.On<string>("UserDisconnected", userId =>
        {
            Console.WriteLine($"[ChatService] User disconnected: {userId}");
            UserDisconnected?.Invoke(userId);
        });

        _connection.Reconnecting += error =>
        {
            Console.WriteLine($"[ChatService] Reconnecting... Error: {error?.Message}");
            StatusChanged?.Invoke("Reconnecting...");
            return Task.CompletedTask;
        };

        _connection.Reconnected += connectionId =>
        {
            Console.WriteLine($"[ChatService] Reconnected. ConnectionId: {connectionId}");
            StatusChanged?.Invoke("Connected");
            return Task.CompletedTask;
        };

        try
        {
            await _connection.StartAsync();
            System.Diagnostics.Debug.WriteLine(
                $"[ChatService DEBUG] Connection successful! ConnectionId: {_connection.ConnectionId}");
            StatusChanged?.Invoke("Connected to chat");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"[ChatService DEBUG] Connection error: {ex}");

            StatusChanged?.Invoke($"Error: {ex.Message}");
            throw;
        }
    }

    public async Task SendMessageAsync(string receiverId, string content)
    {
        if (_connection == null || _connection.State != HubConnectionState.Connected)
            throw new InvalidOperationException("SignalR not connected");

        await _connection.InvokeAsync("SendMessage", receiverId, content);
    }

    public async Task DisconnectAsync()
    {
        if (_connection != null)
        {
            await _connection.StopAsync();
            await _connection.DisposeAsync();
        }
    }

    public void Dispose() => _connection?.DisposeAsync().AsTask().Wait();
}