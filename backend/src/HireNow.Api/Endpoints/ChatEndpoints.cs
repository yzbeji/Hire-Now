using System.Security.Claims;
using HireNow.Application.Chat;
using HireNow.Domain;

namespace HireNow.Api.Endpoints;

internal static class ChatEndpoints
{
    public static void MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/conversations").RequireAuthorization(policy => policy.RequireClaim("sub"));

        group.MapPost("/", StartConversation).RequireAuthorization(AccountRoles.Buyer);
        group.MapGet("/", GetConversations);
        group.MapGet("/{conversationId:guid}/messages", GetMessages);
        group.MapPost("/{conversationId:guid}/read", MarkRead);
    }

    private static async Task<IResult> StartConversation(StartConversationRequest request, ClaimsPrincipal user,
                                                         IChatService chat, CancellationToken cancellationToken)
    {
        try
        {
            var conversation = await chat.StartConversationAsync(user.FindFirstValue("sub")!,
                                                                 request.SellerId,
                                                                 cancellationToken);

            return Results.Ok(new ConversationResponse(conversation.Id, conversation.BuyerId, conversation.SellerId));
        }
        catch (ArgumentException exception)
        {
            return Results.BadRequest(exception.Message);
        }
    }

    private static async Task<IResult> GetConversations(ClaimsPrincipal user, IChatService chat, CancellationToken cancellationToken)
    {
        var conversations = await chat.GetConversationsAsync(user.FindFirstValue("sub")!, cancellationToken);

        return Results.Ok(conversations);
    }

    private static async Task<IResult> GetMessages(Guid conversationId, ClaimsPrincipal user,
                                                   IChatService chat, CancellationToken cancellationToken,
                                                   Guid? before = null, int limit = 30)
    {
        try
        {
            var messages = await chat.GetMessagesAsync(conversationId, user.FindFirstValue("sub")!, before, limit, cancellationToken);

            return Results.Ok(new { items = messages.Items.Select(ChatMessageResponse.From), messages.NextBefore });
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound();
        }
    }

    private static async Task<IResult> MarkRead(Guid conversationId, ReadConversationRequest request, ClaimsPrincipal user,
                                                IChatService chat, CancellationToken cancellationToken)
    {
        try
        {
            await chat.MarkReadAsync(conversationId, user.FindFirstValue("sub")!, request.ThroughMessageId, cancellationToken);
            return Results.NoContent();
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound();
        }
    }
}

internal sealed record ReadConversationRequest(Guid ThroughMessageId);
internal sealed record StartConversationRequest(string SellerId);
internal sealed record ConversationResponse(Guid Id, string BuyerId, string SellerId, string? ParticipantName = null);

public sealed record ChatMessageResponse(Guid Id, Guid ConversationId, string SenderId, string Content, DateTime SentAt, DateTime? ReadAt)
{
    public static ChatMessageResponse From(ChatMessage message)
    {
        return new(message.Id, message.ConversationId,
                   message.SenderId, message.Content,
                   DateTime.SpecifyKind(message.SentAt, DateTimeKind.Utc),
                   message.ReadAt.HasValue ? DateTime.SpecifyKind(message.ReadAt.Value, DateTimeKind.Utc) : null);
    }
}
