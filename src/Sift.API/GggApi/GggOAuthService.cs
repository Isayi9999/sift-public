using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.API.GggApi;

public class GggOAuthService : IOAuthService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOAuthTokenStorage _tokenStorage;

    private const string ClientId = "sift";
    private const string AuthorizeUrl = "https://www.pathofexile.com/oauth/authorize";
    private const string TokenUrl = "https://www.pathofexile.com/oauth/token";
    private const string RedirectUri = "http://localhost:8655/oauth/callback";
    private const string Scopes = "account:stashes account:profile account:characters";
    private static readonly TimeSpan CallbackTimeout = TimeSpan.FromMinutes(2);

    public GggOAuthService(IHttpClientFactory httpClientFactory, IOAuthTokenStorage tokenStorage)
    {
        _httpClientFactory = httpClientFactory;
        _tokenStorage = tokenStorage;
    }

    public bool IsAuthorizedForStash
    {
        get
        {
            var tokens = _tokenStorage.GetTokens();
            return tokens is not null
                   && tokens.ExpiresAt > DateTimeOffset.UtcNow
                   && tokens.Scopes.Contains("account:stashes");
        }
    }

    public bool IsAuthorizedForCharacters
    {
        get
        {
            var tokens = _tokenStorage.GetTokens();
            return tokens is not null
                   && tokens.ExpiresAt > DateTimeOffset.UtcNow
                   && tokens.Scopes.Contains("account:characters");
        }
    }

    public async Task<bool> StartAuthorizationAsync(CancellationToken cancellationToken = default)
    {
        var state = GenerateRandomString(32);
        var codeVerifier = GenerateCodeVerifier();
        var codeChallenge = ComputeCodeChallenge(codeVerifier);

        var authUrl = $"{AuthorizeUrl}" +
                      $"?client_id={Uri.EscapeDataString(ClientId)}" +
                      $"&response_type=code" +
                      $"&scope={Uri.EscapeDataString(Scopes)}" +
                      $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}" +
                      $"&state={Uri.EscapeDataString(state)}" +
                      $"&code_challenge={Uri.EscapeDataString(codeChallenge)}" +
                      $"&code_challenge_method=S256";

        using var listener = new HttpListener();
        listener.Prefixes.Add("http://localhost:8655/oauth/callback/");
        listener.Start();

        try
        {
            Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });

            var listenerTask = listener.GetContextAsync();
            var timeoutTask = Task.Delay(CallbackTimeout, cancellationToken);
            var completedTask = await Task.WhenAny(listenerTask, timeoutTask);

            if (completedTask == timeoutTask)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return false;
            }

            var context = await listenerTask;
            var query = context.Request.QueryString;
            var callbackState = query["state"];
            var code = query["code"];
            var error = query["error"];

            if (!string.IsNullOrEmpty(error))
            {
                await SendCallbackResponse(context, $"Authorization failed: {error}");
                return false;
            }

            if (callbackState != state)
            {
                await SendCallbackResponse(context, "Authorization failed: state mismatch.");
                return false;
            }

            if (string.IsNullOrEmpty(code))
            {
                await SendCallbackResponse(context, "Authorization failed: no code received.");
                return false;
            }

            var tokens = await ExchangeCodeForTokensAsync(code, codeVerifier, cancellationToken);
            if (tokens is null)
            {
                await SendCallbackResponse(context, "Authorization failed: token exchange error.");
                return false;
            }

            _tokenStorage.SaveTokens(tokens);
            await SendCallbackResponse(context, "Authorization successful! You can close this tab.");
            return true;
        }
        finally
        {
            listener.Stop();
        }
    }

    public async Task<bool> RefreshTokenAsync(CancellationToken cancellationToken = default)
    {
        var currentTokens = _tokenStorage.GetTokens();
        if (currentTokens?.RefreshToken is null)
            return false;

        var client = _httpClientFactory.CreateClient("GggApi");
        var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = ClientId,
            ["refresh_token"] = currentTokens.RefreshToken
        });

        try
        {
            var response = await client.PostAsync(TokenUrl, content, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return false;

            var tokenResponse = await response.Content.ReadFromJsonAsync<OAuthTokenResponse>(cancellationToken);
            if (tokenResponse is null)
                return false;

            var tokens = new OAuthTokens
            {
                AccessToken = tokenResponse.AccessToken,
                RefreshToken = tokenResponse.RefreshToken ?? currentTokens.RefreshToken,
                ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(tokenResponse.ExpiresIn),
                Scopes = tokenResponse.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            };

            _tokenStorage.SaveTokens(tokens);
            return true;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    private async Task<OAuthTokens?> ExchangeCodeForTokensAsync(
        string code, string codeVerifier, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient("GggApi");
        var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["client_id"] = ClientId,
            ["redirect_uri"] = RedirectUri,
            ["code_verifier"] = codeVerifier
        });

        try
        {
            var response = await client.PostAsync(TokenUrl, content, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            var tokenResponse = await response.Content.ReadFromJsonAsync<OAuthTokenResponse>(cancellationToken);
            if (tokenResponse is null)
                return null;

            return new OAuthTokens
            {
                AccessToken = tokenResponse.AccessToken,
                RefreshToken = tokenResponse.RefreshToken,
                ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(tokenResponse.ExpiresIn),
                Scopes = tokenResponse.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            };
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    private static async Task SendCallbackResponse(HttpListenerContext context, string message)
    {
        var html = $"""
            <html><body style="background:#18181b;color:#f4f4f5;font-family:system-ui;display:flex;justify-content:center;align-items:center;height:100vh;margin:0">
            <h2>{message}</h2></body></html>
            """;
        var buffer = Encoding.UTF8.GetBytes(html);
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.ContentLength64 = buffer.Length;
        await context.Response.OutputStream.WriteAsync(buffer);
        context.Response.Close();
    }

    internal static string GenerateRandomString(int byteLength)
    {
        var bytes = RandomNumberGenerator.GetBytes(byteLength);
        return Convert.ToBase64String(bytes)
            .Replace("+", "-")
            .Replace("/", "_")
            .TrimEnd('=');
    }

    internal static string GenerateCodeVerifier()
    {
        return GenerateRandomString(64);
    }

    internal static string ComputeCodeChallenge(string codeVerifier)
    {
        var bytes = SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier));
        return Convert.ToBase64String(bytes)
            .Replace("+", "-")
            .Replace("/", "_")
            .TrimEnd('=');
    }

    internal record OAuthTokenResponse
    {
        [JsonPropertyName("access_token")]
        public required string AccessToken { get; init; }

        [JsonPropertyName("refresh_token")]
        public string? RefreshToken { get; init; }

        [JsonPropertyName("expires_in")]
        public required int ExpiresIn { get; init; }

        [JsonPropertyName("scope")]
        public required string Scope { get; init; }

        [JsonPropertyName("token_type")]
        public string TokenType { get; init; } = "bearer";
    }
}
