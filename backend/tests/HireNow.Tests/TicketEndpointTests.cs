using System.Net;
using System.Net.Http.Json;
using HireNow.Domain;

namespace HireNow.Tests;

public class TicketEndpointTests : IDisposable
{
    private readonly TestApi _api = new();
    private readonly HttpClient _admin;
    private readonly HttpClient _seller;
    private readonly HttpClient _buyer;

    public TicketEndpointTests()
    {
        _admin = _api.ClientFor("admin-1", AccountRoles.Admin);
        _seller = _api.ClientFor("seller-1", AccountRoles.Seller);
        _buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
    }

    public void Dispose()
    {
        _api.Dispose();
        GC.SuppressFinalize(this);
    }

    private static object Feedback(string subject = "Love the app") =>
        new { type = "Feedback", subject, description = "Search could use a price filter." };

    private static async Task<MyTicketDto> Send(HttpClient client, object ticket)
    {
        var response = await client.PostAsJsonAsync("/me/tickets", ticket);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MyTicketDto>())!;
    }

    [Fact]
    public async Task Any_signed_in_user_can_send_a_ticket_and_find_it_under_my_tickets()
    {
        var noRoleYet = _api.ClientFor("new-user", role: "");

        var fromBuyer = await Send(_buyer, Feedback("First"));
        await Send(_seller, Feedback("From the seller"));
        await Send(noRoleYet, Feedback("Before choosing a role"));
        var second = await Send(_buyer, new { type = "complaint", subject = "Second", description = "A seller was rude.", reportedUserId = "seller-1" });

        Assert.Equal("Open", fromBuyer.Status);
        Assert.Equal("Complaint", second.Type);
        Assert.Equal("seller-1", second.ReportedUserId);
        var mine = (await _buyer.GetFromJsonAsync<MyTicketDto[]>("/me/tickets"))!;
        Assert.Equal(["Second", "First"], mine.Select(ticket => ticket.Subject));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Anonymous().PostAsJsonAsync("/me/tickets", Feedback())).StatusCode);
    }

    [Fact]
    public async Task Users_only_see_their_own_tickets()
    {
        var ticket = await Send(_buyer, Feedback());

        Assert.Equal(HttpStatusCode.NotFound, (await _seller.GetAsync($"/me/tickets/{ticket.Id}")).StatusCode);
        Assert.Empty((await _seller.GetFromJsonAsync<MyTicketDto[]>("/me/tickets"))!);
        Assert.Equal(HttpStatusCode.OK, (await _buyer.GetAsync($"/me/tickets/{ticket.Id}")).StatusCode);
    }

    public static TheoryData<object, string> InvalidTickets => new()
    {
        { new { type = "Praise", subject = "Hi", description = "Hello" }, "type" },
        { new { type = "1", subject = "Hi", description = "Hello" }, "type" },
        { new { type = "Feedback", subject = "  ", description = "Hello" }, "subject" },
        { new { type = "Feedback", subject = new string('x', 201), description = "Hello" }, "subject" },
        { new { type = "Feedback", subject = "Hi", description = "" }, "description" },
        { new { type = "Feedback", subject = "Hi", description = new string('x', 4001) }, "description" },
        { new { type = "Complaint", subject = "Hi", description = "Hello", orderId = 999 }, "orderId" },
        { new { type = "Complaint", subject = "Hi", description = "Hello", reportedUserId = "buyer-1" }, "reportedUserId" },
    };

    [Theory]
    [MemberData(nameof(InvalidTickets))]
    public async Task Invalid_tickets_are_refused_with_the_field_that_is_wrong(object ticket, string field)
    {
        var response = await _buyer.PostAsJsonAsync("/me/tickets", ticket);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains($"\"{field}\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_complaint_can_only_be_about_one_of_your_own_orders()
    {
        var orderId = await CreateDeclinedOrder();
        var stranger = _api.ClientFor("buyer-2", AccountRoles.Buyer);

        var byStranger = await stranger.PostAsJsonAsync("/me/tickets",
            new { type = "Complaint", subject = "Hi", description = "Hello", orderId });

        Assert.Equal(HttpStatusCode.BadRequest, byStranger.StatusCode);
        // Both sides of the order may complain about it.
        await Send(_buyer, new { type = "Complaint", subject = "From the buyer", description = "Hello", orderId });
        await Send(_seller, new { type = "Complaint", subject = "From the seller", description = "Hello", orderId });
    }

    [Fact]
    public async Task Only_admins_can_reach_the_inbox()
    {
        var ticket = await Send(_buyer, Feedback());

        foreach (var client in new[] { _buyer, _seller })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/admin/tickets")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/admin/tickets/{ticket.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await client.PostAsJsonAsync($"/admin/tickets/{ticket.Id}/replies", new { message = "Hi" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await client.PostAsJsonAsync($"/admin/tickets/{ticket.Id}/status", new { status = "Resolved" })).StatusCode);
        }
    }

    [Fact]
    public async Task The_inbox_lists_tickets_newest_first_and_filters_by_status_and_type()
    {
        await _seller.PutAsJsonAsync("/me/profile", new { displayName = "Sam's Studio" });
        var feedback = await Send(_seller, Feedback("Feedback"));
        var complaint = await Send(_buyer, new { type = "Complaint", subject = "Complaint", description = "Hello" });
        await _admin.PostAsJsonAsync($"/admin/tickets/{complaint.Id}/status", new { status = "Resolved" });

        var all = await Inbox("");
        var open = await Inbox("?status=open");
        var complaints = await Inbox("?type=Complaint");
        var resolvedFeedback = await Inbox("?status=Resolved&type=Feedback");

        Assert.Equal(["Complaint", "Feedback"], all.Items.Select(ticket => ticket.Subject));
        var row = all.Items[1];
        Assert.Equal(("Feedback", "Open", "seller-1", "Sam's Studio"), (row.Type, row.Status, row.AuthorId, row.AuthorName));
        Assert.Equal("User", all.Items[0].AuthorName);
        Assert.Equal(feedback.Id, Assert.Single(open.Items).Id);
        Assert.Equal(complaint.Id, Assert.Single(complaints.Items).Id);
        Assert.Empty(resolvedFeedback.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/admin/tickets?status=Closed")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/admin/tickets?type=Bug")).StatusCode);
    }

    [Fact]
    public async Task The_inbox_is_paginated()
    {
        for (var i = 1; i <= 23; i++)
        {
            await Send(_buyer, Feedback($"Ticket {i}"));
        }

        var first = await Inbox("");
        var second = await Inbox("?page=2");

        Assert.Equal(23, first.Total);
        Assert.Equal(20, first.Items.Length);
        Assert.Equal(3, second.Items.Length);
        Assert.Equal("Ticket 23", first.Items[0].Subject);
    }

    [Fact]
    public async Task An_admin_reply_moves_the_ticket_to_in_review_and_the_user_sees_it_from_support()
    {
        var ticket = await Send(_buyer, Feedback());

        var replied = await _admin.PostAsJsonAsync($"/admin/tickets/{ticket.Id}/replies", new { message = "  Thanks, noted!  " });

        Assert.Equal(HttpStatusCode.NoContent, replied.StatusCode);
        var mine = (await _buyer.GetFromJsonAsync<MyTicketDto>($"/me/tickets/{ticket.Id}"))!;
        Assert.Equal("InReview", mine.Status);
        var reply = Assert.Single(mine.Replies);
        Assert.Equal(("HireNow support", "Thanks, noted!"), (reply.Author, reply.Message));
        // The admin sees which admin answered.
        var detail = (await _admin.GetFromJsonAsync<AdminTicketDto>($"/admin/tickets/{ticket.Id}"))!;
        Assert.Equal("admin-1", Assert.Single(detail.Replies).Author);
    }

    [Fact]
    public async Task An_admin_can_change_the_status_and_the_user_sees_it()
    {
        var ticket = await Send(_buyer, Feedback());

        Assert.Equal(HttpStatusCode.NoContent,
            (await _admin.PostAsJsonAsync($"/admin/tickets/{ticket.Id}/status", new { status = "Resolved" })).StatusCode);
        Assert.Equal("Resolved", (await _buyer.GetFromJsonAsync<MyTicketDto>($"/me/tickets/{ticket.Id}"))!.Status);

        // A reply to a resolved ticket doesn't reopen it; the admin decides that.
        await _admin.PostAsJsonAsync($"/admin/tickets/{ticket.Id}/replies", new { message = "One more thing." });
        Assert.Equal("Resolved", (await _buyer.GetFromJsonAsync<MyTicketDto>($"/me/tickets/{ticket.Id}"))!.Status);

        Assert.Equal(HttpStatusCode.NoContent,
            (await _admin.PostAsJsonAsync($"/admin/tickets/{ticket.Id}/status", new { status = "Open" })).StatusCode);
    }

    [Fact]
    public async Task Admin_actions_on_tickets_that_make_no_sense_are_refused()
    {
        var ticket = await Send(_buyer, Feedback());

        Assert.Equal(HttpStatusCode.Conflict,
            (await _admin.PostAsJsonAsync($"/admin/tickets/{ticket.Id}/status", new { status = "Open" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _admin.PostAsJsonAsync($"/admin/tickets/{ticket.Id}/status", new { status = "Closed" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _admin.PostAsJsonAsync($"/admin/tickets/{ticket.Id}/replies", new { message = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _admin.PostAsJsonAsync($"/admin/tickets/{ticket.Id}/replies", new { message = new string('x', 2001) })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await _admin.PostAsJsonAsync("/admin/tickets/999/replies", new { message = "Hi" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await _admin.PostAsJsonAsync("/admin/tickets/999/status", new { status = "Resolved" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync("/admin/tickets/999")).StatusCode);
    }

    [Fact]
    public async Task For_a_complaint_about_an_order_the_admin_sees_the_order_and_its_timeline()
    {
        await _seller.PutAsJsonAsync("/me/profile", new { displayName = "Sam's Studio" });
        var orderId = await CreateDeclinedOrder();
        var complaint = await Send(_buyer,
            new { type = "Complaint", subject = "Declined for no reason", description = "Hello", orderId, reportedUserId = "seller-1" });

        var detail = (await _admin.GetFromJsonAsync<AdminTicketDto>($"/admin/tickets/{complaint.Id}"))!;

        Assert.Equal("Hello", detail.Description);
        Assert.Equal("Sam's Studio", detail.ReportedUserName);
        var order = detail.Order!;
        Assert.Equal((orderId, "Logo design", "buyer-1", "Sam's Studio", "Declined"),
            (order.Id, order.ServiceTitle, order.BuyerId, order.SellerName, order.Status));
        Assert.Equal(["Requested", "Declined"], order.Timeline.Select(item => item.Status));
        Assert.Equal("Sam's Studio", order.Timeline[1].ChangedByName);
        Assert.Null((await _admin.GetFromJsonAsync<AdminTicketDto>($"/admin/tickets/{(await Send(_buyer, Feedback())).Id}"))!.Order);
    }

    [Fact]
    public async Task Replies_and_status_changes_are_in_the_audit_log()
    {
        var ticket = await Send(_buyer, Feedback());
        await _admin.PostAsJsonAsync($"/admin/tickets/{ticket.Id}/replies", new { message = "On it." });
        await _admin.PostAsJsonAsync($"/admin/tickets/{ticket.Id}/status", new { status = "Resolved" });

        var log = (await _admin.GetFromJsonAsync<PageDto<AuditDto>>("/admin/audit-log"))!;

        Assert.Equal(
            [(AdminActions.ChangeTicketStatus, "Resolved"), (AdminActions.ReplyToTicket, (string?)null)],
            log.Items.Select(entry => (entry.Action, entry.Reason)));
        Assert.All(log.Items, entry => Assert.Equal(("Ticket", ticket.Id.ToString()), (entry.TargetType, entry.TargetId)));
    }

    private async Task<int> CreateDeclinedOrder()
    {
        var listing = await ListingEndpointTests.Create(_seller);
        var request = await _buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "Can you help?" });
        request.EnsureSuccessStatusCode();
        var orderId = (await request.Content.ReadFromJsonAsync<IdDto>())!.Id;
        (await _seller.PostAsJsonAsync($"/seller/requests/{orderId}/decline", new { reason = "Busy" })).EnsureSuccessStatusCode();
        return orderId;
    }

    private async Task<PageDto<SummaryDto>> Inbox(string query) =>
        (await _admin.GetFromJsonAsync<PageDto<SummaryDto>>($"/admin/tickets{query}"))!;

    private sealed record IdDto(int Id);
    private sealed record PageDto<T>(T[] Items, int Total, int Page, int PageSize);
    private sealed record ReplyDto(string Author, string Message);
    private sealed record MyTicketDto(int Id, string Type, string Status, string Subject, string? ReportedUserId, ReplyDto[] Replies);
    private sealed record SummaryDto(int Id, string Type, string Status, string Subject, string AuthorId, string AuthorName);
    private sealed record TimelineDto(string Status, string ChangedByName);
    private sealed record OrderDto(int Id, string ServiceTitle, string BuyerId, string SellerName, string Status, TimelineDto[] Timeline);
    private sealed record AdminTicketDto(string Description, string? ReportedUserName, ReplyDto[] Replies, OrderDto? Order);
    private sealed record AuditDto(string Action, string TargetType, string TargetId, string? Reason);
}
