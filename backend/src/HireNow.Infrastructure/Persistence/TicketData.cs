using HireNow.Application.Tickets;
using HireNow.Domain;
using HireNow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Persistence;

internal sealed class TicketData(HireNowDbContext db) : ITicketData
{
    public void Add(SupportTicket ticket) => db.SupportTickets.Add(ticket);

    public Task<SupportTicket?> FindAsync(int id, CancellationToken cancellationToken) =>
        db.SupportTickets
            .Include(ticket => ticket.Replies.OrderBy(reply => reply.CreatedAt).ThenBy(reply => reply.Id))
            .SingleOrDefaultAsync(ticket => ticket.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SupportTicket>> GetByUserAsync(string userId, CancellationToken cancellationToken) =>
        await db.SupportTickets
            .AsNoTracking()
            .Include(ticket => ticket.Replies.OrderBy(reply => reply.CreatedAt).ThenBy(reply => reply.Id))
            .Where(ticket => ticket.UserId == userId)
            .OrderByDescending(ticket => ticket.CreatedAt)
            .ThenByDescending(ticket => ticket.Id)
            .ToListAsync(cancellationToken);

    public async Task<(IReadOnlyList<SupportTicket> Tickets, int Total)> SearchAsync(
        TicketStatus? status, TicketType? type, int skip, int take, CancellationToken cancellationToken)
    {
        var tickets = db.SupportTickets.AsNoTracking();
        if (status is { } wantedStatus)
        {
            tickets = tickets.Where(ticket => ticket.Status == wantedStatus);
        }

        if (type is { } wantedType)
        {
            tickets = tickets.Where(ticket => ticket.Type == wantedType);
        }

        var total = await tickets.CountAsync(cancellationToken);
        var page = await tickets
            .OrderByDescending(ticket => ticket.CreatedAt)
            .ThenByDescending(ticket => ticket.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
        return (page, total);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
