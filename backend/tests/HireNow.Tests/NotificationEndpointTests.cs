using System.Net;
using System.Net.Http.Json;
using HireNow.Api.Endpoints;
using HireNow.Application.Chat;
using HireNow.Domain;
using HireNow.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace HireNow.Tests;

public sealed class NotificationEndpointTests : IDisposable
{
    private readonly TestApi _api = new();

    [Fact]
    public async Task Order_notification_is_private_and_can_be_marked_read()
    {
        var seller = _api.ClientFor("seller-1");
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var listing = await ListingEndpointTests.Create(seller);

        var response = await buyer.PostAsJsonAsync($"/services/{listing.Id}/requests", new { message = "A logo" });
        response.EnsureSuccessStatusCode();

        var notification = (await seller.GetFromJsonAsync<NotificationResponse[]>("/notifications"))!.Single();
        Assert.Equal("NewRequest", notification.Type);
        Assert.Equal($"/orders/{notification.OrderId}", notification.Link);
        Assert.Empty((await buyer.GetFromJsonAsync<NotificationResponse[]>("/notifications"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.PostAsync($"/notifications/{notification.Id}/read", null)).StatusCode);

        var read = await seller.PostAsync($"/notifications/{notification.Id}/read", null);
        Assert.Equal(HttpStatusCode.NoContent, read.StatusCode);
        Assert.Equal(0, (await seller.GetFromJsonAsync<CountResponse>("/notifications/unread-count"))!.Count);
    }

    [Fact]
    public async Task Reading_a_message_updates_seen_state_and_unread_counts()
    {
        var (buyer, seller, conversationId) = await ConversationAsync();
        var message = await SendAsync(conversationId, "buyer-1", "Hello");
        var summary = (await seller.GetFromJsonAsync<ConversationSummary[]>("/conversations"))!.Single();
        Assert.Equal("Hello", summary.LastMessage);
        Assert.Equal(1, summary.UnreadCount);
        Assert.Equal(1, (await seller.GetFromJsonAsync<CountResponse>("/notifications/unread-count"))!.Count);

        var response = await seller.PostAsJsonAsync($"/conversations/{conversationId}/read", new { throughMessageId = message.Id });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var history = (await buyer.GetFromJsonAsync<MessagePage>($"/conversations/{conversationId}/messages"))!;
        Assert.NotNull(Assert.Single(history.Items).ReadAt);
        Assert.Equal(0, (await seller.GetFromJsonAsync<ConversationSummary[]>("/conversations"))!.Single().UnreadCount);
        Assert.Equal(0, (await seller.GetFromJsonAsync<CountResponse>("/notifications/unread-count"))!.Count);
    }

    [Fact]
    public async Task Messages_load_in_pages_without_duplicates()
    {
        var (_, seller, conversationId) = await ConversationAsync();
        using (var scope = _api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HireNowDbContext>();
            var sentAt = DateTime.UtcNow.AddMinutes(-1);
            db.ChatMessages.AddRange(Enumerable.Range(1, 3).Select(index => new ChatMessage
            {
                Id = Guid.Parse($"00000000-0000-0000-0000-{index:000000000000}"),
                ConversationId = conversationId,
                SenderId = "buyer-1",
                Content = $"Message {index}",
                SentAt = sentAt,
            }));
            await db.SaveChangesAsync();
        }

        var first = (await seller.GetFromJsonAsync<MessagePage>($"/conversations/{conversationId}/messages?limit=2"))!;
        Assert.Equal(new[] { "Message 2", "Message 3" }, first.Items.Select(m => m.Content));
        Assert.Equal(first.Items[0].Id, first.NextBefore);

        var older = (await seller.GetFromJsonAsync<MessagePage>(
            $"/conversations/{conversationId}/messages?limit=2&before={first.NextBefore}"))!;
        Assert.Equal("Message 1", Assert.Single(older.Items).Content);
        Assert.Null(older.NextBefore);
    }

    [Fact]
    public async Task Buyer_starts_chat_and_receives_the_sellers_reply_live()
    {
        var (buyer, seller, conversationId) = await ConversationAsync();
        var forbidden = await seller.PostAsJsonAsync("/conversations", new { sellerId = "buyer-1" });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var buyerHub = await TestChatConnection.ConnectAsync(_api, buyer);
        using var sellerHub = await TestChatConnection.ConnectAsync(_api, seller);
        var reply = await sellerHub.InvokeAsync("SendMessage", conversationId, "Hello buyer");
        Assert.False(reply.TryGetProperty("error", out _));

        var message = await buyerHub.EventAsync("ReceiveMessage");
        Assert.Equal("Hello buyer", message.GetProperty("content").GetString());
        var notification = await buyerHub.EventAsync("ReceiveNotification");
        Assert.Equal("NewMessage", notification.GetProperty("type").GetString());
        Assert.Equal($"/chat/{conversationId}", notification.GetProperty("link").GetString());
    }

    private async Task<(HttpClient Buyer, HttpClient Seller, Guid ConversationId)> ConversationAsync()
    {
        var seller = _api.ClientFor("seller-1");
        (await seller.PutAsJsonAsync("/me/profile", new { displayName = "Sam Seller" })).EnsureSuccessStatusCode();
        var buyer = _api.ClientFor("buyer-1", AccountRoles.Buyer);
        var response = await buyer.PostAsJsonAsync("/conversations", new { sellerId = "seller-1" });
        response.EnsureSuccessStatusCode();
        return (buyer, seller, (await response.Content.ReadFromJsonAsync<ConversationId>())!.Id);
    }

    private async Task<ChatMessage> SendAsync(Guid conversationId, string senderId, string content)
    {
        using var scope = _api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IChatService>().SendMessageAsync(conversationId, senderId, content);
    }

    public void Dispose() => _api.Dispose();

    private sealed record CountResponse(int Count);
    private sealed record ConversationId(Guid Id);
    private sealed record MessagePage(ChatMessageDto[] Items, Guid? NextBefore);
    private sealed record ChatMessageDto(Guid Id, string Content, DateTime? ReadAt);
}
