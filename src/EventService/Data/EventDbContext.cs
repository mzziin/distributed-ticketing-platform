using EventService.Entities;
using Microsoft.EntityFrameworkCore;

namespace EventService.Data;

public class EventDbContext(DbContextOptions<EventDbContext> options) : DbContext(options)
{
    public DbSet<Event> Events => Set<Event>();

    public DbSet<TicketCategory> TicketCategories => Set<TicketCategory>();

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
    }
}