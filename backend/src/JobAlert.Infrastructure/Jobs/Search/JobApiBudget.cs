using JobAlert.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Infrastructure.Jobs.Search;

public sealed class JobApiBudget(AppDbContext db)
{
    public const string LimitReached = "Monthly limit reached";

    public static DateOnly ThisMonth
    {
        get
        {
            var today = DateTimeOffset.UtcNow.UtcDateTime;
            return new DateOnly(today.Year, today.Month, 1);
        }
    }

    public async Task<int?> TakeAsync(string code, CancellationToken ct)
    {
        var left = await db.Database.SqlQuery<int>($"""
            INSERT INTO job_api_calls AS c (code, month, calls)
            SELECT a.code, {ThisMonth}, 1 FROM job_apis a WHERE a.code = {code}
            ON CONFLICT (code, month) DO UPDATE SET calls = c.calls + 1
              WHERE NOT EXISTS (SELECT 1 FROM job_apis a WHERE a.code = c.code AND a.monthly_limit <= c.calls)
            RETURNING (SELECT coalesce(a.monthly_limit, 1000000000) FROM job_apis a WHERE a.code = c.code) - c.calls + 1 AS "Value"
            """).ToListAsync(ct);
        return left.Count == 0 ? null : Math.Max(1, left[0]);
    }

    public async Task AddRetriesAsync(string code, int calls, CancellationToken ct)
    {
        if (calls > 0)
            await db.JobApiCalls.Where(c => c.Code == code && c.Month == ThisMonth)
                .ExecuteUpdateAsync(set => set.SetProperty(c => c.Calls, c => c.Calls + calls), ct);
    }
}
