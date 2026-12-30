using HireNow.Domain;
using HireNow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HireNow.Infrastructure.Persistence;

public class HireNowDbContext(DbContextOptions<HireNowDbContext> options) : DbContext(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Profile> Profiles => Set<Profile>();
    public DbSet<ListingEmbedding> ListingEmbeddings => Set<ListingEmbedding>();
    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderStatusHistory> OrderStatusHistory => Set<OrderStatusHistory>();
    public DbSet<PayoutAccount> PayoutAccounts => Set<PayoutAccount>();
    public DbSet<OrderDelivery> OrderDeliveries => Set<OrderDelivery>();
    public DbSet<UserSuspension> UserSuspensions => Set<UserSuspension>();
    public DbSet<AdminAuditEntry> AdminAuditEntries => Set<AdminAuditEntry>();
    public DbSet<SupportTicket> SupportTickets => Set<SupportTicket>();
    public DbSet<TicketReply> TicketReplies => Set<TicketReply>();
    public DbSet<SavedListing> SavedListings => Set<SavedListing>();
    public DbSet<UserFollow> UserFollows => Set<UserFollow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var category = modelBuilder.Entity<Category>();
        category.Property(c => c.Name).HasMaxLength(100);
        category.HasIndex(c => c.Name).IsUnique();
        category.HasData(
            new Category { Id = 1, Name = "Other" },
            new Category { Id = 2, Name = "Programming" },
            new Category { Id = 3, Name = "Graphic Design" },
            new Category { Id = 4, Name = "Consulting" },
            new Category { Id = 5, Name = "Tutoring" },
            new Category { Id = 6, Name = "Photography" },
            new Category { Id = 7, Name = "Home Repairs" });

        modelBuilder.Entity<ChatMessage>(entity =>
        {
            entity.HasIndex(message => new { message.ConversationId, message.SentAt, message.Id });
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.Property(notification => notification.RecipientUserId).HasMaxLength(200).IsRequired();
            entity.Property(notification => notification.Type).HasMaxLength(50).IsRequired();
            entity.Property(notification => notification.Title).HasMaxLength(200).IsRequired();
            entity.Property(notification => notification.Body).HasMaxLength(200).IsRequired();
            entity.HasIndex(notification => new { notification.RecipientUserId, notification.ReadAt, notification.Id });
            entity.HasOne(notification => notification.Order).WithMany()
                .HasForeignKey(notification => notification.OrderId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(notification => notification.Message).WithMany()
                .HasForeignKey(notification => notification.MessageId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Profile>(entity =>
        {
            entity.Property(p => p.DisplayName).HasMaxLength(200);
            entity.Property(p => p.Bio).HasMaxLength(1000);
            entity.Property(p => p.Location).HasMaxLength(200);
            entity.Property(p => p.ProfilePhoto).HasMaxLength(2048);
            entity.Property(p => p.UserId).HasColumnName("UserId");
        });

        modelBuilder.Entity<Listing>(entity =>
        {
            entity.Property(l => l.Title).HasMaxLength(100);
            entity.Property(l => l.Description).HasMaxLength(5000);
            entity.Property(l => l.UserId).IsRequired();
            entity.Property(l => l.HiddenReason).HasMaxLength(500);
        });

        modelBuilder.Entity<UserSuspension>(entity =>
        {
            entity.HasKey(suspension => suspension.UserId);
            entity.Property(suspension => suspension.UserId).HasMaxLength(450);
            entity.Property(suspension => suspension.Reason).HasMaxLength(500);
            entity.Property(suspension => suspension.SuspendedBy).HasMaxLength(450).IsRequired();
        });

        modelBuilder.Entity<AdminAuditEntry>(entity =>
        {
            entity.Property(entry => entry.AdminUserId).HasMaxLength(450).IsRequired();
            entity.Property(entry => entry.AdminName).HasMaxLength(200).IsRequired();
            entity.Property(entry => entry.Action).HasMaxLength(50).IsRequired();
            entity.Property(entry => entry.TargetType).HasMaxLength(50).IsRequired();
            entity.Property(entry => entry.TargetId).HasMaxLength(450).IsRequired();
            entity.Property(entry => entry.Reason).HasMaxLength(500);
            entity.HasIndex(entry => entry.CreatedAt);
        });

        modelBuilder.Entity<SupportTicket>(entity =>
        {
            entity.Property(ticket => ticket.UserId).HasMaxLength(450).IsRequired();
            entity.Property(ticket => ticket.Subject).HasMaxLength(SupportTicket.MaxSubjectLength).IsRequired();
            entity.Property(ticket => ticket.Description).HasMaxLength(SupportTicket.MaxDescriptionLength).IsRequired();
            entity.Property(ticket => ticket.ReportedUserId).HasMaxLength(450);
            entity.Property(ticket => ticket.Type).HasConversion<int>();
            entity.Property(ticket => ticket.Status).HasConversion<int>();
            entity.HasIndex(ticket => new { ticket.UserId, ticket.CreatedAt });
            entity.HasIndex(ticket => new { ticket.Status, ticket.Type, ticket.CreatedAt });
            // An order with tickets about it can't be deleted; orders aren't deleted anyway.
            entity.HasOne(ticket => ticket.Order).WithMany()
                .HasForeignKey(ticket => ticket.OrderId).OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(ticket => ticket.Replies).WithOne()
                .HasForeignKey(reply => reply.TicketId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TicketReply>(entity =>
        {
            entity.Property(reply => reply.AuthorId).HasMaxLength(450).IsRequired();
            entity.Property(reply => reply.AuthorName).HasMaxLength(200).IsRequired();
            entity.Property(reply => reply.Message).HasMaxLength(TicketReply.MaxMessageLength).IsRequired();
        });

        modelBuilder.Entity<ListingEmbedding>(entity =>
        {
            entity.HasKey(e => new { e.ListingId, e.ModelVersion });
            entity.Property(e => e.ModelVersion).HasMaxLength(100).IsUnicode(false);
            entity.Property(e => e.ContentHash).HasMaxLength(64).IsUnicode(false).IsConcurrencyToken();
            entity.HasOne<Listing>().WithMany().HasForeignKey(e => e.ListingId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.Property(order => order.BuyerId).IsRequired();
            entity.Property(order => order.SellerId).IsRequired();
            entity.Property(order => order.Requirements).HasMaxLength(2000).IsRequired();
            entity.Property(order => order.Budget).HasPrecision(18, 2);
            entity.Property(order => order.Status).HasConversion<int>().IsConcurrencyToken();
            entity.Property(order => order.DeclineReason).HasMaxLength(2000);
            // Two checkouts started at once must not both stay payable.
            entity.Property(order => order.StripeCheckoutSessionId).IsConcurrencyToken();
            entity.HasIndex(order => new { order.ListingId, order.BuyerId, order.Status });
            entity.HasOne(order => order.Listing)
                .WithMany()
                .HasForeignKey(order => order.ListingId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Review>(entity =>
        {
            // Each order allows one service review and one client review.
            entity.HasKey(review => new { review.OrderId, review.IsClientReview });
            entity.Property(review => review.Comment).HasMaxLength(1000).IsRequired();
            entity.ToTable(table => table.HasCheckConstraint("CK_Reviews_Stars", "[Stars] BETWEEN 1 AND 5"));
            entity.HasOne(review => review.Order).WithMany()
                .HasForeignKey(review => review.OrderId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OrderStatusHistory>(entity =>
        {
            entity.Property(history => history.ChangedBy).IsRequired();
            entity.HasIndex(history => new { history.OrderId, history.ChangedAt });
            entity.HasOne(history => history.Order).WithMany()
                .HasForeignKey(history => history.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderDelivery>(entity =>
        {
            entity.Property(delivery => delivery.Message).HasMaxLength(2000).IsRequired();
            entity.Property(delivery => delivery.Link).HasMaxLength(2048);
            entity.Property(delivery => delivery.FileName).HasMaxLength(255);
            entity.Property(delivery => delivery.FileContentType).HasMaxLength(255);
            // An order is delivered once.
            entity.HasIndex(delivery => delivery.OrderId).IsUnique();
            entity.HasIndex(delivery => delivery.DeliveredAt);
            entity.HasOne(delivery => delivery.Order).WithMany()
                .HasForeignKey(delivery => delivery.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PayoutAccount>(entity =>
        {
            entity.Property(account => account.UserId).HasMaxLength(450);
            entity.Property(account => account.StripeAccountId).HasMaxLength(255);
            entity.HasIndex(account => account.UserId).IsUnique();
            entity.HasIndex(account => account.StripeAccountId).IsUnique();
        });

        modelBuilder.Entity<SavedListing>(entity =>
        {
            entity.Property(savedListing => savedListing.UserId).HasMaxLength(450).IsRequired();
            entity.HasIndex(savedListing => new { savedListing.UserId, savedListing.ServiceId }).IsUnique();
            entity.HasOne(savedListing => savedListing.Service)
                .WithMany()
                .HasForeignKey(savedListing => savedListing.ServiceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserFollow>(entity =>
        {
            entity.Property(userFollow => userFollow.FollowerUserId).HasMaxLength(400).IsRequired();
            entity.Property(userFollow => userFollow.FollowedUserId).HasMaxLength(400).IsRequired();
            entity.HasIndex(userFollow => new { userFollow.FollowerUserId, userFollow.FollowedUserId }).IsUnique();
        });
    }
}
