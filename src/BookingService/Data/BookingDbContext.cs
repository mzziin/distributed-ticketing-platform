using BookingService.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookingService.Data;

public class BookingDbContext(DbContextOptions<BookingDbContext> options) : DbContext(options)
{
    public DbSet<Booking> Bookings => Set<Booking>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Booking>(entity =>
        {
            entity.HasKey(b => b.Id);

            entity.Property(b => b.EventTitle)
                .HasMaxLength(200)
                .IsRequired();

            entity.Property(b => b.CategoryName)
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(b => b.UnitPrice)
                .HasPrecision(12, 2);

            entity.Property(b => b.TotalAmount)
                .HasPrecision(12, 2);

            entity.Property(b => b.Status)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(b => b.IdempotencyKey)
                .HasMaxLength(100)
                .IsRequired();

            entity.HasIndex(b => b.ReservationId)
                .IsUnique();

            entity.HasIndex(b => new
            {
                b.UserId,
                b.IdempotencyKey
            }).IsUnique();

            entity.HasIndex(b => new
            {
                b.UserId,
                b.CreatedAt
            });

            entity.ToTable("Bookings", table =>
            {
                table.HasCheckConstraint(
                    "CK_Bookings_Status",
                    "\"Status\" IN ('Pending', 'Confirmed', 'Cancelled', 'Expired')"
                );

                table.HasCheckConstraint(
                    "CK_Bookings_Quantity",
                    "\"Quantity\" > 0"
                );

                table.HasCheckConstraint(
                    "CK_Bookings_UnitPrice",
                    "\"UnitPrice\" >= 0"
                );

                table.HasCheckConstraint(
                    "CK_Bookings_TotalAmount",
                    "\"TotalAmount\" >= 0"
                );

                table.HasCheckConstraint(
                    "CK_Bookings_ExpiresAt",
                    "\"ExpiresAt\" > \"CreatedAt\""
                );
            });
        });
    }
}
