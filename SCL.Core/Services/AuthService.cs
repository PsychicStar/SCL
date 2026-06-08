using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SCL.Core.Models;

namespace SCL.Core.Services;

public class AuthService
{
    private const string ClientId = "00000000402b5328";
    private const string RedirectUri = "http://localhost:28915/";
    private const string OAuthScope = "XboxLive.signin offline_access";

    private readonly HttpClient _http;
    private readonly ConfigService _config;
    private readonly LogService _log;
    private PlayerAccount? _currentAccount;

    public PlayerAccount? CurrentAccount => _currentAccount;

    public AuthService(HttpClient http, ConfigService config, LogService log)
    {
        _http = http;
        _config = config;
        _log = log;

        _currentAccount = config.Config.LastAccount;
    }

    public IReadOnlyList<PlayerAccount> GetAccounts() => _config.Config.Accounts;

    public void SwitchAccount(PlayerAccount account)
    {
        _currentAccount = account;
        _config.Config.LastAccount = account;
        _config.Save();
    }

    public void RemoveAccount(PlayerAccount account)
    {
        _config.Config.Accounts.RemoveAll(a => a.Uuid == account.Uuid);
        if (_currentAccount?.Uuid == account.Uuid)
        {
            _currentAccount = _config.Config.Accounts.FirstOrDefault();
            _config.Config.LastAccount = _currentAccount;
        }
        _config.Save();
    }

    public async Task<PlayerAccount?> LoginAsync()
    {
        try
        {
            _log.Info("正在启动微软登录...");

            var (codeVerifier, codeChallenge) = GeneratePkce();

            var authUrl = "https://login.microsoftonline.com/consumers/oauth2/v2.0/authorize" +
                          $"?client_id={ClientId}" +
                          "&response_type=code" +
                          $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}" +
                          $"&scope={Uri.EscapeDataString(OAuthScope)}" +
                          $"&code_challenge={codeChallenge}" +
                          "&code_challenge_method=S256";

            var authCode = await ListenForCodeAsync(authUrl);
            if (string.IsNullOrEmpty(authCode))
            {
                _log.Error("登录已取消或超时");
                return null;
            }

            _log.Info("正在验证微软账户...");
            var msTokens = await ExchangeCodeForTokenAsync(authCode, codeVerifier);
            if (msTokens == null)
            {
                _log.Error("微软令牌交换失败");
                return null;
            }

            _log.Info("正在验证 Xbox Live...");
            var xblToken = await AuthenticateXboxLiveAsync(msTokens.AccessToken);
            if (xblToken == null)
            {
                _log.Error("Xbox Live 验证失败");
                return null;
            }

            _log.Info("正在验证 XSTS...");
            var (xstsToken, uhs) = await AuthenticateXstsAsync(xblToken);
            if (string.IsNullOrEmpty(xstsToken))
            {
                _log.Error("XSTS 验证失败（可能需要成年账户或有 Xbox Game Pass）");
                return null;
            }

            _log.Info("正在获取 Minecraft 令牌...");
            var mcToken = await AuthenticateMinecraftAsync(uhs, xstsToken);
            if (string.IsNullOrEmpty(mcToken))
            {
                _log.Error("Minecraft 认证失败");
                return null;
            }

            _log.Info("正在获取玩家信息...");
            var profile = await GetMinecraftProfileAsync(mcToken);
            if (profile == null)
            {
                _log.Error("获取玩家信息失败（可能未拥有 Minecraft）");
                return null;
            }

            _currentAccount = new PlayerAccount
            {
                Uuid = profile.Uuid,
                Username = profile.Name,
                AccessToken = mcToken,
                RefreshToken = msTokens.RefreshToken,
                ExpiresAt = msTokens.ExpiresAt
            };

            // Add to accounts list if not already present, update if exists
            var existingIdx = _config.Config.Accounts.FindIndex(a => a.Uuid == _currentAccount.Uuid);
            if (existingIdx >= 0)
                _config.Config.Accounts[existingIdx] = _currentAccount;
            else
                _config.Config.Accounts.Add(_currentAccount);

            _config.Config.LastAccount = _currentAccount;
            _config.Save();

            _log.Info($"登录成功! 欢迎 {profile.Name}");
            return _currentAccount;
        }
        catch (Exception ex)
        {
            _log.Error($"登录失败: {ex.Message}");
            return null;
        }
    }

    public async Task<PlayerAccount?> TryRefreshAsync()
    {
        if (_currentAccount == null || string.IsNullOrEmpty(_currentAccount.RefreshToken))
            return null;

        try
        {
            _log.Info("正在刷新令牌...");

            var tokens = await RefreshMicrosoftTokenAsync(_currentAccount.RefreshToken);
            if (tokens == null) return null;

            var xblToken = await AuthenticateXboxLiveAsync(tokens.AccessToken);
            if (xblToken == null) return null;

            var (xstsToken, uhs) = await AuthenticateXstsAsync(xblToken);
            if (string.IsNullOrEmpty(xstsToken)) return null;

            var mcToken = await AuthenticateMinecraftAsync(uhs, xstsToken);
            if (string.IsNullOrEmpty(mcToken)) return null;

            _currentAccount.AccessToken = mcToken;
            _currentAccount.RefreshToken = string.IsNullOrEmpty(tokens.RefreshToken)
                ? _currentAccount.RefreshToken
                : tokens.RefreshToken;
            _currentAccount.ExpiresAt = tokens.ExpiresAt;

            _config.Config.LastAccount = _currentAccount;
            _config.Save();

            _log.Info("令牌已刷新");
            return _currentAccount;
        }
        catch
        {
            return null;
        }
    }

    private async Task<string?> ListenForCodeAsync(string authUrl)
    {
        using var listener = new HttpListener();
        listener.Prefixes.Add(RedirectUri);
        listener.Start();

        OpenBrowser(authUrl);

        var cts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try
        {
            var contextTask = listener.GetContextAsync();
            using (cts.Token.Register(() => listener.Stop()))
            {
                try
                {
                    var context = await contextTask;
                    var code = context.Request.QueryString["code"];

                    var responseHtml = string.IsNullOrEmpty(code)
                        ? "<html><body><h2>登录失败</h2><p>请关闭此窗口</p></body></html>"
                        : "<html><body><h2>登录成功!</h2><p>可以关闭此窗口了</p></body></html>";

                    var buffer = Encoding.UTF8.GetBytes(responseHtml);
                    context.Response.ContentType = "text/html; charset=utf-8";
                    context.Response.ContentLength64 = buffer.Length;
                    await context.Response.OutputStream.WriteAsync(buffer);
                    context.Response.Close();

                    return code;
                }
                catch (HttpListenerException) when (cts.IsCancellationRequested)
                {
                    return null;
                }
            }
        }
        finally
        {
            listener.Stop();
        }
    }

    private async Task<MicrosoftAuthResult?> ExchangeCodeForTokenAsync(string code, string codeVerifier)
    {
        var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = ClientId,
            ["code"] = code,
            ["redirect_uri"] = RedirectUri,
            ["code_verifier"] = codeVerifier,
            ["grant_type"] = "authorization_code"
        });

        var response = await _http.PostAsync(
            "https://login.microsoftonline.com/consumers/oauth2/v2.0/token", content);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode) return null;

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        return new MicrosoftAuthResult
        {
            AccessToken = root.GetProperty("access_token").GetString()!,
            RefreshToken = root.TryGetProperty("refresh_token", out var rt)
                ? rt.GetString()!
                : string.Empty,
            ExpiresIn = root.GetProperty("expires_in").GetInt32(),
            ExpiresAt = DateTime.UtcNow.AddSeconds(root.GetProperty("expires_in").GetInt32())
        };
    }

    private async Task<MicrosoftAuthResult?> RefreshMicrosoftTokenAsync(string refreshToken)
    {
        var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = ClientId,
            ["refresh_token"] = refreshToken,
            ["grant_type"] = "refresh_token"
        });

        var response = await _http.PostAsync(
            "https://login.microsoftonline.com/consumers/oauth2/v2.0/token", content);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode) return null;

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        return new MicrosoftAuthResult
        {
            AccessToken = root.GetProperty("access_token").GetString()!,
            RefreshToken = root.TryGetProperty("refresh_token", out var rt) ? rt.GetString()! : refreshToken,
            ExpiresIn = root.GetProperty("expires_in").GetInt32(),
            ExpiresAt = DateTime.UtcNow.AddSeconds(root.GetProperty("expires_in").GetInt32())
        };
    }

    private async Task<string?> AuthenticateXboxLiveAsync(string msAccessToken)
    {
        var payload = JsonSerializer.Serialize(new
        {
            Properties = new
            {
                AuthMethod = "RPS",
                SiteName = "user.auth.xboxlive.com",
                RpsTicket = $"d={msAccessToken}"
            },
            RelyingParty = "http://auth.xboxlive.com",
            TokenType = "JWT"
        });

        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _http.PostAsync(
            "https://user.auth.xboxlive.com/user/authenticate", content);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode) return null;

        var xbl = JsonSerializer.Deserialize<XboxLiveAuthResponse>(json);
        return xbl?.Token;
    }

    private async Task<(string? token, string? uhs)> AuthenticateXstsAsync(string xblToken)
    {
        var payload = JsonSerializer.Serialize(new
        {
            Properties = new
            {
                SandboxId = "RETAIL",
                UserTokens = new[] { xblToken }
            },
            RelyingParty = "rp://api.minecraftservices.com/",
            TokenType = "JWT"
        });

        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _http.PostAsync(
            "https://xsts.auth.xboxlive.com/xsts/authorize", content);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode) return (null, null);

        var xsts = JsonSerializer.Deserialize<XboxLiveAuthResponse>(json);
        var uhs = xsts?.DisplayClaims?.Xui?.FirstOrDefault()?.Uhs;
        return (xsts?.Token, uhs);
    }

    private async Task<string?> AuthenticateMinecraftAsync(string? uhs, string? xstsToken)
    {
        if (string.IsNullOrEmpty(uhs) || string.IsNullOrEmpty(xstsToken))
            return null;

        var payload = JsonSerializer.Serialize(new
        {
            identityToken = $"XBL3.0 x={uhs};{xstsToken}"
        });

        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await _http.PostAsync(
            "https://api.minecraftservices.com/authentication/login_with_xbox", content);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode) return null;

        var mc = JsonSerializer.Deserialize<MinecraftAuthResponse>(json);
        return mc?.AccessToken;
    }

    private async Task<MinecraftProfile?> GetMinecraftProfileAsync(string mcAccessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get,
            "https://api.minecraftservices.com/minecraft/profile");
        request.Headers.Add("Authorization", $"Bearer {mcAccessToken}");

        var response = await _http.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode) return null;

        return JsonSerializer.Deserialize<MinecraftProfile>(json);
    }

    private static (string verifier, string challenge) GeneratePkce()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        var verifier = Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        var challengeBytes = SHA256.HashData(Encoding.UTF8.GetBytes(verifier));
        var challenge = Convert.ToBase64String(challengeBytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        return (verifier, challenge);
    }

    private static void OpenBrowser(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"OpenBrowser failed: {ex.Message}");
        }
    }
}
