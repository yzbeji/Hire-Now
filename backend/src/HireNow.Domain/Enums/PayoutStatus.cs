namespace HireNow.Domain.Enums;

/// <summary>A seller without a <see cref="PayoutAccount"/> is "NotConnected".</summary>
public enum PayoutStatus
{
    Pending = 0,
    Active = 1,
}
