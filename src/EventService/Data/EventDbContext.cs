using EventService.Entities;
using Microsoft.EntityFrameworkCore;

namespace EventService.Data;

public class EventDbContext(DbContextOptions<EventDbContext> options) : DbContext(options)
{
    public DbSet<Event> Events => Set<Event>();

    public DbSet<TicketCategory> TicketCategories => Set<TicketCategory>();

    public DbSet<Reservation> Reservations => Set<Reservation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Event>(entity =>
        {
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Title)
                .HasMaxLength(200)
                .IsRequired();

            entity.Property(e => e.Venue)
                .HasMaxLength(255)
                .IsRequired();

            entity.Property(e => e.Status)
                .HasConversion<string>()
                .HasMaxLength(20);

            entity.HasIndex(e => e.OrganizerId);

            entity.HasIndex(e => new
            {
                e.Status,
                e.StartAt
            });

            entity.ToTable("Events", table =>
            {
                table.HasCheckConstraint(
                    "CK_Events_EventDates",
                    "\"StartAt\" < \"EndAt\""
                );

                table.HasCheckConstraint(
                    "CK_Events_SalesDates",
                    """
                    "SalesStartAt" < "SalesEndAt"
                    AND "SalesEndAt" <= "StartAt"
                    """
                );
            });
        });

        modelBuilder.Entity<TicketCategory>(entity =>
        {
            entity.HasKey(t => t.Id);

            entity.Property(t => t.Name)
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(t => t.Price)
                .HasPrecision(12, 2);

            entity.HasOne(t => t.Event)
                .WithMany(e => e.TicketCategories)
                .HasForeignKey(t => t.EventId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(t => new
            {
                t.EventId,
                t.Name
            }).IsUnique();

            entity.ToTable("TicketCategories", table =>
            {
                table.HasCheckConstraint(
                    "CK_TicketCategories_Price",
                    "\"Price\" >= 0"
                );

                table.HasCheckConstraint(
                    "CK_TicketCategories_Capacity",
                    "\"Capacity\" > 0"
                );

                table.HasCheckConstraint(
                    "CK_TicketCategories_Inventory",
                    """
                    "ReservedQuantity" >= 0
                    AND "SoldQuantity" >= 0
                    AND "ReservedQuantity"::bigint + "SoldQuantity" <= "Capacity"
                    """
                );
            });
        });

        modelBuilder.Entity<Reservation>(entity =>
        {
            entity.HasKey(r => r.Id);

            entity.Property(r => r.Status)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(r => r.IdempotencyKey)
                .HasMaxLength(100)
                .IsRequired();

            entity.HasOne(r => r.TicketCategory)
                .WithMany()
                .HasForeignKey(r => r.TicketCategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(r => new
            {
                r.UserId,
                r.IdempotencyKey
            }).IsUnique();

            entity.HasIndex(r => r.ExpiresAt)
                .HasFilter("\"Status\" = 'Active'");

            entity.ToTable("Reservations", table =>
            {
                table.HasCheckConstraint(
                    "CK_Reservations_Quantity",
                    "\"Quantity\" > 0"
                );

                table.HasCheckConstraint(
                    "CK_Reservations_Status",
                    "\"Status\" IN ('Active', 'Confirmed', 'Released', 'Expired')"
                );

                table.HasCheckConstraint(
                    "CK_Reservations_ExpiresAt",
                    "\"ExpiresAt\" > \"CreatedAt\""
                );
            });
        });
    }
}