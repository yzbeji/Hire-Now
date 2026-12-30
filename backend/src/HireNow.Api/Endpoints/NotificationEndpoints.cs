using System.Security.Claims;
using HireNow.Application.Notifications;
using HireNow.Domain;

namespace HireNow.Api.Endpoints;

internal static class NotificationEndpoints
{
    public static void MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/notifications").RequireAuthorization(policy => policy.RequireClaim("sub"));
        group.MapGet("/", async (ClaimsPrincipal user, NotificationService notifications, CancellationToken cancellationToken,
            int limit = 30, long? before = null) =>
        {
            var items = await notifications.GetAsync(user.FindFirstValue("sub")!, limit, before, cancellationToken);
            return Results.Ok(items.Select(NotificationResponse.From));
        });
        group.MapGet("/unread-count", async (ClaimsPrincipal user, NotificationService notifications, CancellationToken cancellationToken) =>
            Results.Ok(new { count = await notifications.CountUnreadAsync(user.FindFirstValue("sub")!, cancellationToken) }));
        group.MapPost("/{id:long}/read", async (long id, ClaimsPrincipal user, NotificationService notifications, CancellationToken cancellationToken) =>
            await notifications.MarkReadAsync(id, user.FindFirstValue("sub")!, cancellationToken) ? Results.NoContent() : Results.NotFound());
        group.MapPost("/read-all", async (ReadAllNotificationsRequest request, ClaimsPrincipal user,
            NotificationService notifications, CancellationToken cancellationToken) =>
        {
            await notifications.MarkAllReadAsync(user.FindFirstValue("sub")!, request.ThroughId, cancellationToken);
            return Results.NoContent();
        });
    }
}

internal sealed record ReadAllNotificationsRequest(long ThroughId);

public sealed record NotificationResponse(long Id, string Type, string Title, string Body, string Link,
    Guid? ConversationId, int? OrderId, DateTime CreatedAt, DateTime? ReadAt)
{
    public static NotificationResponse From(Notification notification) => new(notification.Id, notification.Type,
        notification.Title, notification.Body,
        notification.ConversationId.HasValue ? $"/chat/{notification.ConversationId}" : $"/orders/{notification.OrderId}",
        notification.ConversationId, notification.OrderId,
        DateTime.SpecifyKind(notification.CreatedAt, DateTimeKind.Utc),
        notification.ReadAt.HasValue ? DateTime.SpecifyKind(notification.ReadAt.Value, DateTimeKind.Utc) : null);
}
