using System.Security.Claims;
using HireNow.Application.Listings;
using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Api.Endpoints;

internal static class SavedListingEndpoints
{
    public static void MapSavedListingEndpoints(this IEndpointRouteBuilder app)
    {
        var savedListings = app.MapGroup("/me/saved-listings")
            .RequireAuthorization(AccountRoles.Buyer);

        savedListings.MapGet("/", GetMine)
            .WithName("GetMySavedListings")
            .WithSummary("List the signed-in buyer's saved services")
            .Produces<SavedListingResponse[]>(StatusCodes.Status200OK);
        savedListings.MapPost("/{serviceId:int}", Create)
            .WithName("SaveListing")
            .WithSummary("Save a published service")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);
        savedListings.MapDelete("/{serviceId:int}", Remove)
            .WithName("RemoveSavedListing")
            .WithSummary("Remove a service from the signed-in buyer's saved list")
            .Produces(StatusCodes.Status204NoContent);
    }

    private static async Task<IResult> GetMine(
        ClaimsPrincipal user,
        SavedListingService savedListings,
        CancellationToken cancellationToken)
    {
        var listings = await savedListings.GetMineAsync(user.FindFirstValue("sub")!, cancellationToken);
        return TypedResults.Ok(listings.Select(ToResponse).ToArray());
    }

    private static async Task<IResult> Create(
        int serviceId,
        ClaimsPrincipal user,
        SavedListingService savedListings,
        CancellationToken cancellationToken)
    {
        var saved = await savedListings.SaveAsync(user.FindFirstValue("sub")!, serviceId, cancellationToken);
        return saved ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static async Task<IResult> Remove(
        int serviceId,
        ClaimsPrincipal user,
        SavedListingService savedListings,
        CancellationToken cancellationToken)
    {
        await savedListings.RemoveAsync(user.FindFirstValue("sub")!, serviceId, cancellationToken);
        return TypedResults.NoContent();
    }

    private static SavedListingResponse ToResponse(SavedListing savedListing) => new(
        savedListing.ServiceId,
        savedListing.Service.Title,
        savedListing.Service.Description,
        savedListing.Service.Category.Name,
        savedListing.Service.MinimumPrice,
        savedListing.Service.MaximumPrice,
        savedListing.Service.Status == ListingStatus.Published && !savedListing.Service.IsHidden);
}

/// <summary>One service in a buyer's saved list.</summary>
internal sealed record SavedListingResponse(
    int Id,
    string Title,
    string Description,
    string Category,
    long MinimumPrice,
    long MaximumPrice,
    bool IsAvailable);
