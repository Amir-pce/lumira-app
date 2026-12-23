using Microsoft.EntityFrameworkCore;

namespace Lumira.Web.Data;

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Salon> Salons => Set<Salon>();
    public DbSet<Service> Services => Set<Service>();
    public DbSet<Specialist> Specialists => Set<Specialist>();
    public DbSet<WorkingHours> WorkingHours => Set<WorkingHours>();
    public DbSet<Closure> Closures => Set<Closure>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<Photo> Photos => Set<Photo>();

    protected override void ConfigureConventions(ModelConfigurationBuilder conventions) =>
        conventions.Properties<DateTime>().HaveColumnType("datetime2(0)");

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Salon>(e =>
        {
            e.Property(s => s.Name).HasMaxLength(80);
            e.Property(s => s.LatinName).HasMaxLength(24).IsUnicode(false);
            e.Property(s => s.Phone).HasMaxLength(20);
            e.Property(s => s.Address).HasMaxLength(300);
            e.Property(s => s.Instagram).HasMaxLength(60);
            e.Property(s => s.WhatsApp).HasMaxLength(11).IsUnicode(false);
            e.Property(s => s.MapUrl).HasMaxLength(500);
            e.Property(s => s.About).HasMaxLength(1500);
            e.Property(s => s.AdminPasswordHash).HasMaxLength(200);
        });
        model.Entity<Photo>(e =>
        {
            e.Property(p => p.Place).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
            e.Property(p => p.Src).HasMaxLength(120).IsUnicode(false);
            e.Property(p => p.Ext).HasMaxLength(5).IsUnicode(false);
            e.Property(p => p.Title).HasMaxLength(120);
            e.Property(p => p.Credit).HasMaxLength(120);
            e.Property(p => p.CreditUrl).HasMaxLength(400);
            e.HasOne(p => p.Service).WithMany().OnDelete(DeleteBehavior.SetNull);
            e.HasOne(p => p.Specialist).WithMany().OnDelete(DeleteBehavior.SetNull);
        });
        model.Entity<Service>(e =>
        {
            e.Property(s => s.Name).HasMaxLength(80);
            e.Property(s => s.Category).HasMaxLength(40);
            e.Property(s => s.Description).HasMaxLength(300);
            e.HasMany(s => s.Specialists).WithMany(s => s.Services);
        });
        model.Entity<Specialist>(e =>
        {
            e.Property(s => s.Name).HasMaxLength(80);
            e.Property(s => s.Title).HasMaxLength(120);
        });
        model.Entity<Closure>(e =>
        {
            e.Property(c => c.Reason).HasMaxLength(200);
            e.HasIndex(c => c.EndsAt);
        });
        model.Entity<Appointment>(e =>
        {
            e.Property(a => a.Code).HasMaxLength(8).IsUnicode(false);
            // A customer cancelling and the salon confirming in the same moment: the second one is told, not obeyed.
            e.Property(a => a.Status).IsConcurrencyToken();
            e.Property(a => a.CustomerName).HasMaxLength(80);
            e.Property(a => a.Phone).HasMaxLength(11).IsUnicode(false);
            e.Property(a => a.CustomerNote).HasMaxLength(500);
            e.Property(a => a.StaffNote).HasMaxLength(500);
            e.HasOne(a => a.Service).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(a => a.Specialist).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(a => a.Code).IsUnique();
            e.HasIndex(a => a.Phone);
            e.HasIndex(a => a.StartsAt).IncludeProperties(a => new { a.SpecialistId, a.EndsAt, a.Status });
            e.ToTable(t => t.HasCheckConstraint("CK_Appointments_Range", "[EndsAt] > [StartsAt]"));
        });
    }
}
