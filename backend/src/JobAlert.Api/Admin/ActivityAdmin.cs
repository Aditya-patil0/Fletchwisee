using System.Text.Json;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Admin;

/// <summary>
/// One row of audit_log. <see cref="EntityName"/> is read from the saved snapshot, so it is the name at the time of the
/// change, also for something deleted since. Before and After are the snapshots, and are left out where a list only
/// needs the line (the health report).
/// </summary>
public record ActivityEntry(
    long Id, DateTimeOffset At, Guid? ActorUserId, string? Actor, string Action, string EntityType, string EntityId,
    string? EntityName, JsonElement? Before = null, JsonElement? After = null);

/// <param name="EntityType">company, role, user or job_api. Empty means all.</param>
public record ActivityFilter(string? EntityType, int? Page, int? PageSize);

/// <summary>The admin changes recorded in audit_log, newest first. Two queries per page, whatever the size of the log.</summary>
public sealed class ActivityAdmin(AppDbContext db)
{
    public async Task<Page<ActivityEntry>> ListAsync(ActivityFilter filter, CancellationToken ct)
    {
        var query = db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.EntityType)) query = query.Where(a => a.EntityType == filter.EntityType);

        var total = await query.CountAsync(ct);
        var (skip, take) = Paging.Range(filter.Page, filter.PageSize);
        return new Page<ActivityEntry>(await ReadAsync(query, skip, take, withChanges: true, ct), total);
    }

    /// <summary>The newest entries, without their snapshots. One query.</summary>
    public Task<List<ActivityEntry>> LatestAsync(int count, CancellationToken ct) =>
        ReadAsync(db.AuditLogs.AsNoTracking(), 0, count, withChanges: false, ct);

    private async Task<List<ActivityEntry>> ReadAsync(
        IQueryable<AuditLog> query, int skip, int take, bool withChanges, CancellationToken ct)
    {
        var rows = await (
            from a in query
            join u in db.Users on a.ActorUserId equals u.Id into actors
            from actor in actors.DefaultIfEmpty()
            orderby a.Id descending
            select new { Log = a, Actor = actor == null ? null : actor.FullName ?? actor.Email })
            .Skip(skip).Take(take).ToListAsync(ct);

        return rows.Select(r =>
        {
            var before = Parse(r.Log.BeforeJson);
            var after = Parse(r.Log.AfterJson);
            return new ActivityEntry(
                r.Log.Id, r.Log.CreatedAt, r.Log.ActorUserId, r.Actor, r.Log.Action, r.Log.EntityType, r.Log.EntityId,
                NameIn(after) ?? NameIn(before),
                withChanges ? before : null, withChanges ? after : null);
        }).ToList();
    }

    private static JsonElement? Parse(string? json)
    {
        if (json is null) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null; // written by hand or by an older version; the entry still shows
        }
    }

    /// <summary>
    /// The name in a snapshot: "name" for companies, "role.name" when a role was saved with its rebuilt matches,
    /// "fullName" or "email" for users.
    /// </summary>
    private static string? NameIn(JsonElement? snapshot)
    {
        if (snapshot is not { ValueKind: JsonValueKind.Object } value) return null;
        if (value.TryGetProperty("role", out var role) && role.ValueKind == JsonValueKind.Object) return NameIn(role);
        foreach (var key in new[] { "name", "fullName", "email" })
            if (value.TryGetProperty(key, out var text) && text.ValueKind == JsonValueKind.String && text.GetString() is { Length: > 0 } name)
                return name;
        return null;
    }
}
