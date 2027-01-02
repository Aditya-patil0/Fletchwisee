namespace JobAlert.Api.Billing;

public static class BillingSetup
{
    public static IServiceCollection AddBilling(this IServiceCollection services)
    {
        services.AddScoped<PaymentEventHandlers>();
        services.AddScoped<RazorpayWebhook>();
        return services;
    }
}
