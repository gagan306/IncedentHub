using Microsoft.EntityFrameworkCore;

namespace IncidentHub.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrganizationMember> OrganizationMembers => Set<OrganizationMember>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<Service> Services => Set<Service>();
    public DbSet<Monitor> Monitors => Set<Monitor>();
    public DbSet<MonitorCheck> MonitorChecks => Set<MonitorCheck>();
    public DbSet<PlatformSettings> PlatformSettings => Set<PlatformSettings>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(user =>
        {
            user.Property(u => u.Email).HasMaxLength(320).IsRequired();
            user.HasIndex(u => u.Email).IsUnique();
            user.Property(u => u.DisplayName).HasMaxLength(100).IsRequired();
            user.Property(u => u.PasswordHash).HasMaxLength(500).IsRequired();
        });

        modelBuilder.Entity<Organization>(organization =>
        {
            organization.Property(o => o.Name).HasMaxLength(200).IsRequired();
            organization.Property(o => o.Slug).HasMaxLength(100).IsRequired();
            organization.HasIndex(o => o.Slug).IsUnique();
        });

        modelBuilder.Entity<OrganizationMember>(member =>
        {
            member.Property(m => m.Role).HasConversion<string>().HasMaxLength(20);
            member.HasIndex(m => new { m.OrganizationId, m.UserId }).IsUnique();
            member.HasOne(m => m.Organization)
                .WithMany(o => o.Members)
                .HasForeignKey(m => m.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
            member.HasOne(m => m.User)
                .WithMany()
                .HasForeignKey(m => m.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Invitation>(invitation =>
        {
            invitation.Property(i => i.Email).HasMaxLength(320).IsRequired();
            invitation.Property(i => i.Role).HasConversion<string>().HasMaxLength(20);
            invitation.Property(i => i.Token).HasMaxLength(100).IsRequired();
            invitation.HasIndex(i => i.Token).IsUnique();
            invitation.HasIndex(i => i.Email);
            invitation.HasOne(i => i.Organization)
                .WithMany()
                .HasForeignKey(i => i.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Service>(service =>
        {
            service.Property(s => s.Name).HasMaxLength(200).IsRequired();
            service.Property(s => s.Description).HasMaxLength(2000);
            service.Property(s => s.GroupName).HasMaxLength(100);
            service.Property(s => s.CurrentStatus).HasConversion<string>().HasMaxLength(30);
            service.HasOne(s => s.Organization)
                .WithMany()
                .HasForeignKey(s => s.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Monitor>(monitor =>
        {
            monitor.Property(m => m.Name).HasMaxLength(200).IsRequired();
            monitor.Property(m => m.Url).HasMaxLength(2000).IsRequired();
            monitor.Property(m => m.Method).HasMaxLength(10).IsRequired();
            monitor.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
            monitor.HasIndex(m => new { m.IsEnabled, m.LastCheckedAt });
            monitor.HasOne(m => m.Service)
                .WithMany(s => s.Monitors)
                .HasForeignKey(m => m.ServiceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MonitorCheck>(check =>
        {
            check.Property(c => c.ErrorMessage).HasMaxLength(500);
            check.HasIndex(c => new { c.MonitorId, c.CheckedAt });
            check.HasOne(c => c.Monitor)
                .WithMany(m => m.Checks)
                .HasForeignKey(c => c.MonitorId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditLog>(audit =>
        {
            audit.Property(a => a.Action).HasMaxLength(100).IsRequired();
            audit.Property(a => a.ResourceType).HasMaxLength(100).IsRequired();
            audit.Property(a => a.Description).HasMaxLength(1000);
            audit.HasIndex(a => a.CreatedAt);
            audit.HasIndex(a => new { a.OrganizationId, a.CreatedAt });
        });
    }
}
