using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;

namespace HireNow.Infrastructure.Keycloak;

/// <summary>Calls Keycloak's admin API as the <c>hirenow-api</c> service account.</summary>
internal sealed class KeycloakAdmin
{
    private const string ClientId = "hirenow-api";

    private readonly string _authority;
    private readonly string _clientSecret;

    public KeycloakAdmin(IConfiguration configuration)
    {
        _authority = configuration["Keycloak:Authority"]
            ?? throw new InvalidOperationException("Keycloak:Authority is not configured.");
        _clientSecret = configuration["Keycloak:ApiClientSecret"]
            ?? throw new InvalidOperationException("Keycloak:ApiClientSecret is not configured.");
    }

    /// <summary>The realm's admin API, e.g. <c>http://localhost:8081/admin/realms/hirenow</c>.</summary>
    public string AdminUrl => _authority.Replace("/realms/", "/admin/realms/");

    public async Task<string> GetTokenAsync(HttpClient http, CancellationToken cancellationToken)
    {
        var response = await http.PostAsync(
            $"{_authority}/protocol/openid-connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = ClientId,
                ["client_secret"] = _clientSecret,
            }),
            cancellationToken);
        response.EnsureSuccessStatusCode();

        var token = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);
        return token!.AccessToken;
    }

    private sealed record TokenResponse([property: JsonPropertyName("access_token")] string AccessToken);
}
