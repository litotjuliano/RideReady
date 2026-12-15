using Microsoft.EntityFrameworkCore;
using RideReady.Models;

namespace RideReady.Data
{
    public class RideReadyDbContext : DbContext
    {
        public RideReadyDbContext(DbContextOptions<RideReadyDbContext> options)
            : base(options) { }

        public DbSet<Customer> Customers => Set<Customer>();
        public DbSet<Driver> Drivers => Set<Driver>();
        public DbSet<Booking> Bookings => Set<Booking>();
        public DbSet<DriverAssignment> DriverAssignments => Set<DriverAssignment>();
        public DbSet<BookingStatusHistory> BookingStatusHistories => Set<BookingStatusHistory>();
        public DbSet<BookingQuote> BookingQuotes => Set<BookingQuote>();
        public DbSet<PricingSetting> PricingSettings => Set<PricingSetting>();
        public DbSet<Notification> Notifications => Set<Notification>();
        public DbSet<DriverLocation> DriverLocations => Set<DriverLocation>();
        public DbSet<OperatorCalendarEvent> OperatorCalendarEvents => Set<OperatorCalendarEvent>();
        public DbSet<DriverTimeOff> DriverTimeOffs => Set<DriverTimeOff>();
        public DbSet<WhatsAppProviderSetting> WhatsAppProviderSettings => Set<WhatsAppProviderSetting>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Single settings row with the fixed id 1.
            modelBuilder.Entity<WhatsAppProviderSetting>().Property(s => s.Id).ValueGeneratedNever();

            // Indexes
            modelBuilder.Entity<Booking>()
                .HasIndex(b => new { b.Status, b.PickupDate });

            modelBuilder.Entity<Booking>()
                .HasIndex(b => b.BookingReference)
                .IsUnique();

            modelBuilder.Entity<Customer>()
                .HasIndex(c => c.Phone)
                .IsUnique();

            modelBuilder.Entity<Driver>()
                .HasIndex(d => d.Phone)
                .IsUnique();

            modelBuilder.Entity<DriverLocation>()
                .HasIndex(dl => new { dl.DriverId, dl.BookingId, dl.RecordedAt })
                .IsDescending(false, false, true);

            modelBuilder.Entity<DriverAssignment>()
                .HasIndex(da => new { da.BookingId, da.DriverId })
                .IsUnique();

            modelBuilder.Entity<DriverTimeOff>()
                .HasIndex(t => t.DriverId);

            // Relationships
            modelBuilder.Entity<Booking>()
                .HasOne(b => b.Customer)
                .WithMany(c => c.Bookings)
                .HasForeignKey(b => b.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<BookingQuote>()
                .HasOne(bq => bq.Booking)
                .WithOne(b => b.Quote)
                .HasForeignKey<BookingQuote>(bq => bq.BookingId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
