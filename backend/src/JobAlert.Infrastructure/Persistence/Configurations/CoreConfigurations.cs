using JobAlert.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAlert.Infrastructure.Persistence.Configurations;

// Migration group 1 (InitCore): plans, company_types, roles, users,
// user_preferences, user_roles, user_company_types.

internal class PlanConfiguration : IEntityTypeConfiguration<Plan>
{
    public void Configure(EntityTypeBuilder<Plan> b)
    {
        b.ToTable("plans", t =>
        {
            t.HasCheckConstraint("ck_plans_price_inr", "price_inr >= 0");
            t.HasCheckConstraint("ck_plans_max_slots_per_day", "max_slots_per_day BETWEEN 1 AND 3");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(50).IsRequired();
        b.Property(x => x.PriceInr).HasDefaultValue(0);
        b.Property(x => x.MaxSlotsPerDay).HasDefaultValue((short)1);
        b.Property(x => x.AllowsOnDemand).HasDefaultValue(false);
        b.Property(x => x.IsActive).HasDefaultValue(true);

        b.HasIndex(x => x.Code).IsUnique();

        b.HasData(
            new Plan { Id = 1, Code = "free", Name = "Free", PriceInr = 0, MaxSlotsPerDay = 1, MaxJobsPerEmail = 3, AllowsOnDemand = false, IsActive = true },
            new Plan { Id = 2, Code = "pro", Name = "Pro", PriceInr = 399, MaxSlotsPerDay = 3, MaxJobsPerEmail = null, AllowsOnDemand = false, IsActive = true },
            new Plan { Id = 3, Code = "premium", Name = "Premium", PriceInr = 799, MaxSlotsPerDay = 3, MaxJobsPerEmail = null, AllowsOnDemand = true, IsActive = true });
    }
}

internal class CompanyTypeConfiguration : IEntityTypeConfiguration<CompanyType>
{
    public void Configure(EntityTypeBuilder<CompanyType> b)
    {
        b.ToTable("company_types");

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(50).IsRequired();

        b.HasIndex(x => x.Code).IsUnique();

        b.HasData(
            new CompanyType { Id = 1, Code = "service", Name = "Service-based" },
            new CompanyType { Id = 2, Code = "product", Name = "Product-based" },
            new CompanyType { Id = 3, Code = "startup", Name = "Startup" },
            new CompanyType { Id = 4, Code = "gcc", Name = "GCC" },
            new CompanyType { Id = CompanyType.OtherId, Code = "other", Name = "Other" });
    }
}

internal class JobRoleConfiguration : IEntityTypeConfiguration<JobRole>
{
    // Fixed timestamp so the seed rows are stable across migrations.
    private static readonly DateTimeOffset SeedTime = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public void Configure(EntityTypeBuilder<JobRole> b)
    {
        b.ToTable("roles");

        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Slug).HasMaxLength(100).IsRequired();
        b.Property(x => x.TitleKeywords).HasDefaultValueSql("'{}'");
        b.Property(x => x.IsActive).HasDefaultValue(true);
        b.Property(x => x.SortOrder).HasDefaultValue(0);
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");

        b.HasIndex(x => x.Name).IsUnique();
        b.HasIndex(x => x.Slug).IsUnique();

        // Starter list. The title keywords are a product decision: review them. Admins can edit roles, so later additions
        // are not made here, where EF would overwrite their edits, but in the migration WidenJobMatching.
        b.HasData(
            Role(1, "Backend Engineer", "backend-engineer", 10, "backend", "back end", "back-end", "server side", ".net developer", "java developer"),
            Role(2, "Frontend Engineer", "frontend-engineer", 20, "frontend", "front end", "front-end", "react developer", "ui engineer"),
            Role(3, "Full Stack Engineer", "full-stack-engineer", 30, "full stack", "fullstack", "full-stack"),
            Role(4, "Mobile Engineer", "mobile-engineer", 40, "android", "ios", "mobile engineer", "mobile developer"),
            Role(5, "Data Engineer", "data-engineer", 50, "data engineer", "etl developer", "data platform"),
            Role(6, "Data Scientist", "data-scientist", 60, "data scientist", "machine learning", "ml engineer"),
            Role(7, "DevOps Engineer", "devops-engineer", 70, "devops", "sre", "site reliability", "platform engineer", "cloud engineer"),
            Role(8, "QA Engineer", "qa-engineer", 80, "qa engineer", "test engineer", "sdet", "quality engineer", "automation engineer"));
    }

    private static JobRole Role(int id, string name, string slug, int sortOrder, params string[] keywords) => new()
    {
        Id = id,
        Name = name,
        Slug = slug,
        TitleKeywords = keywords,
        IsActive = true,
        SortOrder = sortOrder,
        CreatedAt = SeedTime,
        UpdatedAt = SeedTime,
    };
}

internal class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("users", t =>
        {
            t.HasCheckConstraint("ck_users_email_lowercase", "email = lower(email)");
            t.HasCheckConstraint("ck_users_role", "role IN ('user','admin')");
            t.HasCheckConstraint("ck_users_unsubscribe_reason",
                $"unsubscribe_reason IS NULL OR unsubscribe_reason IN ({string.Join(", ", LeaveReasons.All.Select(r => $"'{r}'"))})");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        b.Property(x => x.GoogleSub).HasMaxLength(64);
        b.Property(x => x.Email).HasMaxLength(320).IsRequired();
        b.Property(x => x.FullName).HasMaxLength(200);
        b.Property(x => x.AvatarUrl);
        b.Property(x => x.PhoneEncrypted);
        b.Property(x => x.PhoneCountry).HasMaxLength(2);
        b.Property(x => x.PhoneOnWhatsApp).HasColumnName("phone_on_whatsapp").HasDefaultValue(false);
        b.Property(x => x.City).HasMaxLength(120);
        b.Property(x => x.UnsubscribeReason).HasMaxLength(30);
        b.Property(x => x.UnsubscribeNote).HasMaxLength(500);
        b.Property(x => x.LinkedinUrl).HasMaxLength(300);
        b.Property(x => x.Photo);
        b.Property(x => x.DateOfBirthEncrypted);
        b.Property(x => x.Timezone).HasMaxLength(64).HasDefaultValue("Asia/Kolkata");
        b.Property(x => x.Role).HasMaxLength(16).HasDefaultValue("user");
        b.Property(x => x.PlanId).HasDefaultValue((short)1);
        b.Property(x => x.OnboardingCompleted).HasDefaultValue(false);
        b.Property(x => x.AlertsEnabled).HasDefaultValue(true);
        b.Property(x => x.ConsentAnalytics).HasDefaultValue(false);
        b.Property(x => x.IsActive).HasDefaultValue(true);
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");

        b.HasIndex(x => x.GoogleSub).IsUnique();
        b.HasIndex(x => x.Email).IsUnique();
        b.HasIndex(x => x.PlanId);

        b.HasOne<Plan>().WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class UserPreferencesConfiguration : IEntityTypeConfiguration<UserPreferences>
{
    public void Configure(EntityTypeBuilder<UserPreferences> b)
    {
        b.ToTable("user_preferences", t =>
        {
            t.HasCheckConstraint("ck_user_preferences_experience_years", "experience_years IS NULL OR experience_years BETWEEN 0 AND 60");
            t.HasCheckConstraint("ck_user_preferences_salary_range", "salary_min_lpa IS NULL OR salary_max_lpa IS NULL OR salary_min_lpa <= salary_max_lpa");
        });

        b.HasKey(x => x.UserId);
        b.Property(x => x.WorkModes).HasDefaultValueSql("'{}'");
        b.Property(x => x.PreferredLocations).HasDefaultValueSql("'{}'");
        b.Property(x => x.SalaryMinLpa).HasPrecision(6, 2);
        b.Property(x => x.SalaryMaxLpa).HasPrecision(6, 2);
        b.Property(x => x.Skills).HasDefaultValueSql("'{}'");
        b.Property(x => x.Experience).HasMaxLength(20);
        b.Property(x => x.DreamCompanies).HasDefaultValueSql("'{}'");
        b.Property(x => x.Qualification).HasMaxLength(100);
        b.Property(x => x.ExcludedKeywords).HasDefaultValueSql("'{}'");
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");

        b.HasOne<User>().WithOne().HasForeignKey<UserPreferences>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> b)
    {
        b.ToTable("user_roles");

        b.HasKey(x => new { x.UserId, x.RoleId });
        b.Property(x => x.IsPrimary).HasDefaultValue(false);
        b.HasIndex(x => x.RoleId);

        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<JobRole>().WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class UserCompanyTypeConfiguration : IEntityTypeConfiguration<UserCompanyType>
{
    public void Configure(EntityTypeBuilder<UserCompanyType> b)
    {
        b.ToTable("user_company_types");

        b.HasKey(x => new { x.UserId, x.CompanyTypeId });

        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<CompanyType>().WithMany().HasForeignKey(x => x.CompanyTypeId).OnDelete(DeleteBehavior.Restrict);
    }
}
