using System.Text.Json.Serialization;

namespace SCL.Core.Models;

public class MicrosoftAuthResult
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public int ExpiresIn { get; set; }
    public DateTime ExpiresAt { get; set; }

    public bool IsExpired => DateTime.UtcNow >= ExpiresAt;
}

public class XboxLiveAuthResponse
{
    [JsonPropertyName("Token")]
    public string Token { get; set; } = string.Empty;

    [JsonPropertyName("DisplayClaims")]
    public XboxDisplayClaims? DisplayClaims { get; set; }
}

public class XboxDisplayClaims
{
    [JsonPropertyName("xui")]
    public List<XboxUserInfo>? Xui { get; set; }
}

public class XboxUserInfo
{
    [JsonPropertyName("uhs")]
    public string Uhs { get; set; } = string.Empty;
}

public class MinecraftAuthResponse
{
    [JsonPropertyName("access_token")]
    public string AccessToken { get; set; } = string.Empty;

    [JsonPropertyName("token_type")]
    public string TokenType { get; set; } = string.Empty;

    [JsonPropertyName("expires_in")]
    public int ExpiresIn { get; set; }
}

public class MinecraftProfile
{
    [JsonPropertyName("id")]
    public string Uuid { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("skins")]
    public List<MinecraftSkin> Skins { get; set; } = [];

    [JsonPropertyName("capes")]
    public List<MinecraftCape>? Capes { get; set; }
}

public class MinecraftSkin
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("state")]
    public string State { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("variant")]
    public string Variant { get; set; } = string.Empty;
}

public class MinecraftCape
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("state")]
    public string State { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;
}

public class PlayerAccount
{
    public string Uuid { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public bool IsLoggedIn => !string.IsNullOrEmpty(AccessToken);

    /// <summary>Public avatar URL (mc-heads.net, no auth needed).</summary>
    public string AvatarUrl => string.IsNullOrEmpty(Uuid)
        ? ""
        : $"https://mc-heads.net/avatar/{Uuid}/64";
}
