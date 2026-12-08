using Microsoft.EntityFrameworkCore;
using Tracking.Api.Models;

namespace Tracking.Api.Data;

public class TrackingDbContext(DbContextOptions<TrackingDbContext> options) : DbContext(options)
{
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<TrackingEvent> TrackingEvents => Set<TrackingEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Shipment>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TrackingCode).IsUnique();
            entity.Property(e => e.TrackingCode).HasMaxLength(32).IsRequired();
            entity.Property(e => e.SenderName).HasMaxLength(150).IsRequired();
            entity.Property(e => e.ReceiverName).HasMaxLength(150).IsRequired();
            entity.Property(e => e.CurrentLocation).HasMaxLength(200).IsRequired();
            entity.Property(e => e.CurrentStatus).HasConversion<string>().HasMaxLength(32);
        });

        modelBuilder.Entity<TrackingEvent>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Location).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Note).HasMaxLength(500);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);

            entity.HasOne(e => e.Shipment)
                  .WithMany(s => s.Events)
                  .HasForeignKey(e => e.ShipmentId)
                  .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
