using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Messenger.DesktopClient.Models;
using Messenger.DesktopClient.Models.Dto;

namespace Messenger.DesktopClient.Services;

public class ApiService
{
    private readonly HttpClient _httpClient;
    private TokenDto? _currentToken;

    // ВАЖНО: порт должен совпадать с тем, на котором запущен API
    private const string ApiUrl = "http://localhost:5021";

    public ApiService(HttpClient httpClient)
    {
        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri(ApiUrl);
    }

    public TokenDto? CurrentToken => _currentToken;

    public async Task<TokenDto?> LoginAsync(string email, string password)
    {
        var response = await _httpClient.PostAsJsonAsync("/api/auth/login", new LoginDto
        {
            Email = email,
            Password = password
        });

        if (!response.IsSuccessStatusCode) return null;
        _currentToken = await response.Content.ReadFromJsonAsync<TokenDto>();
        return _currentToken;
    }

    public async Task<TokenDto?> RegisterAsync(string name, string email, string password)
    {
        var response = await _httpClient.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Name = name,
            Email = email,
            Password = password
        });

        if (!response.IsSuccessStatusCode) return null;
        _currentToken = await response.Content.ReadFromJsonAsync<TokenDto>();
        return _currentToken;
    }

    public async Task<List<UserDto>> GetUsersAsync()
    {
        if (_currentToken == null) return new List<UserDto>();

        _httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _currentToken.Token);

        try
        {
            var response = await _httpClient.GetAsync("/api/users");
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadFromJsonAsync<List<UserDto>>() ?? new();
        }
        catch
        {
            // Игнорируем ошибки сети для демо
        }

        return new List<UserDto>();
    }
}