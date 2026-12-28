using System.Net.Http.Headers;
using System.Net.Http.Json;
using HireNow.Application.Accounts;
using HireNow.Domain;
using Microsoft.Extensions.Configuration;

namespace HireNow.Infrastructure.Keycloak;

public class KeycloakAccountRoleService(HttpClient http, IConfiguration configuration) : IAccountRoleService
{
    private readonly KeycloakAdmin _admin = new(configuration);

    public async Task<bool> TryAssignInitialRoleAsync(string userId, string role, CancellationToken cancellationToken)
    {
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await _admin.GetTokenAsync(http, cancellationToken));

        var adminUrl = _admin.AdminUrl;
        var mappingsUrl = $"{adminUrl}/users/{Uri.EscapeDataString(userId)}/role-mappings/realm";

        // Checked against Keycloak, not the caller's token, which can be out of date.
        var currentRoles = await http.GetFromJsonAsync<KeycloakRole[]>(mappingsUrl, cancellationToken);
        if (currentRoles!.Any(current => AccountRoles.All.Contains(current.Name)))
        {
            return false;
        }

        var keycloakRole = await http.GetFromJsonAsync<KeycloakRole>($"{adminUrl}/roles/{Uri.EscapeDataString(role)}", cancellationToken);
        var response = await http.PostAsJsonAsync(mappingsUrl, new[] { keycloakRole }, cancellationToken);
        response.EnsureSuccessStatusCode();
        return true;
    }

    private sealed record KeycloakRole(string Id, string Name);
}
