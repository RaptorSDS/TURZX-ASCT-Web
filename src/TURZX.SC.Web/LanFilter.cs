using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace TURZX.StarCitizen.Web;

/// <summary>
/// Lets in only this PC itself and devices in the same subnet as one of its network adapters
/// (e.g. 192.168.1.0/24); everything else (other subnets, VPN peers behind a router, the internet) is refused.
/// The adapters are re-read every 30 seconds, so a new Wi-Fi or a new DHCP address is picked up.
/// </summary>
internal sealed class LanFilter
{
    private readonly Lock gate = new();
    private readonly Func<IReadOnlyList<(IPAddress Address, int Prefix)>> networks;
    private IReadOnlyList<(IPAddress Address, int Prefix)> cached = [];
    private DateTime readAt;

    internal LanFilter() : this(LocalNetworks) { }

    internal LanFilter(Func<IReadOnlyList<(IPAddress Address, int Prefix)>> networks) => this.networks = networks;

    internal IReadOnlyList<(IPAddress Address, int Prefix)> Networks
    {
        get
        {
            lock (gate)
            {
                if (DateTime.UtcNow - readAt > TimeSpan.FromSeconds(30))
                {
                    try { cached = networks(); } catch (NetworkInformationException) { }
                    readAt = DateTime.UtcNow;
                }
                return cached;
            }
        }
    }

    internal bool Allows(IPAddress remote)
    {
        if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
        if (IPAddress.IsLoopback(remote)) return true;
        foreach ((IPAddress local, int prefix) in Networks)
            if (local.AddressFamily == remote.AddressFamily && SamePrefix(local, remote, prefix))
                return true;
        return false;
    }

    internal static bool SamePrefix(IPAddress a, IPAddress b, int prefix)
    {
        byte[] x = a.GetAddressBytes(), y = b.GetAddressBytes();
        if (x.Length != y.Length || prefix <= 0) return false;   // prefix 0 would be "everything"
        prefix = Math.Min(prefix, x.Length * 8);
        int whole = prefix / 8, rest = prefix % 8;
        for (int i = 0; i < whole; i++)
            if (x[i] != y[i]) return false;
        if (rest == 0) return true;
        int mask = 0xFF << (8 - rest) & 0xFF;
        return (x[whole] & mask) == (y[whole] & mask);
    }

    /// <summary>The unicast addresses and prefix lengths of all adapters that are up (no loopback, no tunnels).</summary>
    internal static IReadOnlyList<(IPAddress Address, int Prefix)> LocalNetworks()
    {
        var list = new List<(IPAddress, int)>();
        foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            foreach (UnicastIPAddressInformation info in nic.GetIPProperties().UnicastAddresses)
            {
                IPAddress address = info.Address;
                int prefix = info.PrefixLength;
                if (address.AddressFamily == AddressFamily.InterNetwork)
                {
                    // 169.254.x.x (no DHCP) and a /0 to /7 net would open far too much.
                    if (address.GetAddressBytes() is [169, 254, ..] || prefix < 8) continue;
                    list.Add((address, prefix));
                }
                else if (address.AddressFamily == AddressFamily.InterNetworkV6 && !address.IsIPv6LinkLocal && prefix >= 48)
                    list.Add((address, prefix));
            }
        }
        return list;
    }

    /// <summary>The IPv4 addresses of this PC, for the address to type on the tablet.</summary>
    internal IEnumerable<IPAddress> OwnIPv4() =>
        Networks.Select(n => n.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork).Distinct();
}
