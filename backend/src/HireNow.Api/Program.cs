using HireNow.Api.Endpoints;
using HireNow.Api.Hubs;
using HireNow.Application.Admin;
using HireNow.Application.Tickets;
using HireNow.Application.Categories;
using HireNow.Application.Chat;
using HireNow.Application.Listings;
using HireNow.Application.Profiles;
using HireNow.Application.PublicServices;
using HireNow.Application.Orders;
using HireNow.Application.Reviews;
using HireNow.Application.Notifications;
using HireNow.Application.Payments;
using HireNow.Application.Users;
using HireNow.Domain;
using HireNow.Infrastructure;
using HireNow.Infrastructure.Development;
using HireNow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.OpenApi;
using System.Security.Claims;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["KeycloakBearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Paste the access token from the development /dev/me page.",
        };
        return Task.CompletedTask;
    });

    options.AddOperationTransformer((operation, context, _) =>
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<IAuthorizeData>().Any() && !metadata.OfType<IAllowAnonymous>().Any())
        {
            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("KeycloakBearer", context.Document)] = [],
            });
        }
        return Task.CompletedTask;
    });
});
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<ListingService>();
builder.Services.AddScoped<SavedListingService>();
builder.Services.AddScoped<UserFollowService>();
builder.Services.AddScoped<ProfileService>();
builder.Services.AddScoped<CategoryService>();
builder.Services.AddScoped<PublicServiceService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<ReviewService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<DeliveryService>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddScoped<StatisticsService>();
builder.Services.AddScoped<TicketService>();
var platformFeePercent = builder.Configuration.GetValue("Payments:PlatformFeePercent", 10m);
if (platformFeePercent is < 0 or > 100)
{
    throw new InvalidOperationException("Payments:PlatformFeePercent must be between 0 and 100.");
}
builder.Services.AddSingleton(new PaymentSettings(builder.Configuration["Frontend:BaseUrl"], platformFeePercent));
builder.Services.AddScoped<IChatService, ChatService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<INotificationDelivery, NotificationDelivery>();
builder.Services.AddSignalR();
builder.Services.AddSingleton<IUserIdProvider, KeycloakUserIdProvider>();
builder.Services.AddSingleton<ChatActivity>();
builder.Services.AddSingleton<IChatActivity>(services => services.GetRequiredService<ChatActivity>());
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddHostedService<DevelopmentDataSeeder>();
}
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

var keycloakAuthority = builder.Configuration["Keycloak:Authority"]
    ?? throw new InvalidOperationException("Keycloak:Authority is not configured.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.Authority = keycloakAuthority;
    options.Audience = "hirenow-api";
    options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
    options.MapInboundClaims = false;
    options.TokenValidationParameters.NameClaimType = "preferred_username";
    options.TokenValidationParameters.RoleClaimType = "roles";
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            // Browser WebSocket and SSE clients send JWTs in the query string.
            if (context.HttpContext.Request.Path.StartsWithSegments(ChatHub.Path)
                && context.Request.Query.TryGetValue("access_token", out var token))
            {
                context.Token = token;
            }

            return Task.CompletedTask;
        },
        // A suspended user's token is still valid until it expires, so the API refuses it straight away (HN-30).
        OnTokenValidated = async context =>
        {
            var userId = context.Principal?.FindFirstValue("sub");
            var admin = context.HttpContext.RequestServices.GetRequiredService<IAdminData>();
            if (userId is not null && await admin.IsSuspendedAsync(userId, context.HttpContext.RequestAborted))
            {
                context.Fail("This account is suspended.");
            }
        },
    };
});

var authorization = builder.Services.AddAuthorizationBuilder();
foreach (var role in AccountRoles.All)
{
    authorization.AddPolicy(role, policy => policy.RequireRole(role));
}

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "HireNow API"));

    app.Services.MigrateDatabase();
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapChatEndpoints();
app.MapNotificationEndpoints();
app.MapHub<ChatHub>(ChatHub.Path, options => options.CloseOnAuthenticationExpiration = true)
    .RequireAuthorization(policy => policy.RequireClaim("sub"));

app.MapHealthEndpoints();
app.MapAccountEndpoints();
app.MapProfileEndpoints();
app.MapCategoryEndpoints();
app.MapListingEndpoints();
app.MapSavedListingEndpoints();
app.MapUserFollowEndpoints();
app.MapPublicServiceEndpoints();
app.MapOrderEndpoints();
app.MapReviewEndpoints();
app.MapPaymentEndpoints();
app.MapDeliveryEndpoints();
app.MapAdminEndpoints();
app.MapTicketEndpoints();

app.Run();
