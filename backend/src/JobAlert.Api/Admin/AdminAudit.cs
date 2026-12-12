using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;

namespace JobAlert.Api.Admin;

/// <summary>
/// Adds an audit_log row for an admin change. It only adds the row to the DbContext: the caller saves it together with
/// the change, so the two succeed or fail together.
/// </summary>
public sealed class AdminAudit(AppDbContext db)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Record(Guid actorId, string action, string entityType, object entityId, object? before, object? after) =>
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = actorId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId.ToString()!,
            BeforeJson = before is null ? null : JsonSerializer.Serialize(before, Json),
            AfterJson = after is null ? null : JsonSerializer.Serialize(after, Json),
        });
}
