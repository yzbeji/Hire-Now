using System.Net;
using System.Net.Http.Json;
using HireNow.Infrastructure.Keycloak;
using Microsoft.Extensions.Configuration;

namespace HireNow.Tests;

public class KeycloakUserDirectoryTests
{
    private const string Admin = "/admin/realms/hirenow";

    private sealed class FakeKeycloak : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];
        public string? UpdateBody { get; private set; }
        public HashSet<string> MissingUsers { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/protocol/openid-connect/token"))
            {
                return Json(new { access_token = "service-token" });
            }

            Assert.Equal("service-token", request.Headers.Authorization?.Parameter);
            Requests.Add($"{request.Method} {request.RequestUri.PathAndQuery}");

            if (MissingUsers.Any(id => path.StartsWith($"{Admin}/users/{id}")))
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            if (request.Method == HttpMethod.Put)
            {
                UpdateBody = await request.Content!.ReadAsStringAsync(cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (request.Method == HttpMethod.Post)
            {
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return path switch
            {
                $"{Admin}/users/count" => Json(42),
                $"{Admin}/users" => Json(new object[]
                {
                    new { id = "u-1", username = "ada", email = "ada@hirenow.test", firstName = "Ada", lastName = "Admin",
                          enabled = true, createdTimestamp = 1_764_547_200_000 },
                    new { id = "u-2", username = "sam", enabled = false },
                }),
                $"{Admin}/users/u-1/role-mappings/realm" => Json(new[] { new { name = "Seller" }, new { name = "Admin" } }),
                $"{Admin}/roles/Admin/users" => Json(new[] { new { id = "u-1", username = "ada", enabled = true } }),
                $"{Admin}/roles/Seller/users" => Json(new[] { new { id = "u-1", username = "ada", enabled = true } }),
                $"{Admin}/roles/Buyer/users" => Json(new[] { new { id = "u-2", username = "sam", enabled = false } }),
                _ => Json(new[] { new { name = "default-roles-hirenow" } }),
            };
        }

        private static HttpResponseMessage Json(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
    }

    private static KeycloakUserDirectory CreateDirectory(HttpMessageHandler keycloak) => new(
        new HttpClient(keycloak),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Keycloak:Authority"] = "http://keycloak.test/realms/hirenow",
            ["Keycloak:ApiClientSecret"] = "secret",
        }).Build());

    [Fact]
    public async Task Search_returns_a_page_of_users_with_their_role_and_the_total()
    {
        var keycloak = new FakeKeycloak();

        var page = await CreateDirectory(keycloak).SearchAsync("a d", skip: 20, take: 20, CancellationToken.None);

        Assert.Equal(42, page.Total);
        Assert.Contains($"GET {Admin}/users?search=a%20d&first=20&max=20&briefRepresentation=true", keycloak.Requests);
        Assert.Contains($"GET {Admin}/users/count?search=a%20d", keycloak.Requests);

        var ada = page.Users[0];
        Assert.Equal(("u-1", "ada", "ada@hirenow.test", "Ada", "Admin", true), (ada.Id, ada.Username, ada.Email, ada.FirstName, ada.LastName, ada.Enabled));
        Assert.Equal(new DateTime(2025, 12, 1, 0, 0, 0, DateTimeKind.Utc), ada.CreatedAt);
        // An admin who is also a seller is listed as an admin.
        Assert.Equal("Admin", ada.Role);

        var sam = page.Users[1];
        Assert.False(sam.Enabled);
        Assert.Null(sam.CreatedAt);
        Assert.Null(sam.Role);
    }

    [Fact]
    public async Task Search_without_a_term_lists_everyone()
    {
        var keycloak = new FakeKeycloak();

        await CreateDirectory(keycloak).SearchAsync(null, skip: 0, take: 20, CancellationToken.None);

        Assert.Contains($"GET {Admin}/users?first=0&max=20&briefRepresentation=true", keycloak.Requests);
        Assert.Contains($"GET {Admin}/users/count", keycloak.Requests);
    }

    [Fact]
    public async Task All_users_come_with_their_highest_role_from_one_call_per_role()
    {
        var keycloak = new FakeKeycloak();

        var users = await CreateDirectory(keycloak).GetAllAsync(CancellationToken.None);

        Assert.Equal([("u-1", "Admin"), ("u-2", "Buyer")], users.Select(user => (user.Id, user.Role)));
        Assert.Equal(new DateTime(2025, 12, 1, 0, 0, 0, DateTimeKind.Utc), users[0].CreatedAt);
        Assert.Contains($"GET {Admin}/users?briefRepresentation=true&first=0&max=100", keycloak.Requests);
        Assert.DoesNotContain(keycloak.Requests, request => request.Contains("role-mappings"));
    }

    [Fact]
    public async Task All_users_are_read_page_by_page()
    {
        var keycloak = new PagedKeycloak(userCount: 230);

        var users = await CreateDirectory(keycloak).GetAllAsync(CancellationToken.None);

        Assert.Equal(230, users.Count);
        Assert.Equal(230, users.Select(user => user.Id).Distinct().Count());
        Assert.Equal(["first=0", "first=100", "first=200"], keycloak.UserPages);
    }

    /// <summary>Keycloak with many users and no roles, serving them a page at a time.</summary>
    private sealed class PagedKeycloak(int userCount) : HttpMessageHandler
    {
        public List<string> UserPages { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            if (uri.AbsolutePath.EndsWith("/protocol/openid-connect/token"))
            {
                return Task.FromResult(Json(new { access_token = "service-token" }));
            }

            var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
            var first = int.Parse(query["first"]!);
            var max = int.Parse(query["max"]!);
            if (uri.AbsolutePath != $"{Admin}/users")
            {
                return Task.FromResult(Json(Array.Empty<object>()));
            }

            UserPages.Add($"first={first}");
            var page = Enumerable.Range(first, Math.Max(0, Math.Min(max, userCount - first)))
                .Select(index => new { id = $"u-{index}", username = $"user{index}", enabled = true });
            return Task.FromResult(Json(page.ToArray()));
        }

        private static HttpResponseMessage Json(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
    }

    [Fact]
    public async Task Disabling_a_user_also_ends_their_sessions()
    {
        var keycloak = new FakeKeycloak();

        var found = await CreateDirectory(keycloak).SetEnabledAsync("u-1", enabled: false, CancellationToken.None);

        Assert.True(found);
        Assert.Equal("{\"enabled\":false}", keycloak.UpdateBody);
        Assert.Equal([$"PUT {Admin}/users/u-1", $"POST {Admin}/users/u-1/logout"], keycloak.Requests);
    }

    [Fact]
    public async Task Enabling_a_user_only_updates_them()
    {
        var keycloak = new FakeKeycloak();

        await CreateDirectory(keycloak).SetEnabledAsync("u-1", enabled: true, CancellationToken.None);

        Assert.Equal("{\"enabled\":true}", keycloak.UpdateBody);
        Assert.Equal([$"PUT {Admin}/users/u-1"], keycloak.Requests);
    }

    [Fact]
    public async Task An_unknown_user_is_reported_as_not_found()
    {
        var keycloak = new FakeKeycloak();
        keycloak.MissingUsers.Add("ghost");

        Assert.False(await CreateDirectory(keycloak).SetEnabledAsync("ghost", enabled: false, CancellationToken.None));
    }
}
