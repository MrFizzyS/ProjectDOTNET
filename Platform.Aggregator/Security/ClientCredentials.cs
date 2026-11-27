using System.Net.Http.Headers;
using System.Text.Json;

namespace Platform.Aggregator.Security;

public sealed class ClientCredentialsTokenProvider(IHttpClientFactory factory, IConfiguration cfg)
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string? _token;
    private DateTime _expires;

    public async Task<string?> GetTokenAsync(CancellationToken ct)
    {
        if (cfg["Auth:Mode"] != "IdentityServer") return null;
        if (_token is not null && DateTime.UtcNow < _expires) return _token;

        await _lock.WaitAsync(ct);
        try
        {
            if (_token is not null && DateTime.UtcNow < _expires) return _token;

            var http = factory.CreateClient("token-client");
            var resp = await http.PostAsync($"{cfg["Auth:Authority"]!.TrimEnd('/')}/connect/token",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = cfg["Auth:ClientId"]!,
                    ["client_secret"] = cfg["Auth:ClientSecret"]!,
                    ["scope"] = "orders.read catalog.read reviews.read"
                }), ct);
            resp.EnsureSuccessStatusCode();

            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            _token = doc.RootElement.GetProperty("access_token").GetString();
            _expires = DateTime.UtcNow.AddSeconds(doc.RootElement.GetProperty("expires_in").GetInt32() - 60);
            return _token;
        }
        finally { _lock.Release(); }
    }
}

public sealed class ClientCredentialsHandler(ClientCredentialsTokenProvider tokens) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var token = await tokens.GetTokenAsync(ct);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, ct);
    }
}