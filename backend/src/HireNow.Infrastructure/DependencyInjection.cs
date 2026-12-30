using HireNow.Application.Search;
using HireNow.Infrastructure.Search;
using HireNow.Application.Accounts;
using HireNow.Application.Admin;
using HireNow.Application.Tickets;
using HireNow.Application.Categories;
using HireNow.Application.Listings;
using HireNow.Application.Chat;
using HireNow.Application.Profiles;
using HireNow.Application.PublicServices;
using HireNow.Application.Orders;
using HireNow.Application.Reviews;
using HireNow.Application.Notifications;
using HireNow.Application.Payments;
using HireNow.Application.Users;
using HireNow.Infrastructure.Keycloak;
using HireNow.Infrastructure.Payments;
using HireNow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stripe;

namespace HireNow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<HireNowDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("Default")));
        services.AddHttpClient<IAccountRoleService, KeycloakAccountRoleService>();
        services.AddHttpClient<IUserDirectory, KeycloakUserDirectory>();
        services.AddScoped<IAdminData, AdminData>();
        services.AddScoped<IStatisticsData, StatisticsData>();
        services.AddScoped<ITicketData, TicketData>();
        services.AddScoped<IListingOrders, ListingOrders>();
        services.AddScoped<IListingData, ListingData>();
        services.AddScoped<ISavedListingData, SavedListingData>();
        services.AddScoped<IUserFollowData, UserFollowData>();
        services.AddScoped<IProfileData, ProfileData>();
        services.AddScoped<ICategoryData, CategoryData>();
        services.AddScoped<IPublicServiceData, PublicServiceData>();
        services.AddScoped<IChatData, ChatData>();
        services.AddScoped<IOrderData, OrderData>();
        services.AddScoped<IReviewData, ReviewData>();
        services.AddScoped<INotificationData, NotificationData>();
        services.AddScoped<IPayoutAccountData, PayoutAccountData>();
        // Created on the first call to Stripe, so the API and its order pages work without a Stripe key.
        services.AddSingleton(_ => new Lazy<StripeClient>(() => configuration["Stripe:SecretKey"] is { Length: > 0 } key
            ? new StripeClient(key)
            : throw new InvalidOperationException("Stripe:SecretKey is not configured.")));
        services.AddScoped<IPaymentGateway, StripePaymentGateway>();
        if (configuration["Embeddings:ModelDirectory"] is { Length: > 0 } directory)
        {
            services.AddSingleton<IEmbeddingGenerator>(_ => new MiniLmGenerator(directory));
            services.AddScoped(sp => new Lazy<IEmbeddingGenerator>(() => sp.GetRequiredService<IEmbeddingGenerator>()));
            services.AddScoped<ListingEmbeddingIndexer>();
            services.AddHostedService<EmbeddingWorker>();
        }
        return services;
    }
}
