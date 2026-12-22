using JobAlert.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace JobAlert.Infrastructure.Persistence;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<CompanyType> CompanyTypes => Set<CompanyType>();
    public DbSet<JobRole> Roles => Set<JobRole>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserPreferences> UserPreferences => Set<UserPreferences>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<UserCompanyType> UserCompanyTypes => Set<UserCompanyType>();

    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Job> Jobs => Set<Job>();
    public DbSet<JobRoleMatch> JobRoleMatches => Set<JobRoleMatch>();
    public DbSet<UserJob> UserJobs => Set<UserJob>();
    public DbSet<FetchRun> FetchRuns => Set<FetchRun>();
    public DbSet<JobApi> JobApis => Set<JobApi>();
    public DbSet<JobApiCalls> JobApiCalls => Set<JobApiCalls>();
    public DbSet<JobSearchSettings> JobSearchSettings => Set<JobSearchSettings>();

    public DbSet<NotificationSchedule> NotificationSchedules => Set<NotificationSchedule>();
    public DbSet<EmailDelivery> EmailDeliveries => Set<EmailDelivery>();
    public DbSet<UserJobDelivery> UserJobDeliveries => Set<UserJobDelivery>();

    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<BillingCheckout> BillingCheckouts => Set<BillingCheckout>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<WebhookEvent> WebhookEvents => Set<WebhookEvent>();
    public DbSet<AdminAlert> AdminAlerts => Set<AdminAlert>();
    public DbSet<AppLimit> AppLimits => Set<AppLimit>();
    public DbSet<OtpChallenge> OtpChallenges => Set<OtpChallenge>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
