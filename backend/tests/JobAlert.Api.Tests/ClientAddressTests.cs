using System.Net;
using JobAlert.Api.Auth;
using Microsoft.AspNetCore.Http;

namespace JobAlert.Api.Tests;

/// <summary>The proxy settings, and how a client's address is read. See ClientAddress.cs.</summary>
public class ClientAddressTests
{
    [Theory]
    [InlineData("172.16.0.0/12, fd00::/8", 2, true)]
    [InlineData("", 1, true)]
    [InlineData("nginx", 1, false)]
    [InlineData("172.16.0.0/12", 0, false)]
    public void Proxy_settings_are_checked(string networks, int hops, bool valid) =>
        Assert.Equal(valid, new ProxyOptions { TrustedNetworks = networks, Hops = hops }.IsValid);

    [Theory]
    [InlineData("203.0.113.9", "::ffff:203.0.113.9", true)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff::9", true)] // the same /64 network
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)]
    public void Addresses_of_one_client_count_together(string first, string second, bool same)
    {
        static string Read(string address) =>
            new DefaultHttpContext { Connection = { RemoteIpAddress = IPAddress.Parse(address) } }.GetClientAddress();
        Assert.Equal(same, Read(first) == Read(second));
    }
}
