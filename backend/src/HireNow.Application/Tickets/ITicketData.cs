using HireNow.Domain;
using HireNow.Domain.Enums;

namespace HireNow.Application.Tickets;

public interface ITicketData
{
    void Add(SupportTicket ticket);

    /// <summary>The ticket with its replies, oldest reply first.</summary>
    Task<SupportTicket?> FindAsync(int id, CancellationToken cancellationToken);

    /// <summary>The user's own tickets with their replies, newest ticket first.</summary>
    Task<IReadOnlyList<SupportTicket>> GetByUserAsync(string userId, CancellationToken cancellationToken);

    /// <summary>One page of the admin inbox, newest first, without replies.</summary>
    Task<(IReadOnlyList<SupportTicket> Tickets, int Total)> SearchAsync(
        TicketStatus? status, TicketType? type, int skip, int take, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
