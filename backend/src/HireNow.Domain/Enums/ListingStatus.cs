namespace HireNow.Domain.Enums;

public enum ListingStatus
{
    Draft = 0,
    Published = 1,
    // Hidden from search after being live. Kept so existing orders still point at it.
    Unpublished = 2,
}
