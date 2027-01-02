using JobAlert.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAlert.Infrastructure.Persistence.Configurations;

// Migration group 4 (BillingAndAudit): subscriptions, payments, audit_log.
// The billing flow itself is built later; only the tables exist for now.

internal class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> b)
    {
        b.ToTable("subscriptions", t =>
        {
            t.HasCheckConstraint("ck_subscriptions_status", "status IN ('active','past_due','cancelled','expired')");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        b.Property(x => x.Status).HasMaxLength(16).IsRequired();
        b.Property(x => x.Provider).HasMaxLength(20).HasDefaultValue("razorpay");
        b.Property(x => x.ProviderSubscriptionId).HasMaxLength(100).IsRequired();
        b.Property(x => x.CancelAtPeriodEnd).HasDefaultValue(false);
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");

        b.HasIndex(x => x.ProviderSubscriptionId).IsUnique();
        b.HasIndex(x => x.UserId);
        b.HasIndex(x => new { x.Status, x.CurrentPeriodEnd });

        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Plan>().WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        var statuses = string.Join(", ", PaymentStatus.All.Select(s => $"'{s}'"));
        b.ToTable("payments", t =>
        {
            t.HasCheckConstraint("ck_payments_amount_paise", "amount_paise >= 0");
            t.HasCheckConstraint("ck_payments_status", $"status IN ({statuses})");
        });
        b.Property(x => x.FailureCode).HasMaxLength(100);
        b.Property(x => x.FailureReason).HasMaxLength(500);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        b.Property(x => x.ProviderPaymentId).HasMaxLength(100).IsRequired();
        b.Property(x => x.ProviderSubscriptionId).HasMaxLength(100);
        b.Property(x => x.Email).HasMaxLength(320);
        b.Property(x => x.Currency).HasColumnType("char(3)").HasDefaultValue("INR");
        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.Property(x => x.RawPayload).HasColumnType("jsonb");
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");

        // Makes webhook handling idempotent.
        b.HasIndex(x => x.ProviderPaymentId).IsUnique();

        b.HasOne<Subscription>().WithMany().HasForeignKey(x => x.SubscriptionId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class WebhookEventConfiguration : IEntityTypeConfiguration<WebhookEvent>
{
    public void Configure(EntityTypeBuilder<WebhookEvent> b)
    {
        var statuses = string.Join(", ", WebhookEventStatus.All.Select(s => $"'{s}'"));
        b.ToTable("webhook_events", t => t.HasCheckConstraint("ck_webhook_events_status", $"status IN ({statuses})"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasMaxLength(100);
        b.Property(x => x.ReceivedAt).HasDefaultValueSql("now()");
        b.Property(x => x.EventType).HasMaxLength(60);
        b.Property(x => x.PaymentId).HasMaxLength(100);
        // Rows from before this column are events that were applied.
        b.Property(x => x.Status).HasMaxLength(12).IsRequired().HasDefaultValue(WebhookEventStatus.Processed);
        b.Property(x => x.Attempts).HasDefaultValue((short)0);
        b.Property(x => x.Note).HasMaxLength(500);

        b.HasIndex(x => x.PaymentId); // every event of one payment, for an admin
    }
}

internal class PaymentRefundConfiguration : IEntityTypeConfiguration<PaymentRefund>
{
    public void Configure(EntityTypeBuilder<PaymentRefund> b)
    {
        var statuses = string.Join(", ", RefundStatus.All.Select(s => $"'{s}'"));
        b.ToTable("payment_refunds", t =>
        {
            t.HasCheckConstraint("ck_payment_refunds_amount_paise", "amount_paise >= 0");
            t.HasCheckConstraint("ck_payment_refunds_status", $"status IN ({statuses})");
        });

        b.HasKey(x => x.ProviderRefundId);
        b.Property(x => x.ProviderRefundId).HasMaxLength(100);
        b.Property(x => x.ProviderPaymentId).HasMaxLength(100).IsRequired();
        b.Property(x => x.Currency).HasColumnType("char(3)").HasDefaultValue("INR");
        b.Property(x => x.Status).HasMaxLength(12).IsRequired();
        b.Property(x => x.Speed).HasMaxLength(20);
        b.Property(x => x.RawPayload).HasColumnType("jsonb");
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");

        b.HasIndex(x => x.ProviderPaymentId); // refunds of a payment, also before the payment is known
        b.HasIndex(x => x.PaymentId);

        b.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal class AdminAlertConfiguration : IEntityTypeConfiguration<AdminAlert>
{
    public void Configure(EntityTypeBuilder<AdminAlert> b)
    {
        b.ToTable("admin_alerts");

        b.HasKey(x => x.Id);
        b.Property(x => x.Key).HasMaxLength(200).IsRequired();
        b.Property(x => x.Subject).HasMaxLength(300).IsRequired();
        b.Property(x => x.SentAt).HasDefaultValueSql("now()");

        b.HasIndex(x => x.Key).IsUnique(); // the claim: one email per problem
        b.HasIndex(x => x.SentAt);
    }
}

internal class AppLimitConfiguration : IEntityTypeConfiguration<AppLimit>
{
    public void Configure(EntityTypeBuilder<AppLimit> b)
    {
        b.ToTable("app_limits", t => t.HasCheckConstraint("ck_app_limits_value", "value >= 0"));
        b.HasKey(x => x.Key);
        b.Property(x => x.Key).HasMaxLength(50);
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
    }
}

internal class OtpChallengeConfiguration : IEntityTypeConfiguration<OtpChallenge>
{
    public void Configure(EntityTypeBuilder<OtpChallenge> b)
    {
        var purposes = string.Join(", ", OtpPurposes.All.Select(p => $"'{p}'"));
        b.ToTable("otp_challenges", t =>
        {
            t.HasCheckConstraint("ck_otp_challenges_purpose", $"purpose IN ({purposes})");
            t.HasCheckConstraint("ck_otp_challenges_attempts", "attempts_left >= 0");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        b.Property(x => x.Purpose).HasMaxLength(30).IsRequired();
        b.Property(x => x.CodeHash).IsRequired();
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");

        b.HasIndex(x => new { x.UserId, x.Purpose, x.CreatedAt }).IsDescending(false, false, true);
        b.HasIndex(x => x.ExpiresAt); // the cleanup

        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("audit_log");

        b.HasKey(x => x.Id);
        b.Property(x => x.Action).HasMaxLength(100).IsRequired();
        b.Property(x => x.EntityType).HasMaxLength(50).IsRequired();
        b.Property(x => x.EntityId).HasMaxLength(64).IsRequired();
        b.Property(x => x.BeforeJson).HasColumnType("jsonb");
        b.Property(x => x.AfterJson).HasColumnType("jsonb");
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");

        b.HasIndex(x => new { x.EntityType, x.EntityId, x.CreatedAt }).IsDescending(false, false, true);

        b.HasOne<User>().WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.SetNull);
    }
}
