using JobAlert.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAlert.Infrastructure.Persistence.Configurations;

// Migration group 3 (Notifications): notification_schedule, email_deliveries, user_job_deliveries.
// Queue 1 = notification_schedule (prepare worker claims). Queue 2 = email_deliveries (send worker claims).
// The outbox columns, statuses and indexes of email_deliveries arrived in migration 0005 (WorkerOutbox).

internal class NotificationScheduleConfiguration : IEntityTypeConfiguration<NotificationSchedule>
{
    public void Configure(EntityTypeBuilder<NotificationSchedule> b)
    {
        b.ToTable("notification_schedule", t =>
        {
            t.HasCheckConstraint("ck_notification_schedule_slot_type", "slot_type IN ('morning','afternoon','evening','on_demand')");
            t.HasCheckConstraint("ck_notification_schedule_status", "status IN ('idle','pending','processing','sent','skipped','failed')");
            t.HasCheckConstraint("ck_notification_schedule_pending_next_run", "status <> 'pending' OR next_run_at IS NOT NULL");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.SlotType).HasMaxLength(10).IsRequired();
        b.Property(x => x.IsEnabled).HasDefaultValue(true);
        b.Property(x => x.Status).HasMaxLength(12).HasDefaultValue("idle");
        b.Property(x => x.Attempts).HasDefaultValue((short)0);
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");

        b.HasIndex(x => new { x.UserId, x.SlotType }).IsUnique();
        // Keeps the claim query fast.
        b.HasIndex(x => x.NextRunAt).HasFilter("status = 'pending'");
        // Stuck-row recovery.
        b.HasIndex(x => x.LockedAt).HasFilter("status = 'processing'");

        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class EmailDeliveryConfiguration : IEntityTypeConfiguration<EmailDelivery>
{
    public void Configure(EntityTypeBuilder<EmailDelivery> b)
    {
        b.ToTable("email_deliveries", t =>
        {
            t.HasCheckConstraint("ck_email_deliveries_status", "status IN ('ready','sending','sent','failed','bounced','complained')");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.SlotType).HasMaxLength(10).IsRequired();
        b.Property(x => x.PlanCode).HasMaxLength(20).IsRequired();
        b.Property(x => x.JobCount).HasDefaultValue((short)0);
        b.Property(x => x.TotalMatches).HasDefaultValue((short)0);
        b.Property(x => x.Status).HasMaxLength(12).HasDefaultValue("ready");
        b.Property(x => x.Attempts).HasDefaultValue((short)0);
        b.Property(x => x.ProviderMessageId).HasMaxLength(200);
        b.Property(x => x.Error);
        b.Property(x => x.QueuedAt).HasDefaultValueSql("now()");

        // Stops double sends for the same slot and day.
        b.HasIndex(x => new { x.UserId, x.SlotType, x.LocalDate }).IsUnique();
        b.HasIndex(x => new { x.UserId, x.QueuedAt }).IsDescending(false, true);
        b.HasIndex(x => x.ProviderMessageId); // bounce webhooks
        // Send worker claim query.
        b.HasIndex(x => x.NextAttemptAt).HasFilter("status = 'ready'");
        // Stuck-row recovery.
        b.HasIndex(x => x.LockedAt).HasFilter("status = 'sending'");

        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<NotificationSchedule>().WithMany().HasForeignKey(x => x.ScheduleId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal class UserJobDeliveryConfiguration : IEntityTypeConfiguration<UserJobDelivery>
{
    public void Configure(EntityTypeBuilder<UserJobDelivery> b)
    {
        b.ToTable("user_job_deliveries");

        // A job is never sent to the same user twice.
        b.HasKey(x => new { x.UserId, x.JobId });
        b.HasIndex(x => x.DeliveryId);

        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Job>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<EmailDelivery>().WithMany().HasForeignKey(x => x.DeliveryId).OnDelete(DeleteBehavior.Cascade);
    }
}
