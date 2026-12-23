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

    protected override void ConfigureConventions(ModelConfigurationBuilder conventions) =>
        conventions.Properties<DateTime>().HaveColumnType("datetime2(0)");

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Salon>(e =>
        {
            e.Property(s => s.Name).HasMaxLength(80);
            e.Property(s => s.Phone).HasMaxLength(20);
            e.Property(s => s.Address).HasMaxLength(300);
            e.Property(s => s.Instagram).HasMaxLength(60);
            e.Property(s => s.AdminPasswordHash).HasMaxLength(200);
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
