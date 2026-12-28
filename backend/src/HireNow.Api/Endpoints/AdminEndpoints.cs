using System.Security.Claims;
using HireNow.Application.Admin;
using HireNow.Domain;

namespace HireNow.Api.Endpoints;

/// <summary>The admin area (HN-30): users, services and the audit log. Admins only.</summary>
internal static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/admin").RequireAuthorization(AccountRoles.Admin);

        admin.MapGet("/users", GetUsers);
        admin.MapPost("/users/{userId}/suspend", SuspendUser);
        admin.MapPost("/users/{userId}/reactivate", ReactivateUser);

        admin.MapGet("/services", GetServices);
        admin.MapPost("/services/{id:int}/hide", HideService);
        admin.MapPost("/services/{id:int}/restore", RestoreService);

        admin.MapGet("/audit-log", GetAuditLog);

        admin.MapGet("/statistics", GetStatistics);
    }

    private static async Task<IResult> GetStatistics(int? days, StatisticsService statistics, CancellationToken cancellationToken)
    {
        var period = days ?? 30;
        if (!StatisticsService.AllowedDays.Contains(period))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["days"] = ["Choose 7, 30 or 90 days."] });
        }

        return TypedResults.Ok(await statistics.GetAsync(period, DateTime.UtcNow, cancellationToken));
    }

    private static async Task<IResult> GetUsers(string? search, int? page, int? pageSize, AdminService admin,
                                                CancellationToken cancellationToken) =>
        TypedResults.Ok(await admin.GetUsersAsync(search, page, pageSize, cancellationToken));

    private static async Task<IResult> SuspendUser(string userId, SuspendUserRequest? request, ClaimsPrincipal user, AdminService admin,
                                                   CancellationToken cancellationToken) =>
        ToResult(await admin.SuspendUserAsync(userId, request?.Reason, ActorOf(user), cancellationToken));

    private static async Task<IResult> ReactivateUser(string userId, ClaimsPrincipal user, AdminService admin,
                                                      CancellationToken cancellationToken) =>
        ToResult(await admin.ReactivateUserAsync(userId, ActorOf(user), cancellationToken));

    private static async Task<IResult> GetServices(string? search, string? status, int? page, int? pageSize, AdminService admin,
                                                   CancellationToken cancellationToken)
    {
        var filter = AdminServiceFilter.All;
        if (!string.IsNullOrWhiteSpace(status)
            && !(Enum.TryParse(status.Trim(), ignoreCase: true, out filter) && Enum.IsDefined(filter) && !int.TryParse(status, out _)))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["status"] = ["Choose Draft, Published, Unpublished or Hidden."],
            });
        }

        return TypedResults.Ok(await admin.GetServicesAsync(search, filter, page, pageSize, cancellationToken));
    }

    private static async Task<IResult> HideService(int id, HideServiceRequest request, ClaimsPrincipal user, AdminService admin,
                                                   CancellationToken cancellationToken) =>
        ToResult(await admin.HideServiceAsync(id, request.Reason, ActorOf(user), cancellationToken));

    private static async Task<IResult> RestoreService(int id, ClaimsPrincipal user, AdminService admin, CancellationToken cancellationToken) =>
        ToResult(await admin.RestoreServiceAsync(id, ActorOf(user), cancellationToken));

    private static async Task<IResult> GetAuditLog(int? page, int? pageSize, AdminService admin, CancellationToken cancellationToken)
    {
        var log = await admin.GetAuditLogAsync(page, pageSize, cancellationToken);
        return TypedResults.Ok(new Paged<AuditEntryResponse>(
            log.Items.Select(entry => new AuditEntryResponse(
                entry.Id, entry.AdminUserId, entry.AdminName, entry.Action, entry.TargetType, entry.TargetId, entry.Reason, entry.CreatedAt)).ToArray(),
            log.Total, log.Page, log.PageSize));
    }

    private static AdminActor ActorOf(ClaimsPrincipal user)
    {
        var id = user.FindFirstValue("sub")!;
        return new(id, user.FindFirstValue("name") ?? user.FindFirstValue("preferred_username") ?? id);
    }

    private static IResult ToResult(AdminOutcome outcome) => outcome.Kind switch
    {
        AdminOutcomeKind.Success => TypedResults.NoContent(),
        AdminOutcomeKind.NotFound => TypedResults.NotFound(),
        AdminOutcomeKind.Validation => TypedResults.ValidationProblem(outcome.Errors!),
        AdminOutcomeKind.Conflict => TypedResults.Problem(detail: outcome.Detail, statusCode: StatusCodes.Status409Conflict),
        _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
    };
}

internal sealed record SuspendUserRequest(string? Reason);
internal sealed record HideServiceRequest(string? Reason);
internal sealed record AuditEntryResponse(
    long Id, string AdminUserId, string AdminName, string Action, string TargetType, string TargetId, string? Reason, DateTime CreatedAt);
