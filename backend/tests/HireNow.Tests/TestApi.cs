using System.Net.Http.Headers;
using HireNow.Application.Listings;
using HireNow.Application.Payments;
using HireNow.Domain;
using HireNow.Domain.Enums;
using HireNow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace HireNow.Tests;

/// <summary>The real API with its real JWT setup, a database private to one test, and orders faked.</summary>
public sealed class TestApi : IDisposable
{
    private const string Issuer = "https://keycloak.test/realms/hirenow";
    private static readonly SymmetricSecurityKey SigningKey = new(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

    private readonly WebApplicationFactory<Program> _factory;

    public const string JobKey = "test-jobs-key";

    public FakeListingOrders Orders { get; } = new();
    public IServiceProvider Services => _factory.Services;
    public TestServer Server => _factory.Server;

    public FakePaymentGateway Payments { get; } = new();

    public TestApi()
    {
        var databaseName = Guid.NewGuid().ToString();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Keycloak:Authority", Issuer);
            builder.UseSetting("Frontend:BaseUrl", "http://frontend.test");
            builder.UseSetting("Jobs:Key", JobKey);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IListingOrders>(Orders);
                services.AddSingleton<IPaymentGateway>(Payments);

                // Replace SQL Server with a database private to this test.
                foreach (var descriptor in services.Where(d =>
                    d.ServiceType == typeof(DbContextOptions<HireNowDbContext>) ||
                    d.ServiceType == typeof(IDbContextOptionsConfiguration<HireNowDbContext>)).ToList())
                {
                    services.Remove(descriptor);
                }
                services.AddDbContext<HireNowDbContext>(options => options.UseInMemoryDatabase(databaseName));

                services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
                    configuration.SigningKeys.Add(SigningKey);
                    options.Configuration = configuration;
                });
            });
        });

        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<HireNowDbContext>().Database.EnsureCreated();
    }

    public HttpClient Anonymous() => _factory.CreateClient();

    public HttpClient ClientFor(string userId, string role = AccountRoles.Seller, string? email = null)
    {
        var claims = new Dictionary<string, object> { ["sub"] = userId, ["roles"] = new[] { role } };
        if (email is not null)
        {
            claims["email"] = email;
        }

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = "hirenow-api",
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
            Claims = claims,
        });

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Lets the seller accept requests, as if they had finished Stripe onboarding.</summary>
    public void ActivatePayouts(string userId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HireNowDbContext>();
        db.PayoutAccounts.Add(new PayoutAccount { UserId = userId, StripeAccountId = $"acct_{userId}", Status = PayoutStatus.Active });
        db.SaveChanges();
    }

    public T Query<T>(Func<HireNowDbContext, T> query)
    {
        using var scope = _factory.Services.CreateScope();
        return query(scope.ServiceProvider.GetRequiredService<HireNowDbContext>());
    }

    public async Task<T> WithScope<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = _factory.Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    public void Dispose() => _factory.Dispose();

    public sealed class FakePaymentGateway : IPaymentGateway
    {
        public const string ValidSignature = "valid-signature";

        public HashSet<string> ReadyAccounts { get; } = [];
        public List<CheckoutRequest> Checkouts { get; } = [];
        public HashSet<string> PaidSessions { get; } = [];
        public List<string> ClosedSessions { get; } = [];
        public List<TransferRequest> Transfers { get; } = [];

        /// <summary>Makes every transfer fail, as when Stripe is down or the seller's account is restricted.</summary>
        public bool FailTransfers { get; set; }

        /// <summary>What a correctly signed webhook parses to.</summary>
        public PaymentEvent? NextEvent { get; set; }

        public Task<string> CreatePayoutAccountAsync(string userId, string email, CancellationToken cancellationToken) =>
            Task.FromResult($"acct_{userId}");

        public Task<string> CreateOnboardingLinkAsync(string accountId, string returnUrl, string refreshUrl,
                                                      CancellationToken cancellationToken) =>
            Task.FromResult($"https://connect.stripe.test/{accountId}?return={returnUrl}");

        public Task<bool> CanReceivePayoutsAsync(string accountId, CancellationToken cancellationToken) =>
            Task.FromResult(ReadyAccounts.Contains(accountId));

        // Requests can run in parallel, as in production.
        public Task<CheckoutSession> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken)
        {
            lock (Checkouts)
            {
                Checkouts.Add(request);
                var id = $"cs_{Checkouts.Count}";
                return Task.FromResult(new CheckoutSession(id, $"https://checkout.stripe.test/{id}"));
            }
        }

        public Task<bool> TryCloseCheckoutAsync(string sessionId, CancellationToken cancellationToken)
        {
            lock (ClosedSessions)
            {
                ClosedSessions.Add(sessionId);
                return Task.FromResult(!PaidSessions.Contains(sessionId));
            }
        }

        // Like the real gateway, a second call for the same order returns the first transfer.
        public Task<TransferResult> TransferToSellerAsync(TransferRequest request, CancellationToken cancellationToken)
        {
            lock (Transfers)
            {
                if (FailTransfers)
                {
                    return Task.FromResult(new TransferResult(null, "Stripe is unavailable."));
                }

                if (!Transfers.Any(transfer => transfer.OrderId == request.OrderId))
                {
                    Transfers.Add(request);
                }

                return Task.FromResult(new TransferResult($"tr_{request.OrderId}"));
            }
        }

        public bool TryParseWebhook(string payload, string? signature, out PaymentEvent? paymentEvent)
        {
            paymentEvent = NextEvent;
            return signature == ValidSignature;
        }
    }

    public sealed class FakeListingOrders : IListingOrders
    {
        public HashSet<int> ListingsWithActiveOrders { get; } = [];

        public Task<bool> HasActiveOrdersAsync(int listingId, CancellationToken cancellationToken) =>
            Task.FromResult(ListingsWithActiveOrders.Contains(listingId));
    }
}
