using System.Net;
using Makaretu.Dns;
using Xunit;

namespace PCConsole.Tests;

public class MdnsTypeTest
{
    [Fact]
    public void TestMakaretuServiceProfile()
    {
        using var mdns = new MulticastService();
        using var sd = new ServiceDiscovery(mdns);

        var profile = new ServiceProfile("PCConsole-TestHost", "_pcconsole._tcp", 48920);
        profile.AddProperty("version", "1.0");
        profile.AddProperty("tls", "true");
        profile.AddProperty("fingerprint", "AA:BB:CC:DD:EE");
        profile.AddProperty("host", Environment.MachineName);

        Assert.Equal("PCConsole-TestHost", profile.InstanceName.ToString());
        var srv = profile.Resources.OfType<SRVRecord>().First();
        Assert.Equal(48920, srv.Port);
        Assert.Contains("version=1.0", profile.Resources.OfType<TXTRecord>().First().Strings);
    }
}
