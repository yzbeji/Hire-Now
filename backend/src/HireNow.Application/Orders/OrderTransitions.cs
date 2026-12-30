using HireNow.Domain.Enums;

namespace HireNow.Application.Orders;

public static class OrderTransitions
{
    public static bool IsAllowed(OrderStatus current, OrderStatus next)
    {
        if (current == OrderStatus.Requested)
        {
            return next is OrderStatus.Accepted or OrderStatus.Declined or OrderStatus.Cancelled;
        }

        if (current == OrderStatus.Accepted)
        {
            return next is OrderStatus.Cancelled or OrderStatus.Paid;
        }

        if (current == OrderStatus.Paid)
        {
            return next is OrderStatus.Cancelled or OrderStatus.Delivered;
        }

        return current == OrderStatus.Delivered && next == OrderStatus.Completed;
    }
}
