namespace JobAlert.Api.Admin;

public static class AdminSetup
{
    public static IServiceCollection AddAdmin(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<Otp.OtpOptions>(configuration.GetSection(Otp.OtpOptions.SectionName));
        services.AddScoped<Otp.OtpService>();
        services.AddScoped<AdminAudit>();
        services.AddScoped<CompanyAdmin>();
        services.AddScoped<RoleAdmin>();
        services.AddScoped<HealthAdmin>();
        services.AddScoped<UserAdmin>();
        services.AddScoped<UserExport>();
        services.AddScoped<PaymentSplitReader>();
        services.AddScoped<ActivityAdmin>();
        services.AddScoped<InsightsAdmin>();
        services.AddScoped<AdminActions>();
        services.AddScoped<PaymentAdmin>();
        services.AddScoped<LimitsAdmin>();
        services.AddScoped<JobSearchAdmin>();
        services.AddSingleton<KeyCodes>();
        services.AddScoped<ApiKeyAccess>();
        return services;
    }
}
