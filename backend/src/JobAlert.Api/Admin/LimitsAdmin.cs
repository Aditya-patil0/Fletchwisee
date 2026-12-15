using JobAlert.Api.Profile;
using JobAlert.Core.Entities;
using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Api.Admin;

/// <summary>Reads and changes the profile limits. Every change is audited with the values before and after.</summary>
public sealed class LimitsAdmin(AppDbContext db, AdminAudit audit)
{
    public async Task<LimitsAnswer> GetAsync(CancellationToken ct) =>
        new(ProfileLimits.From(await db.AppLimits.AsNoTracking().ToListAsync(ct)), ProfileLimits.Defaults, ProfileLimits.Floors, ProfileLimits.Ceilings);

    public async Task<Outcome<LimitsAnswer>> UpdateAsync(Guid actorId, ProfileLimits request, CancellationToken ct)
    {
        if (request.Problem() is { } problem) return Outcome<LimitsAnswer>.Fail(StatusCodes.Status400BadRequest, problem);

        var rows = await db.AppLimits.ToListAsync(ct);
        var before = ProfileLimits.From(rows);
        if (before != request)
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var (key, value) in request.Pairs())
            {
                var row = rows.SingleOrDefault(r => r.Key == key);
                if (row is null) db.AppLimits.Add(new AppLimit { Key = key, Value = value, UpdatedAt = now });
                else if (row.Value != value)
                {
                    row.Value = value;
                    row.UpdatedAt = now;
                }
            }
            audit.Record(actorId, "limits.update", "limits", "profile", before, request);
            await db.SaveChangesAsync(ct);
        }

        return Outcome<LimitsAnswer>.Ok(new(request, ProfileLimits.Defaults, ProfileLimits.Floors, ProfileLimits.Ceilings));
    }
}

/// <summary>The current limits with the defaults, and the range each may be set to, for the admin form.</summary>
public record LimitsAnswer(ProfileLimits Limits, ProfileLimits Defaults, ProfileLimits Min, ProfileLimits Max);
