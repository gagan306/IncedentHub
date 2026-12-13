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
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<IncidentService> IncidentServices => Set<IncidentService>();
    public DbSet<IncidentUpdate> IncidentUpdates => Set<IncidentUpdate>();
    public DbSet<IncidentTimeline> IncidentTimeline => Set<IncidentTimeline>();
    public DbSet<EmailNotification> EmailNotifications => Set<EmailNotification>();
    public DbSet<StatusPage> StatusPages => Set<StatusPage>();
    public DbSet<StatusPageService> StatusPageServices => Set<StatusPageService>();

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

        modelBuilder.Entity<Incident>(incident =>
        {
            incident.Property(i => i.Title).HasMaxLength(200).IsRequired();
            incident.Property(i => i.Description).HasMaxLength(5000).IsRequired();
            incident.Property(i => i.Severity).HasConversion<string>().HasMaxLength(20);
            incident.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
            incident.HasIndex(i => new { i.OrganizationId, i.StartedAt });
            incident.HasIndex(i => i.Status);
            incident.HasOne(i => i.Organization)
                .WithMany()
                .HasForeignKey(i => i.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<IncidentService>(link =>
        {
            link.HasIndex(l => new { l.IncidentId, l.ServiceId }).IsUnique();
            link.HasOne(l => l.Incident)
                .WithMany(i => i.Services)
                .HasForeignKey(l => l.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);
            link.HasOne(l => l.Service)
                .WithMany()
                .HasForeignKey(l => l.ServiceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<IncidentUpdate>(update =>
        {
            update.Property(u => u.Message).HasMaxLength(5000).IsRequired();
            update.Property(u => u.Visibility).HasConversion<string>().HasMaxLength(20);
            update.HasIndex(u => new { u.IncidentId, u.CreatedAt });
            update.HasOne(u => u.Incident)
                .WithMany(i => i.Updates)
                .HasForeignKey(u => u.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<IncidentTimeline>(entry =>
        {
            entry.Property(e => e.EventType).HasMaxLength(100).IsRequired();
            entry.Property(e => e.Description).HasMaxLength(2000).IsRequired();
            entry.HasIndex(e => new { e.IncidentId, e.CreatedAt });
            entry.HasOne(e => e.Incident)
                .WithMany(i => i.Timeline)
                .HasForeignKey(e => e.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EmailNotification>(email =>
        {
            email.Property(e => e.RecipientEmail).HasMaxLength(320).IsRequired();
            email.Property(e => e.Subject).HasMaxLength(300).IsRequired();
            email.Property(e => e.Body).HasMaxLength(10000).IsRequired();
            email.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
            email.Property(e => e.DedupKey).HasMaxLength(400).IsRequired();
            email.Property(e => e.LastError).HasMaxLength(1000);
            email.HasIndex(e => e.DedupKey).IsUnique();
            email.HasIndex(e => new { e.Status, e.CreatedAt });
        });

        modelBuilder.Entity<StatusPage>(page =>
        {
            page.Property(p => p.Name).HasMaxLength(200).IsRequired();
            page.Property(p => p.Slug).HasMaxLength(100).IsRequired();
            page.HasIndex(p => p.Slug).IsUnique();
            page.HasIndex(p => p.OrganizationId).IsUnique();
            page.HasOne(p => p.Organization)
                .WithMany()
                .HasForeignKey(p => p.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StatusPageService>(link =>
        {
            link.HasIndex(l => new { l.StatusPageId, l.ServiceId }).IsUnique();
            link.HasOne(l => l.StatusPage)
                .WithMany(p => p.Services)
                .HasForeignKey(l => l.StatusPageId)
                .OnDelete(DeleteBehavior.Cascade);
            link.HasOne(l => l.Service)
                .WithMany()
                .HasForeignKey(l => l.ServiceId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
