using System.Net;
using System.Net.Http.Json;
using HireNow.Domain;

namespace HireNow.Tests;

public class AdminEndpointTests : IDisposable
{
    private readonly TestApi _api = new();
    private readonly HttpClient _admin;

    public AdminEndpointTests()
    {
        _api.Directory.Add("admin-1", AccountRoles.Admin, firstName: "Ada", lastName: "Admin");
        _api.Directory.Add("seller-1", AccountRoles.Seller, firstName: "Sam", lastName: "Seller");
        _api.Directory.Add("buyer-1", AccountRoles.Buyer);
        _admin = _api.ClientFor("admin-1", AccountRoles.Admin);
    }

    public void Dispose()
    {
        _api.Dispose();
        GC.SuppressFinalize(this);
    }

    public static TheoryData<string, string> AdminRequests => new()
    {
        { "GET", "/admin/users" },
        { "POST", "/admin/users/seller-1/suspend" },
        { "POST", "/admin/users/seller-1/reactivate" },
        { "GET", "/admin/services" },
        { "POST", "/admin/services/1/hide" },
        { "POST", "/admin/services/1/restore" },
        { "GET", "/admin/audit-log" },
        { "GET", "/admin/statistics" },
    };

    [Theory]
    [MemberData(nameof(AdminRequests))]
    public async Task Only_admins_can_reach_the_admin_endpoints(string method, string path)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(_api.Anonymous(), method, path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(_api.ClientFor("seller-1", AccountRoles.Seller), method, path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(_api.ClientFor("buyer-1", AccountRoles.Buyer), method, path)).StatusCode);
    }

    [Fact]
    public async Task The_user_list_shows_name_email_role_status_and_join_date()
    {
        // A display name from the user's profile wins over their Keycloak name.
        await _api.ClientFor("seller-1").PutAsJsonAsync("/me/profile", new { displayName = "Sam's Studio" });

        var page = await _admin.GetFromJsonAsync<PageDto<UserDto>>("/admin/users");

        Assert.Equal(3, page!.Total);
        var seller = page.Items.Single(user => user.Id == "seller-1");
        Assert.Equal("Sam's Studio", seller.Name);
        Assert.Equal("seller-1@hirenow.test", seller.Email);
        Assert.Equal(AccountRoles.Seller, seller.Role);
        Assert.Equal("Active", seller.Status);
        Assert.Equal(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), seller.JoinedAt);
        Assert.Equal("Ada Admin", page.Items.Single(user => user.Id == "admin-1").Name);
        Assert.Equal("buyer-1", page.Items.Single(user => user.Id == "buyer-1").Name);
    }

    [Fact]
    public async Task The_user_list_is_searchable_and_paginated()
    {
        for (var i = 1; i <= 25; i++)
        {
            _api.Directory.Add($"buyer-extra-{i:00}", AccountRoles.Buyer);
        }

        var first = await _admin.GetFromJsonAsync<PageDto<UserDto>>("/admin/users?search=extra");
        var second = await _admin.GetFromJsonAsync<PageDto<UserDto>>("/admin/users?search=extra&page=2");

        Assert.Equal(25, first!.Total);
        Assert.Equal(20, first.Items.Length);
        Assert.Equal(5, second!.Items.Length);
        Assert.Equal(2, second.Page);
        Assert.Empty(first.Items.Select(user => user.Id).Intersect(second.Items.Select(user => user.Id)));
    }

    [Fact]
    public async Task A_suspended_user_is_blocked_and_their_services_leave_search_until_reactivated()
    {
        var seller = _api.ClientFor("seller-1");
        var listing = await ListingEndpointTests.Create(seller);

        var suspended = await _admin.PostAsJsonAsync("/admin/users/seller-1/suspend", new { reason = "Spam listings" });

        Assert.Equal(HttpStatusCode.NoContent, suspended.StatusCode);
        Assert.False(_api.Directory.IsEnabled("seller-1"));
        // Their token is refused at once, not when it expires.
        Assert.Equal(HttpStatusCode.Unauthorized, (await seller.GetAsync("/me/listings")).StatusCode);
        Assert.Empty((await _api.Anonymous().GetFromJsonAsync<ServiceDto[]>("/services"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Anonymous().GetAsync($"/services/{listing.Id}")).StatusCode);
        Assert.Equal("Suspended", (await FindUser("seller-1")).Status);

        var reactivated = await _admin.PostAsync("/admin/users/seller-1/reactivate", null);

        Assert.Equal(HttpStatusCode.NoContent, reactivated.StatusCode);
        Assert.True(_api.Directory.IsEnabled("seller-1"));
        Assert.Equal(HttpStatusCode.OK, (await seller.GetAsync("/me/listings")).StatusCode);
        Assert.Single((await _api.Anonymous().GetFromJsonAsync<ServiceDto[]>("/services"))!);
        Assert.Equal("Active", (await FindUser("seller-1")).Status);
    }

    [Fact]
    public async Task A_suspension_without_a_reason_is_allowed()
    {
        var response = await _admin.PostAsync("/admin/users/buyer-1/suspend", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.ClientFor("buyer-1", AccountRoles.Buyer).GetAsync("/me/requests")).StatusCode);
    }

    [Fact]
    public async Task Suspensions_that_make_no_sense_are_refused()
    {
        Assert.Equal(HttpStatusCode.Conflict, (await _admin.PostAsync("/admin/users/admin-1/suspend", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.PostAsync("/admin/users/nobody/suspend", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _admin.PostAsync("/admin/users/buyer-1/reactivate", null)).StatusCode);

        await _admin.PostAsync("/admin/users/buyer-1/suspend", null);
        Assert.Equal(HttpStatusCode.Conflict, (await _admin.PostAsync("/admin/users/buyer-1/suspend", null)).StatusCode);

        var tooLong = await _admin.PostAsJsonAsync("/admin/users/seller-1/suspend", new { reason = new string('x', 501) });
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.True(_api.Directory.IsEnabled("seller-1"));
    }

    [Fact]
    public async Task A_hidden_service_leaves_search_and_its_seller_sees_why_until_it_is_restored()
    {
        var seller = _api.ClientFor("seller-1");
        await seller.PutAsJsonAsync("/me/profile", new { displayName = "Sam's Studio" });
        var listing = await ListingEndpointTests.Create(seller);

        var hidden = await _admin.PostAsJsonAsync($"/admin/services/{listing.Id}/hide", new { reason = "Misleading photos" });

        Assert.Equal(HttpStatusCode.NoContent, hidden.StatusCode);
        Assert.Empty((await _api.Anonymous().GetFromJsonAsync<ServiceDto[]>("/services"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await _api.Anonymous().GetAsync($"/services/{listing.Id}")).StatusCode);
        Assert.Empty((await _api.Anonymous().GetFromJsonAsync<SellerDto>("/sellers/seller-1"))!.Services);
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        Assert.Equal(HttpStatusCode.NotFound,
            (await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "Can you help?" })).StatusCode);

        var mine = Assert.Single((await seller.GetFromJsonAsync<SellerListingDto[]>("/me/listings"))!);
        Assert.True(mine.Hidden);
        Assert.Equal("Misleading photos", mine.HiddenReason);
        Assert.Equal("Published", mine.Status);

        var restored = await _admin.PostAsync($"/admin/services/{listing.Id}/restore", null);

        Assert.Equal(HttpStatusCode.NoContent, restored.StatusCode);
        Assert.Single((await _api.Anonymous().GetFromJsonAsync<ServiceDto[]>("/services"))!);
        Assert.False(Assert.Single((await seller.GetFromJsonAsync<SellerListingDto[]>("/me/listings"))!).Hidden);
    }

    [Fact]
    public async Task Hiding_needs_a_reason_and_hide_and_restore_only_change_what_they_should()
    {
        var listing = await ListingEndpointTests.Create(_api.ClientFor("seller-1"));

        Assert.Equal(HttpStatusCode.BadRequest,
            (await _admin.PostAsJsonAsync($"/admin/services/{listing.Id}/hide", new { reason = "  " })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _admin.PostAsync($"/admin/services/{listing.Id}/restore", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await _admin.PostAsJsonAsync("/admin/services/999/hide", new { reason = "Spam" })).StatusCode);

        await _admin.PostAsJsonAsync($"/admin/services/{listing.Id}/hide", new { reason = "Spam" });
        Assert.Equal(HttpStatusCode.Conflict,
            (await _admin.PostAsJsonAsync($"/admin/services/{listing.Id}/hide", new { reason = "Spam" })).StatusCode);
    }

    [Fact]
    public async Task A_hidden_service_leaves_the_following_feed_and_saved_services()
    {
        var listing = await ListingEndpointTests.Create(_api.ClientFor("seller-1"));
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        await buyer.PostAsync("/me/following/seller-1", null);
        await buyer.PostAsync($"/me/saved-listings/{listing.Id}", null);

        await _admin.PostAsJsonAsync($"/admin/services/{listing.Id}/hide", new { reason = "Spam" });

        Assert.Equal("[]", await buyer.GetStringAsync("/me/following/feed"));
        Assert.Contains("\"isAvailable\":false", await buyer.GetStringAsync("/me/saved-listings"));
        await buyer.DeleteAsync($"/me/saved-listings/{listing.Id}");
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.PostAsync($"/me/saved-listings/{listing.Id}", null)).StatusCode);
    }

    [Fact]
    public async Task The_service_list_shows_every_status_and_can_be_searched_and_filtered()
    {
        var seller = _api.ClientFor("seller-1");
        await seller.PutAsJsonAsync("/me/profile", new { displayName = "Sam's Studio" });
        var published = await ListingEndpointTests.Create(seller);
        var draft = await ListingEndpointTests.Create(seller, status: "Draft");
        await _admin.PostAsJsonAsync($"/admin/services/{published.Id}/hide", new { reason = "Spam" });

        var all = await _admin.GetFromJsonAsync<PageDto<AdminServiceDto>>("/admin/services");
        var hidden = await _admin.GetFromJsonAsync<PageDto<AdminServiceDto>>("/admin/services?status=hidden");
        var drafts = await _admin.GetFromJsonAsync<PageDto<AdminServiceDto>>("/admin/services?status=Draft");
        var bySeller = await _admin.GetFromJsonAsync<PageDto<AdminServiceDto>>("/admin/services?search=studio");
        var none = await _admin.GetFromJsonAsync<PageDto<AdminServiceDto>>("/admin/services?search=plumbing");

        Assert.Equal(2, all!.Total);
        var hiddenItem = Assert.Single(hidden!.Items);
        Assert.Equal(published.Id, hiddenItem.Id);
        Assert.Equal("Spam", hiddenItem.HiddenReason);
        Assert.Equal("Sam's Studio", hiddenItem.SellerName);
        Assert.Equal(draft.Id, Assert.Single(drafts!.Items).Id);
        Assert.Equal(2, bySeller!.Total);
        Assert.Equal(0, none!.Total);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/admin/services?status=Deleted")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/admin/services?status=7")).StatusCode);
    }

    [Fact]
    public async Task Every_admin_action_is_in_the_audit_log_newest_first()
    {
        var listing = await ListingEndpointTests.Create(_api.ClientFor("seller-1"));
        await _admin.PostAsJsonAsync("/admin/users/buyer-1/suspend", new { reason = "Abusive messages" });
        await _admin.PostAsync("/admin/users/buyer-1/reactivate", null);
        await _admin.PostAsJsonAsync($"/admin/services/{listing.Id}/hide", new { reason = "Spam" });
        await _admin.PostAsync($"/admin/services/{listing.Id}/restore", null);
        // A refused action changes nothing, so it isn't logged.
        await _admin.PostAsync("/admin/users/admin-1/suspend", null);

        var log = await _admin.GetFromJsonAsync<PageDto<AuditDto>>("/admin/audit-log");

        Assert.Equal(
            [AdminActions.RestoreService, AdminActions.HideService, AdminActions.ReactivateUser, AdminActions.SuspendUser],
            log!.Items.Select(entry => entry.Action));
        var suspension = log.Items[^1];
        Assert.Equal("admin-1", suspension.AdminUserId);
        Assert.Equal("User", suspension.TargetType);
        Assert.Equal("buyer-1", suspension.TargetId);
        Assert.Equal("Abusive messages", suspension.Reason);
        Assert.Equal(listing.Id.ToString(), log.Items[0].TargetId);
    }

    private async Task<UserDto> FindUser(string id) =>
        (await _admin.GetFromJsonAsync<PageDto<UserDto>>("/admin/users"))!.Items.Single(user => user.Id == id);

    private static Task<HttpResponseMessage> Send(HttpClient client, string method, string path) =>
        client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

    private sealed record PageDto<T>(T[] Items, int Total, int Page, int PageSize);
    private sealed record UserDto(string Id, string Name, string? Email, string Role, string Status, DateTime? JoinedAt);
    private sealed record AdminServiceDto(int Id, string Title, string SellerName, string Status, bool Hidden, string? HiddenReason);
    private sealed record AuditDto(string AdminUserId, string Action, string TargetType, string TargetId, string? Reason);
    private sealed record ServiceDto(int Id);
    private sealed record SellerDto(ServiceDto[] Services);
    private sealed record SellerListingDto(int Id, string Status, bool Hidden, string? HiddenReason);
}
