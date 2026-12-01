using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace PCConsole.Core.Connectivity;

public record NetworkInterfaceCandidate(
    string Name,
    string Description,
    NetworkInterfaceType InterfaceType,
    bool IsUp,
    bool HasIpv4Gateway,
    IReadOnlyList<IPAddress> IPv4Addresses
);

/// <summary>
/// Enumerates usable private IPv4 addresses across real Ethernet and Wi-Fi adapters,
/// filtering out loopback, APIPA, and irrelevant virtual/pseudo network interfaces.
/// </summary>
public static class NetworkAddressResolver
{
    private static readonly string[] ExcludedAdapterKeywords =
    [
        "hyper-v",
        "vethernet",
        "vmware",
        "virtualbox",
        "vbox",
        "wsl",
        "loopback",
        "bluetooth",
        "teredo",
        "isatap",
        "6to4",
        "npcap",
        "tap-windows",
        "wintun",
        "kernel debug",
        "pseudo",
        "virtual"
    ];

    public static IReadOnlyList<string> GetUsablePrivateIPv4Addresses()
    {
        try
        {
            var candidates = new List<NetworkInterfaceCandidate>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                bool isUp = ni.OperationalStatus == OperationalStatus.Up;
                if (!isUp) continue;

                var ipProps = ni.GetIPProperties();
                bool hasGateway = ipProps.GatewayAddresses.Any(g =>
                    g.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !IPAddress.IsLoopback(g.Address) &&
                    !IPAddress.Any.Equals(g.Address));

                var ipv4List = ipProps.UnicastAddresses
                    .Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(u => u.Address)
                    .ToList();

                candidates.Add(new NetworkInterfaceCandidate(
                    Name: ni.Name,
                    Description: ni.Description,
                    InterfaceType: ni.NetworkInterfaceType,
                    IsUp: isUp,
                    HasIpv4Gateway: hasGateway,
                    IPv4Addresses: ipv4List
                ));
            }

            return GetUsablePrivateIPv4Addresses(candidates);
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    public static IReadOnlyList<string> GetUsablePrivateIPv4Addresses(IEnumerable<NetworkInterfaceCandidate> candidates)
    {
        return candidates
            .Where(c => c.IsUp)
            .Where(c => !IsIrrelevantVirtualAdapter(c.Name, c.Description, c.InterfaceType))
            .OrderByDescending(c => c.HasIpv4Gateway)
            .ThenBy(c => InterfacePriority(c.InterfaceType))
            .SelectMany(c => c.IPv4Addresses)
            .Where(IsUsablePrivateIPv4)
            .Select(ip => ip.ToString())
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    public static bool IsIrrelevantVirtualAdapter(string? name, string? description, NetworkInterfaceType interfaceType)
    {
        if (interfaceType == NetworkInterfaceType.Loopback || interfaceType == NetworkInterfaceType.Tunnel)
        {
            return true;
        }

        string combined = $"{name} {description}";
        foreach (var keyword in ExcludedAdapterKeywords)
        {
            if (combined.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsUsablePrivateIPv4(IPAddress? address)
    {
        if (address == null || address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        if (IPAddress.IsLoopback(address) || IPAddress.Any.Equals(address) || IPAddress.None.Equals(address))
        {
            return false;
        }

        byte[] bytes = address.GetAddressBytes();
        if (bytes.Length != 4) return false;

        // Exclude APIPA (169.254.0.0/16)
        if (bytes[0] == 169 && bytes[1] == 254)
        {
            return false;
        }

        // RFC 1918 private ranges:
        // 10.0.0.0/8
        if (bytes[0] == 10) return true;
        // 172.16.0.0/12
        if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return true;
        // 192.168.0.0/16
        if (bytes[0] == 192 && bytes[1] == 168) return true;

        return false;
    }

    private static int InterfacePriority(NetworkInterfaceType type) => type switch
    {
        NetworkInterfaceType.Ethernet or
        NetworkInterfaceType.GigabitEthernet or
        NetworkInterfaceType.FastEthernetT or
        NetworkInterfaceType.FastEthernetFx => 0,
        NetworkInterfaceType.Wireless80211 => 1,
        _ => 2
    };
}
