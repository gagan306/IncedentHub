namespace IncidentHub.Api.Data;

public enum OrganizationRole
{
    Owner,
    Member,
}

public enum ServiceStatus
{
    Unknown,
    Operational,
    Degraded,
    PartialOutage,
    MajorOutage,
    Maintenance,
}

public enum MonitorStatus
{
    Unknown,
    Up,
    Down,
}

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public bool IsPlatformManager { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class Organization
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<OrganizationMember> Members { get; set; } = [];
}

public class OrganizationMember
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid UserId { get; set; }
    public OrganizationRole Role { get; set; } = OrganizationRole.Member;
    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;

    public Organization? Organization { get; set; }
    public User? User { get; set; }
}

public class Invitation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public string Email { get; set; } = "";
    public OrganizationRole Role { get; set; } = OrganizationRole.Member;
    public string Token { get; set; } = "";
    public Guid InvitedByUserId { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Organization? Organization { get; set; }
}

public class Service
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? OrganizationId { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string? GroupName { get; set; }
    public bool IsPublic { get; set; }
    public ServiceStatus CurrentStatus { get; set; } = ServiceStatus.Unknown;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Organization? Organization { get; set; }
    public List<Monitor> Monitors { get; set; } = [];
}

public class Monitor
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ServiceId { get; set; }
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public string Method { get; set; } = "GET";
    public int CheckIntervalSeconds { get; set; } = 300;
    public int TimeoutSeconds { get; set; } = 10;
    public int ExpectedStatusCode { get; set; } = 200;
    public int FailureThreshold { get; set; } = 3;
    public int RecoveryThreshold { get; set; } = 2;
    public bool IsEnabled { get; set; } = true;
    public bool IsArchived { get; set; }
    public MonitorStatus Status { get; set; } = MonitorStatus.Unknown;
    public int ConsecutiveFailures { get; set; }
    public int ConsecutiveSuccesses { get; set; }
    public DateTimeOffset? LastCheckedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Service? Service { get; set; }
    public List<MonitorCheck> Checks { get; set; } = [];
}

public class MonitorCheck
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MonitorId { get; set; }
    public DateTimeOffset CheckedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsReachable { get; set; }
    public int? HttpStatusCode { get; set; }
    public int ResponseTimeMs { get; set; }
    public string? ErrorMessage { get; set; }

    public Monitor? Monitor { get; set; }
}

public class PlatformSettings
{
    public Guid Id { get; set; } = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public int MinCheckIntervalSeconds { get; set; } = 30;
    public int MaxCheckIntervalSeconds { get; set; } = 3600;
    public int MinTimeoutSeconds { get; set; } = 1;
    public int MaxTimeoutSeconds { get; set; } = 30;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? OrganizationId { get; set; }
    public Guid? ActorUserId { get; set; }
    public string Action { get; set; } = "";
    public string ResourceType { get; set; } = "";
    public Guid? ResourceId { get; set; }
    public string? Description { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public enum IncidentSeverity
{
    Minor,
    Major,
    Critical,
}

public enum IncidentStatus
{
    Reported,
    Investigating,
    Identified,
    Monitoring,
    Resolved,
}

public enum UpdateVisibility
{
    Internal,
    Public,
}

public class Incident
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public IncidentSeverity Severity { get; set; } = IncidentSeverity.Minor;
    public IncidentStatus Status { get; set; } = IncidentStatus.Reported;
    public Guid? CommanderUserId { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Organization? Organization { get; set; }
    public List<IncidentService> Services { get; set; } = [];
    public List<IncidentUpdate> Updates { get; set; } = [];
    public List<IncidentTimeline> Timeline { get; set; } = [];
}

public class IncidentService
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid IncidentId { get; set; }
    public Guid ServiceId { get; set; }

    public Incident? Incident { get; set; }
    public Service? Service { get; set; }
}

public class IncidentUpdate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid IncidentId { get; set; }
    public Guid? AuthorUserId { get; set; }
    public string Message { get; set; } = "";
    public UpdateVisibility Visibility { get; set; } = UpdateVisibility.Internal;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Incident? Incident { get; set; }
    public User? Author { get; set; }
}

public class IncidentTimeline
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid IncidentId { get; set; }
    public Guid? ActorUserId { get; set; }
    public string EventType { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Incident? Incident { get; set; }
}

public enum EmailStatus
{
    Pending,
    Sent,
    Failed,
}

public class EmailNotification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? OrganizationId { get; set; }
    public Guid? IncidentId { get; set; }
    public string RecipientEmail { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public EmailStatus Status { get; set; } = EmailStatus.Pending;
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public string DedupKey { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SentAt { get; set; }
}

public class StatusPage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public bool IsPublished { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Organization? Organization { get; set; }
    public List<StatusPageService> Services { get; set; } = [];
}

public class StatusPageService
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StatusPageId { get; set; }
    public Guid ServiceId { get; set; }
    public int DisplayOrder { get; set; }

    public StatusPage? StatusPage { get; set; }
    public Service? Service { get; set; }
}

