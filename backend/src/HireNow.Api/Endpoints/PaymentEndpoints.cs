using System.Security.Claims;
using HireNow.Application.Orders;
using HireNow.Application.Payments;
using HireNow.Domain;

namespace HireNow.Api.Endpoints;

internal static class PaymentEndpoints
{
    public const string WebhookPath = "/webhooks/stripe";

    public static void MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        var payouts = app.MapGroup("/me/payouts").RequireAuthorization(AccountRoles.Seller);
        payouts.MapGet("/", GetPayoutStatus);
        payouts.MapPost("/onboarding-link", StartOnboarding);

        app.MapPost("/me/orders/{orderId:int}/checkout", StartCheckout).RequireAuthorization(AccountRoles.Buyer);

        // Stripe authenticates with the signature header, not a token.
        app.MapPost(WebhookPath, HandleStripeWebhook).AllowAnonymous();
    }

    private static async Task<IResult> GetPayoutStatus(ClaimsPrincipal user, PaymentService payments,
                                                       CancellationToken cancellationToken)
    {
        var status = await payments.GetPayoutStatusAsync(user.FindFirstValue("sub")!, cancellationToken);
        return TypedResults.Ok(new PayoutStatusResponse(status));
    }

    private static async Task<IResult> StartOnboarding(ClaimsPrincipal user, PaymentService payments,
                                                       CancellationToken cancellationToken)
    {
        var email = user.FindFirstValue("email");
        if (string.IsNullOrWhiteSpace(email))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["email"] = ["Add an email address to your account before setting up payouts."],
            });
        }

        var url = await payments.StartOnboardingAsync(user.FindFirstValue("sub")!, email, cancellationToken);
        return TypedResults.Ok(new RedirectResponse(url));
    }

    private static async Task<IResult> StartCheckout(int orderId, ClaimsPrincipal user, PaymentService payments,
                                                     CancellationToken cancellationToken)
    {
        var outcome = await payments.StartCheckoutAsync(orderId, user.FindFirstValue("sub")!, cancellationToken);
        return outcome.Kind switch
        {
            OrderOutcomeKind.Success => TypedResults.Ok(new RedirectResponse(outcome.Url!)),
            OrderOutcomeKind.NotFound => TypedResults.NotFound(),
            OrderOutcomeKind.Forbidden => TypedResults.Forbid(),
            _ => TypedResults.Problem(title: "order-conflict", detail: outcome.Detail,
                                      statusCode: StatusCodes.Status409Conflict),
        };
    }

    private static async Task<IResult> HandleStripeWebhook(HttpRequest request, IPaymentGateway gateway,
                                                           PaymentService payments, ILoggerFactory loggers,
                                                           CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(request.Body);
        var payload = await reader.ReadToEndAsync(cancellationToken);
        if (!gateway.TryParseWebhook(payload, request.Headers["Stripe-Signature"], out var paymentEvent))
        {
            return TypedResults.BadRequest();
        }

        if (paymentEvent is null)
        {
            return TypedResults.Ok();
        }

        var outcome = await payments.HandleAsync(paymentEvent, cancellationToken);
        if (outcome.Kind == WebhookOutcomeKind.NeedsAttention)
        {
            // Retrying won't fix it, so acknowledge the event and leave it to a person.
            loggers.CreateLogger(typeof(PaymentEndpoints)).LogWarning("Stripe payment needs attention: {Detail}", outcome.Detail);
        }

        // Any status other than 2xx makes Stripe retry later.
        return outcome.Kind == WebhookOutcomeKind.Retry ? TypedResults.Conflict() : TypedResults.Ok();
    }
}

internal sealed record PayoutStatusResponse(string Status);
internal sealed record RedirectResponse(string Url);
