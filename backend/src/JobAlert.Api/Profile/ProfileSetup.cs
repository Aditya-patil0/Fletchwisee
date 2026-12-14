namespace JobAlert.Api.Profile;

public static class ProfileSetup
{
    public static IServiceCollection AddProfile(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<EncryptionOptions>()
            .Bind(configuration.GetSection(EncryptionOptions.SectionName))
            .Validate(o => o.HasUsableKey,
                "Set Encryption__Key to 32 random bytes in base64, for example from: openssl rand -base64 32")
            .ValidateOnStart();
        services.AddSingleton<PhoneProtector>();
        services.AddScoped<DashboardReader>();
        services.AddScoped<ProfileWriter>();
        services.AddScoped<OnDemandAlerts>();
        return services;
    }
}
