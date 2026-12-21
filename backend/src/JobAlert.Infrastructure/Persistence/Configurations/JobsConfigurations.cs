using JobAlert.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NpgsqlTypes;

namespace JobAlert.Infrastructure.Persistence.Configurations;

// Migration group 2 (JobsAndCompanies): companies, jobs, fetch_runs.
// job_roles (JobRoleMatch) was added later, in migration 0005 (WorkerOutbox).

internal class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> b)
    {
        b.ToTable("companies", t =>
        {
            t.HasCheckConstraint("ck_companies_ats_type", "ats_type IN ('greenhouse','lever','ashby','smartrecruiters','workday','api')");
            t.HasCheckConstraint("ck_companies_workday", "ats_type <> 'workday' OR (ats_host IS NOT NULL AND ats_site IS NOT NULL)");
            t.HasCheckConstraint("ck_companies_last_fetch_status", "last_fetch_status IS NULL OR last_fetch_status IN ('ok','failed')");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.AtsType).HasMaxLength(20).HasDefaultValue("greenhouse");
        b.Property(x => x.AtsSlug).HasMaxLength(100).IsRequired();
        b.Property(x => x.AtsHost).HasMaxLength(100);
        b.Property(x => x.AtsSite).HasMaxLength(100);
        b.Property(x => x.Website);
        b.Property(x => x.IsActive).HasDefaultValue(true);
        b.Property(x => x.LastFetchStatus).HasMaxLength(10);
        b.Property(x => x.ConsecutiveFailures).HasDefaultValue((short)0);
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");

        b.HasIndex(x => x.Name).IsUnique();
        b.HasIndex(x => new { x.AtsType, x.AtsSlug, x.AtsSite }).IsUnique().AreNullsDistinct(false);
        b.HasIndex(x => x.IsActive);
        b.HasIndex(x => x.CompanyTypeId);

        b.HasOne<CompanyType>().WithMany().HasForeignKey(x => x.CompanyTypeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.SetNull);
    }
}

internal class JobConfiguration : IEntityTypeConfiguration<Job>
{
    public void Configure(EntityTypeBuilder<Job> b)
    {
        b.ToTable("jobs", t =>
        {
            t.HasCheckConstraint("ck_jobs_work_mode", "work_mode IN ('remote','hybrid','onsite','unknown')");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.ExternalId).HasMaxLength(64).IsRequired();
        b.Property(x => x.Source).HasMaxLength(20).HasDefaultValue(JobApi.Greenhouse);
        b.Property(x => x.Title).HasMaxLength(500).IsRequired();
        b.Property(x => x.Location).HasMaxLength(300);
        b.Property(x => x.WorkMode).HasMaxLength(10).HasDefaultValue("unknown");
        b.Property(x => x.RemoteCountries).HasDefaultValueSql("'{}'");
        b.Property(x => x.Department).HasMaxLength(200);
        b.Property(x => x.Url).IsRequired();
        b.Property(x => x.DescriptionText);
        b.Property(x => x.FirstSeenAt).HasDefaultValueSql("now()");
        b.Property(x => x.LastSeenAt).HasDefaultValueSql("now()");
        b.Property(x => x.IsActive).HasDefaultValue(true);

        // GENERATED ALWAYS AS (to_tsvector('english', title)) STORED
        b.Property<NpgsqlTsVector>("TitleTsv")
            .HasComputedColumnSql("to_tsvector('english', title)", stored: true)
            .IsRequired();

        b.HasIndex(x => new { x.CompanyId, x.ExternalId }).IsUnique(); // dedup rule
        b.HasIndex(x => new { x.IsActive, x.FirstSeenAt }).IsDescending(false, true);
        b.HasIndex("TitleTsv").HasMethod("gin");
        b.HasIndex(x => x.CompanyId);

        b.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class JobApiConfiguration : IEntityTypeConfiguration<JobApi>
{
    public void Configure(EntityTypeBuilder<JobApi> b)
    {
        // The rows are added by the migration, not here, because admins change them.
        b.ToTable("job_apis", t =>
        {
            t.HasCheckConstraint("ck_job_apis_code", "code IN ('greenhouse','lever','ashby','smartrecruiters','workday','adzuna','google_jobs','jsearch','bright_data')");
            t.HasCheckConstraint("ck_job_apis_last_status", "last_status IS NULL OR last_status IN ('ok','failed','limit')");
            t.HasCheckConstraint("ck_job_apis_calls_per_run", "calls_per_run >= 0");
            t.HasCheckConstraint("ck_job_apis_monthly_limit", "monthly_limit IS NULL OR monthly_limit > 0");
        });

        b.HasKey(x => x.Code);
        b.Property(x => x.Code).HasMaxLength(20);
        b.Property(x => x.IsEnabled).HasDefaultValue(true);
        b.Property(x => x.CallsPerRun).HasDefaultValue(0);
        b.Property(x => x.NextPosition).HasDefaultValue(0);
        b.Property(x => x.LastStatus).HasMaxLength(10);
        b.Property(x => x.LastCalls).HasDefaultValue(0);
        b.Property(x => x.LastJobs).HasDefaultValue(0);
        b.Property(x => x.LastNewJobs).HasDefaultValue(0);
        b.Property(x => x.ConsecutiveFailures).HasDefaultValue((short)0);
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
    }
}

internal class JobApiCallsConfiguration : IEntityTypeConfiguration<JobApiCalls>
{
    public void Configure(EntityTypeBuilder<JobApiCalls> b)
    {
        b.ToTable("job_api_calls", t => t.HasCheckConstraint("ck_job_api_calls_calls", "calls >= 0"));
        b.HasKey(x => new { x.Code, x.Month });
        b.Property(x => x.Code).HasMaxLength(20);
        b.HasOne<JobApi>().WithMany().HasForeignKey(x => x.Code).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class JobSearchSettingsConfiguration : IEntityTypeConfiguration<JobSearchSettings>
{
    public void Configure(EntityTypeBuilder<JobSearchSettings> b)
    {
        b.ToTable("job_search_settings", t => t.HasCheckConstraint("ck_job_search_settings_one_row", "id = 1"));

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
    }
}

internal class FetchRunConfiguration : IEntityTypeConfiguration<FetchRun>
{
    public void Configure(EntityTypeBuilder<FetchRun> b)
    {
        b.ToTable("fetch_runs", t =>
        {
            t.HasCheckConstraint("ck_fetch_runs_slot_type", "slot_type IN ('morning','afternoon','evening')");
            t.HasCheckConstraint("ck_fetch_runs_status", "status IN ('running','success','partial','failed')");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.SlotType).HasMaxLength(10).IsRequired();
        b.Property(x => x.StartedAt).HasDefaultValueSql("now()");
        b.Property(x => x.Status).HasMaxLength(10).HasDefaultValue("running");
        b.Property(x => x.CompaniesTotal).HasDefaultValue(0);
        b.Property(x => x.CompaniesFailed).HasDefaultValue(0);
        b.Property(x => x.JobsSeen).HasDefaultValue(0);
        b.Property(x => x.JobsNew).HasDefaultValue(0);

        b.HasIndex(x => new { x.SlotType, x.StartedAt }).IsDescending(false, true);
    }
}

internal class JobRoleMatchConfiguration : IEntityTypeConfiguration<JobRoleMatch>
{
    public void Configure(EntityTypeBuilder<JobRoleMatch> b)
    {
        b.ToTable("job_roles");

        b.HasKey(x => new { x.JobId, x.RoleId });
        // The prepare worker looks up matches by role.
        b.HasIndex(x => new { x.RoleId, x.JobId });

        b.HasOne<Job>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<JobRole>().WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class UserJobConfiguration : IEntityTypeConfiguration<UserJob>
{
    public void Configure(EntityTypeBuilder<UserJob> b)
    {
        b.ToTable("user_jobs", t =>
            t.HasCheckConstraint("ck_user_jobs_marked", "is_saved OR applied_at IS NOT NULL"));

        b.HasKey(x => new { x.UserId, x.JobId });
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        b.HasIndex(x => x.JobId); // for the cascade when a job is deleted

        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Job>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
    }
}
