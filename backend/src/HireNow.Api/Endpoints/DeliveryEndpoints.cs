using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using HireNow.Application.Orders;
using HireNow.Domain;
using Microsoft.AspNetCore.Mvc;

namespace HireNow.Api.Endpoints;

/// <summary>HN-22: proof of delivery, approval, and the daily auto-complete job.</summary>
internal static class DeliveryEndpoints
{
    public const string AutoCompletePath = "/jobs/auto-complete-orders";

    // The 20 MB proof plus the message, link and multipart overhead. Larger requests are refused before they are read.
    private const long MaxDeliveryRequestBytes = OrderDelivery.MaxFileBytes + 1024 * 1024;
    public const string JobKeyHeader = "X-Job-Key";

    public static void MapDeliveryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/seller/orders/{orderId:int}/deliver", Deliver)
            .RequireAuthorization(AccountRoles.Seller)
            .WithMetadata(new RequestSizeLimitAttribute(MaxDeliveryRequestBytes),
                new RequestFormLimitsAttribute { MultipartBodyLengthLimit = MaxDeliveryRequestBytes })
            // The API takes bearer tokens only, never cookies, so there is no cross-site form to protect against.
            .DisableAntiforgery();

        app.MapPost("/me/orders/{orderId:int}/approve", Approve).RequireAuthorization(AccountRoles.Buyer);

        app.MapGet("/me/orders/{orderId:int}/delivery/file", DownloadProof)
            .RequireAuthorization(policy => policy.RequireClaim("sub"));

        // Cloud Scheduler calls this once a day with the shared key from Secret Manager.
        app.MapPost(AutoCompletePath, AutoComplete).AllowAnonymous();
    }

    private static async Task<IResult> Deliver(int orderId, [FromForm] string? message, [FromForm] string? link,
                                               IFormFile? file, ClaimsPrincipal user, DeliveryService deliveries,
                                               CancellationToken cancellationToken)
    {
        // The request size limit above stops anything much bigger; this gives a clear message for 20 to 21 MB.
        if (file?.Length > OrderDelivery.MaxFileBytes)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["file"] = ["The file must be 20 MB or smaller."],
            });
        }

        ProofFile? proof = null;
        if (file is not null)
        {
            var content = new byte[file.Length];
            await using (var stream = file.OpenReadStream())
            {
                await stream.ReadExactlyAsync(content, cancellationToken);
            }

            var name = Path.GetFileName(file.FileName);
            proof = new ProofFile(
                string.IsNullOrWhiteSpace(name) ? "proof" : name[..Math.Min(name.Length, 255)],
                string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType,
                content);
        }

        var outcome = await deliveries.DeliverAsync(orderId, user.FindFirstValue("sub")!,
            new DeliverInput(message, link, proof), cancellationToken);
        return outcome.Kind == OrderOutcomeKind.Success ? TypedResults.NoContent() : ToResult(outcome);
    }

    private static async Task<IResult> Approve(int orderId, ClaimsPrincipal user, DeliveryService deliveries,
                                               ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        var outcome = await deliveries.ApproveAsync(orderId, user.FindFirstValue("sub")!, cancellationToken);
        if (outcome.Payout is { Paid: false } payout)
        {
            loggers.CreateLogger(typeof(DeliveryEndpoints)).LogWarning("Seller payout pending: {Error}", payout.Error);
        }

        return outcome.Order.Kind == OrderOutcomeKind.Success ? TypedResults.NoContent() : ToResult(outcome.Order);
    }

    private static async Task<IResult> DownloadProof(int orderId, ClaimsPrincipal user, DeliveryService deliveries,
                                                     HttpContext context, CancellationToken cancellationToken)
    {
        var file = await deliveries.GetProofFileAsync(orderId, user.FindFirstValue("sub")!, cancellationToken);
        if (file is null)
        {
            return TypedResults.NotFound();
        }

        // Always a download, never shown inline, so an uploaded HTML or SVG file can't run in the API's origin.
        context.Response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.File(file.Content, "application/octet-stream", file.FileName);
    }

    private static async Task<IResult> AutoComplete(HttpRequest request, IConfiguration configuration,
                                                    DeliveryService deliveries, ILoggerFactory loggers,
                                                    CancellationToken cancellationToken)
    {
        if (!HasJobKey(request, configuration["Jobs:Key"]))
        {
            return TypedResults.Unauthorized();
        }

        var outcome = await deliveries.AutoCompleteAsync(DateTime.UtcNow, cancellationToken);
        var logger = loggers.CreateLogger(typeof(DeliveryEndpoints));
        foreach (var error in outcome.Errors)
        {
            logger.LogWarning("Seller payout pending: {Error}", error);
        }

        return TypedResults.Ok(new AutoCompleteResponse(outcome.Completed, outcome.Paid, outcome.Errors.Count));
    }

    private static bool HasJobKey(HttpRequest request, string? expected)
    {
        // With no key configured the job is switched off, rather than open to anyone.
        if (string.IsNullOrEmpty(expected))
        {
            return false;
        }

        var given = Encoding.UTF8.GetBytes(request.Headers[JobKeyHeader].ToString());
        return CryptographicOperations.FixedTimeEquals(given, Encoding.UTF8.GetBytes(expected));
    }

    private static IResult ToResult(OrderOutcome outcome) => outcome.Kind switch
    {
        OrderOutcomeKind.NotFound => TypedResults.NotFound(),
        OrderOutcomeKind.Forbidden => TypedResults.Forbid(),
        OrderOutcomeKind.Validation => TypedResults.ValidationProblem(outcome.Errors!),
        _ => TypedResults.Problem(title: "order-conflict", detail: outcome.Detail,
                                  statusCode: StatusCodes.Status409Conflict),
    };
}

internal sealed record AutoCompleteResponse(int Completed, int Paid, int PayoutsPending);
