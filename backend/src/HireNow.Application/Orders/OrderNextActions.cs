using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Application.Orders;

public static class OrderNextActions
{
    public static string? For(Order order, string userId, bool canReview)
    {
        if (canReview)
        {
            return "LeaveReview";
        }

        if (order.SellerId == userId)
        {
            return order.Status switch
            {
                OrderStatus.Requested => "AcceptOrDecline",
                OrderStatus.Paid => "Deliver",
                _ => null,
            };
        }

        if (order.BuyerId == userId)
        {
            return order.Status switch
            {
                OrderStatus.Requested => "Withdraw",
                OrderStatus.Accepted => "PayNow",
                OrderStatus.Delivered => "ApproveDelivery",
                _ => null,
            };
        }

        return null;
    }

    public static bool CanWithdraw(Order order, string userId) =>
        order.BuyerId == userId
        && OrderTransitions.IsAllowed(order.Status, OrderStatus.Cancelled)
        && order.Status is OrderStatus.Requested or OrderStatus.Accepted;
}
