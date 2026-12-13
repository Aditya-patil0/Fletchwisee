namespace JobAlert.Api.Billing;

public static class BillingSetup
{
    public static IServiceCollection AddBilling(this IServiceCollection services)
    {
        services.AddScoped<BillingService>();
        return services;
    }
}
