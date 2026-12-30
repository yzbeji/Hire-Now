using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HireNow.Application.Admin;
using HireNow.Domain;
using Microsoft.Extensions.Configuration;

namespace HireNow.Infrastructure.Keycloak;

/// <summary>
/// The admin user list and suspensions (HN-30), through Keycloak's admin API.
/// The <c>hirenow-api</c> service account needs the realm-management <c>manage-users</c> role, which the realm export gives it.
/// </summary>
public class KeycloakUserDirectory(HttpClient http, IConfiguration configuration) : IUserDirectory
{
    // An admin is shown as an admin even if they also have another role.
    private static readonly string[] RolePrecedence = [AccountRoles.Admin, AccountRoles.Seller, AccountRoles.Buyer];

    private readonly KeycloakAdmin _admin = new(configuration);

    public async Task<DirectoryPage> SearchAsync(string? search, int skip, int take, CancellationToken cancellationToken)
    {
        var token = await _admin.GetTokenAsync(http, cancellationToken);
        var searchParameter = string.IsNullOrEmpty(search) ? null : $"search={Uri.EscapeDataString(search)}";

        var users = await GetAsync<KeycloakUser[]>(
            $"{_admin.AdminUrl}/users?{(searchParameter is null ? "" : searchParameter + "&")}first={skip}&max={take}&briefRepresentation=true",
            token, cancellationToken);
        var total = await GetAsync<int>(
            $"{_admin.AdminUrl}/users/count{(searchParameter is null ? "" : "?" + searchParameter)}", token, cancellationToken);

        // Keycloak's user list doesn't include roles, so each user on the page is looked up. A page is at most 100 users.
        var roles = await Task.WhenAll(users.Select(user => GetRoleAsync(user.Id, token, cancellationToken)));

        return new(users.Select((user, index) => ToDirectoryUser(user, roles[index])).ToArray(), total);
    }

    public async Task<IReadOnlyList<DirectoryUser>> GetAllAsync(CancellationToken cancellationToken)
    {
        var token = await _admin.GetTokenAsync(http, cancellationToken);
        var users = await GetEveryPageAsync<KeycloakUser>($"{_admin.AdminUrl}/users?briefRepresentation=true", token, cancellationToken);

        // One call per role, rather than one per user. Each user gets their highest role.
        var roles = new Dictionary<string, string>();
        foreach (var role in Enumerable.Reverse(RolePrecedence))
        {
            var members = await GetEveryPageAsync<KeycloakUser>(
                $"{_admin.AdminUrl}/roles/{Uri.EscapeDataString(role)}/users?briefRepresentation=true", token, cancellationToken);
            foreach (var member in members)
            {
                roles[member.Id] = role;
            }
        }

        return users.Select(user => ToDirectoryUser(user, roles.GetValueOrDefault(user.Id))).ToArray();
    }

    public async Task<bool> SetEnabledAsync(string userId, bool enabled, CancellationToken cancellationToken)
    {
        var token = await _admin.GetTokenAsync(http, cancellationToken);
        var userUrl = $"{_admin.AdminUrl}/users/{Uri.EscapeDataString(userId)}";

        using var update = new HttpRequestMessage(HttpMethod.Put, userUrl) { Content = JsonContent.Create(new { enabled }) };
        update.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(update, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }
        response.EnsureSuccessStatusCode();

        if (!enabled)
        {
            // A disabled user can't sign in again, and this ends the sessions they already have, so no new tokens are issued.
            using var logout = new HttpRequestMessage(HttpMethod.Post, $"{userUrl}/logout");
            logout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var logoutResponse = await http.SendAsync(logout, cancellationToken);
            logoutResponse.EnsureSuccessStatusCode();
        }

        return true;
    }

    private async Task<string?> GetRoleAsync(string userId, string token, CancellationToken cancellationToken)
    {
        var roles = await GetAsync<KeycloakRole[]>(
            $"{_admin.AdminUrl}/users/{Uri.EscapeDataString(userId)}/role-mappings/realm", token, cancellationToken);

        return RolePrecedence.FirstOrDefault(role => roles.Any(current => current.Name == role));
    }

    private async Task<List<T>> GetEveryPageAsync<T>(string url, string token, CancellationToken cancellationToken)
    {
        const int pageSize = 100;
        var all = new List<T>();
        while (true)
        {
            var page = await GetAsync<T[]>($"{url}&first={all.Count}&max={pageSize}", token, cancellationToken);
            all.AddRange(page);
            if (page.Length < pageSize)
            {
                return all;
            }
        }
    }

    private static DirectoryUser ToDirectoryUser(KeycloakUser user, string? role) => new(
        user.Id,
        user.Username,
        user.Email,
        user.FirstName,
        user.LastName,
        user.Enabled,
        user.CreatedTimestamp is { } created ? DateTimeOffset.FromUnixTimeMilliseconds(created).UtcDateTime : null,
        role);

    private async Task<T> GetAsync<T>(string url, string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(cancellationToken))!;
    }

    private sealed record KeycloakUser(
        string Id,
        string Username,
        string? Email,
        string? FirstName,
        string? LastName,
        bool Enabled,
        long? CreatedTimestamp);

    private sealed record KeycloakRole(string Name);
}
