using System.Net.Sockets;
using Microsoft.AspNetCore.HttpOverrides;

namespace JobAlert.Api.Auth;

/// <summary>
/// Bound from the "Proxy" config section. Says which proxies may tell us the client's address in X-Forwarded-For.
/// </summary>
public class ProxyOptions
{
    public const string SectionName = "Proxy";

    /// <summary>
    /// Comma-separated networks the proxies connect from, for example "172.16.0.0/12". The header is ignored when
    /// it comes from anywhere else. Empty means only this computer.
    /// </summary>
    public string TrustedNetworks { get; set; } = string.Empty;

    /// <summary>The number of proxies in front of the API: 1 for nginx, 2 with a load balancer before it.</summary>
    public int Hops { get; set; } = 1;

    public IEnumerable<string> Networks =>
        TrustedNetworks.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public bool IsValid => Hops >= 1 && Networks.All(n => IPNetwork.TryParse(n, out _));
}

public static class ClientAddress
{
    public static IServiceCollection AddClientAddress(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ProxyOptions>()
            .Bind(configuration.GetSection(ProxyOptions.SectionName))
            .Validate(o => o.IsValid,
                "Proxy:TrustedNetworks must be comma-separated networks such as 172.16.0.0/12, and Proxy:Hops at least 1.")
            .ValidateOnStart();
        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<Microsoft.Extensions.Options.IOptions<ProxyOptions>>((headers, proxy) =>
            {
                headers.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
                headers.ForwardLimit = proxy.Value.Hops;
                // Added to the defaults, which trust only this computer.
                foreach (var network in proxy.Value.Networks) headers.KnownNetworks.Add(IPNetwork.Parse(network));
            });
        return services;
    }

    /// <summary>
    /// The client's address, for counting its requests. For IPv6 only the network part, because one client
    /// usually has a whole /64 network of addresses to choose from.
    /// </summary>
    public static string GetClientAddress(this HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;
        if (address is null) return "unknown";
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? Convert.ToHexString(address.GetAddressBytes().AsSpan(0, 8))
            : address.ToString();
    }
}
