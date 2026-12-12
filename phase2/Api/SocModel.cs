using CloudOps.Domain;
using Microsoft.EntityFrameworkCore;

internal sealed class SecurityEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public DateTimeOffset At { get; set; }
    public string Origin { get; set; } = "";
    public string Source { get; set; } = "";
    public string EventId { get; set; } = "";
    public string Category { get; set; } = "";
    public string Severity { get; set; } = "";
    public string Description { get; set; } = "";
    public string? Subject { get; set; }
    public Guid? AssetId { get; set; }
    public string? SourceIp { get; set; }
    public string? DestinationIp { get; set; }
}

internal sealed class SocRecord
{
    public Guid TenantId { get; set; }
    public string Data { get; set; } = "{}";
}
internal sealed record Rule(string Category, string Title, string Severity, int Threshold, int Minutes, string? Technique);
internal sealed class SocAlert
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Key { get; set; }
    public required string Title { get; set; }
    public required string Severity { get; set; }
    public string? Technique { get; set; }
    public DateTimeOffset FirstEvent { get; set; }
    public DateTimeOffset Detected { get; set; }
    public List<Guid> Evidence { get; set; } = [];
}
internal sealed record Entry(DateTimeOffset At, string Actor, string Action, string? Note, Guid? Evidence);
internal sealed class SocIncident
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AlertId { get; set; }
    public string Status { get; set; } = "Open";
    public required string Severity { get; set; }
    public required string Classification { get; set; }
    public string? Assignee { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset? Acknowledged { get; set; }
    public DateTimeOffset? Resolved { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
    public List<Entry> Timeline { get; set; } = [];
}
internal sealed class SocState
{
    public long AuthCursor { get; set; }
    public long OperationsCursor { get; set; }
    public List<Rule> Rules { get; set; } = Detection.Defaults.ToList();
    public List<SocAlert> Alerts { get; set; } = [];
    public List<SocIncident> Incidents { get; set; } = [];
}
internal static class SocSchema
{
    public static void Configure(ModelBuilder model)
    {
        var log = model.Entity<SecurityEvent>();
        log.HasKey(e => e.Id);
        log.HasOne<Organization>().WithMany().HasForeignKey(e => e.TenantId);
        log.Property(e => e.Origin).HasMaxLength(24);
        log.Property(e => e.Source).HasMaxLength(48);
        log.Property(e => e.EventId).HasMaxLength(80);
        log.HasIndex(e => new { e.TenantId,e.Origin,e.Source,e.EventId }).IsUnique();
        log.HasIndex(e => new {e.TenantId,e.At});
        var state = model.Entity<SocRecord>();
        state.HasKey(s => s.TenantId);
        state.HasOne<Organization>().WithOne().HasForeignKey<SocRecord>(s => s.TenantId);
    }
    // Executed under the existing exclusive schema lock for pre-Phase 4 catalogs.
    public const string Upgrade = """
        IF COL_LENGTH('dbo.AuthenticationEvents','SocTenantId') IS NULL ALTER TABLE dbo.AuthenticationEvents ADD SocTenantId uniqueidentifier NULL;
        IF COL_LENGTH('dbo.AuthenticationEvents','SocPeerIp') IS NULL ALTER TABLE dbo.AuthenticationEvents ADD SocPeerIp nvarchar(48) NULL;
        IF COL_LENGTH('dbo.AuthenticationEvents','SocAttributed') IS NULL ALTER TABLE dbo.AuthenticationEvents ADD SocAttributed bit NULL;
        IF COL_LENGTH('dbo.OperationEvent','AssetId') IS NULL ALTER TABLE dbo.OperationEvent ADD AssetId uniqueidentifier NULL;
        IF OBJECT_ID(N'dbo.SecurityEvent',N'U') IS NULL BEGIN
          CREATE TABLE dbo.SecurityEvent (
            Id uniqueidentifier NOT NULL PRIMARY KEY,TenantId uniqueidentifier NOT NULL REFERENCES dbo.Organizations(Id),
            At datetimeoffset NOT NULL,Origin nvarchar(24) NOT NULL,Source nvarchar(48) NOT NULL,EventId nvarchar(80) NOT NULL,
            Category nvarchar(max) NOT NULL,Severity nvarchar(max) NOT NULL,Description nvarchar(max) NOT NULL,
            Subject nvarchar(max) NULL, AssetId uniqueidentifier NULL, SourceIp nvarchar(max) NULL, DestinationIp nvarchar(max) NULL);
          CREATE UNIQUE INDEX IX_Soc_SourceEvent ON dbo.SecurityEvent(TenantId,Origin,Source,EventId);
          CREATE INDEX IX_Soc_Time ON dbo.SecurityEvent(TenantId,At);
        END;
        IF OBJECT_ID(N'dbo.SocRecord',N'U') IS NULL
          CREATE TABLE dbo.SocRecord (TenantId uniqueidentifier NOT NULL PRIMARY KEY REFERENCES dbo.Organizations(Id),Data nvarchar(max) NOT NULL);
        """;
}
