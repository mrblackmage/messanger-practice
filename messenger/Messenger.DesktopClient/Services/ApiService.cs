//using System.Net.Http;
//using System.Net.Http.Headers;
//using System.Net.Http.Json;
//using Messenger.DesktopClient.Models;
//using Messenger.DesktopClient.Models.Dto;

//namespace Messenger.DesktopClient.Services;

//public class ApiService
//{
//    private readonly HttpClient _httpClient;
//    private TokenDto? _currentToken;

//    // ВАЖНО: порт должен совпадать с тем, на котором запущен API
//    private const string ApiUrl = "https://78fxtfhk-7046.jpe1.devtunnels.ms/";

//    public ApiService(HttpClient httpClient)
//    {
//        _httpClient = httpClient;
//        _httpClient.BaseAddress = new Uri(ApiUrl);
//    }

//    public TokenDto? CurrentToken => _currentToken;

//    public async Task<TokenDto?> LoginAsync(string email, string password)
//    {
//        var response = await _httpClient.PostAsJsonAsync("/api/auth/login", new LoginDto
//        {
//            Email = email,
//            Password = password
//        });

//        if (!response.IsSuccessStatusCode) return null;
//        _currentToken = await response.Content.ReadFromJsonAsync<TokenDto>();
//        return _currentToken;
//    }

//    public async Task<TokenDto?> RegisterAsync(string name, string email, string password)
//    {
//        var response = await _httpClient.PostAsJsonAsync("/api/auth/register", new RegisterDto
//        {
//            Name = name,
//            Email = email,
//            Password = password
//        });

//        if (!response.IsSuccessStatusCode) return null;
//        _currentToken = await response.Content.ReadFromJsonAsync<TokenDto>();
//        return _currentToken;
//    }

//    public async Task<List<UserDto>> GetUsersAsync()
//    {
//        if (_currentToken == null) return new List<UserDto>();

//        _httpClient.DefaultRequestHeaders.Authorization =
//            new AuthenticationHeaderValue("Bearer", _currentToken.Token);

//        try
//        {
//            var response = await _httpClient.GetAsync("/api/users");
//            if (response.IsSuccessStatusCode)
//                return await response.Content.ReadFromJsonAsync<List<UserDto>>() ?? new();
//        }
//        catch
//        {
//            // Игнорируем ошибки сети для демо
//        }

//        return new List<UserDto>();
//    }
//}
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Messenger.DesktopClient.Models.Dto;

namespace Messenger.DesktopClient.Services;

public class ApiService
{
    private readonly HttpClient _httpClient;
    private TokenDto? _currentToken;

    // Впишите ваш поддомен туннеля (например: "78fxtfhk-7046.jpe1")
    private const string TunnelSubdomain = "78fxtfhk-7046.jpe1";
    public static string BaseUrl => $"https://{TunnelSubdomain}.devtunnels.ms";

    public ApiService(HttpClient httpClient)
    {
        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri(BaseUrl);
        if (!_httpClient.DefaultRequestHeaders.Contains("X-Tunnel-Skip-AntiPhishing-Page"))
        {
            _httpClient.DefaultRequestHeaders.Add("X-Tunnel-Skip-AntiPhishing-Page", "true");
        }
    }

    public TokenDto? CurrentToken => _currentToken;

    public async Task<TokenDto?> LoginAsync(string email, string password)
    {
        var response = await _httpClient.PostAsJsonAsync("/api/auth/login", new LoginDto
        {
            Email = email,
            Password = password
        });

        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new Exception($"Ошибка входа ({(int)response.StatusCode}): {body}");

        _currentToken = System.Text.Json.JsonSerializer.Deserialize<TokenDto>(body,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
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

        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new Exception($"Ошибка регистрации ({(int)response.StatusCode}): {body}");

        _currentToken = System.Text.Json.JsonSerializer.Deserialize<TokenDto>(body,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        return _currentToken;
    }

    public async Task<List<UserDto>> GetUsersAsync()
    {
        if (_currentToken == null) return new List<UserDto>();

        _httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _currentToken.Token);

        var response = await _httpClient.GetAsync("/api/users");
        if (response.IsSuccessStatusCode)
            return await response.Content.ReadFromJsonAsync<List<UserDto>>() ?? new();

        return new List<UserDto>();
    }

    public async Task<List<MessageDto>> GetMessagesAsync(string userId)
    {
        if (_currentToken == null)
            return new List<MessageDto>();

        _httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _currentToken.Token);

        var response = await _httpClient.GetAsync(
            $"/api/messages/{Uri.EscapeDataString(userId)}");

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            throw new Exception(
                $"Ошибка загрузки сообщений ({(int)response.StatusCode}): {body}");
        }

        return await response.Content.ReadFromJsonAsync<List<MessageDto>>()
               ?? new List<MessageDto>();
    }
}