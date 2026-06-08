namespace SCL.Core.Helpers;

public static class HttpClientProvider
{
    private static readonly HttpClient _shared = new()
    {
        Timeout = TimeSpan.FromMinutes(10)
    };

    static HttpClientProvider()
    {
        _shared.DefaultRequestHeaders.Add("User-Agent", "SCL-Launcher/1.0");
    }

    public static HttpClient GetClient() => _shared;
}
