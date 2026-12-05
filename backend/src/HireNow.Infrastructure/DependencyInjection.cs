using HireNow.Application.Accounts;
using HireNow.Application.Categories;
using HireNow.Application.Listings;
using HireNow.Application.Chat;
using HireNow.Application.Profiles;
using HireNow.Application.PublicServices;
using HireNow.Application.Orders;
using HireNow.Application.Notifications;
using HireNow.Application.Payments;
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
        services.AddScoped<IListingOrders, ListingOrders>();
        services.AddScoped<IListingData, ListingData>();
        services.AddScoped<IProfileData, ProfileData>();
        services.AddScoped<ICategoryData, CategoryData>();
        services.AddScoped<IPublicServiceData, PublicServiceData>();
        services.AddScoped<IChatData, ChatData>();
        services.AddScoped<IOrderData, OrderData>();
        services.AddScoped<INotificationData, NotificationData>();
        services.AddScoped<IPayoutAccountData, PayoutAccountData>();
        // Resolved on first payment call, so the API still starts without a Stripe key.
        services.AddSingleton(_ => configuration["Stripe:SecretKey"] is { Length: > 0 } key
            ? new StripeClient(key)
            : throw new InvalidOperationException("Stripe:SecretKey is not configured."));
        services.AddScoped<IPaymentGateway, StripePaymentGateway>();
        return services;
    }
}
