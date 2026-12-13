using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace TURZX.StarCitizen.Web;

/// <summary>
/// Lets in only devices from private home networks: either the networks entered at the console
/// (e.g. 192.168.1.0/24) or, when none are entered, the subnets of this PC's network adapters.
/// Only private ranges count (10.0.0.0/8, 172.16.0.0/12, 192.168.0.0/16, IPv6 fc00::/7): public internet
/// addresses, 127.x / localhost, 0.0.0.0, 169.254.x and the like are always refused, also as an entry.
/// Exception: 127.0.0.1 (this PC itself) is always let in, so the page can be opened on the PC too.
/// The adapters are re-read every 30 seconds, so a new Wi-Fi or DHCP address is picked up.
/// </summary>
internal sealed partial class LanFilter
{
    private static readonly (IPAddress Net, int Prefix)[] PrivateRanges =
    [
        (IPAddress.Parse("10.0.0.0"), 8),
        (IPAddress.Parse("172.16.0.0"), 12),
        (IPAddress.Parse("192.168.0.0"), 16),
        (IPAddress.Parse("fc00::"), 7),
    ];

    private readonly Lock gate = new();
    private readonly Func<IReadOnlyList<(IPAddress Address, int Prefix)>> adapters;
    private IReadOnlyList<(IPAddress Address, int Prefix)> cached = [];
    private IReadOnlyList<(IPAddress Address, int Prefix)> manual = [];
    private DateTime readAt;

    internal LanFilter() : this(LocalNetworks) { }

    internal LanFilter(Func<IReadOnlyList<(IPAddress Address, int Prefix)>> adapters) => this.adapters = adapters;

    /// <summary>Networks entered by hand; empty = the adapters' own subnets (automatic).</summary>
    internal IReadOnlyList<(IPAddress Address, int Prefix)> Manual
    {
        get { lock (gate) return manual; }
        set { lock (gate) manual = value.Where(n => IsPrivate(n.Address, n.Prefix)).ToList(); }
    }

    /// <summary>The private subnets of this PC's adapters.</summary>
    internal IReadOnlyList<(IPAddress Address, int Prefix)> Adapters
    {
        get
        {
            lock (gate)
            {
                if (DateTime.UtcNow - readAt > TimeSpan.FromSeconds(30))
                {
                    try { cached = adapters().Where(n => IsPrivate(n.Address, n.Prefix)).ToList(); } catch (NetworkInformationException) { }
                    readAt = DateTime.UtcNow;
                }
                return cached;
            }
        }
    }

    /// <summary>The networks that are let in now.</summary>
    internal IReadOnlyList<(IPAddress Address, int Prefix)> Networks => Manual.Count > 0 ? Manual : Adapters;

    internal bool Allows(IPAddress remote)
    {
        if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
        if (remote.Equals(IPAddress.Loopback)) return true;   // 127.0.0.1 = this PC (Tobias, Dec 13); other 127.x stay refused
        if (!IsPrivate(remote, remote.AddressFamily == AddressFamily.InterNetwork ? 32 : 128)) return false;
        foreach ((IPAddress net, int prefix) in Networks)
            if (net.AddressFamily == remote.AddressFamily && SamePrefix(net, remote, prefix))
                return true;
        return false;
    }

    /// <summary>True when the whole network lies inside a private range (and is not 127.x, 0.x, 169.254.x …).</summary>
    internal static bool IsPrivate(IPAddress address, int prefix)
    {
        if (address.IsIPv4MappedToIPv6) { address = address.MapToIPv4(); prefix = Math.Max(0, prefix - 96); }
        foreach ((IPAddress range, int rangePrefix) in PrivateRanges)
            if (range.AddressFamily == address.AddressFamily && prefix >= rangePrefix && SamePrefix(range, address, rangePrefix))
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

    /// <summary>Longest network text that is read at all (4 entries "255.255.255.255/32, " and some spaces).</summary>
    internal const int MaxInput = 80;
    internal const int MaxEntries = 4;

    /// <summary>Only these characters can be typed for a network.</summary>
    internal static bool AllowedChar(char c) => c is (>= '0' and <= '9') or '.' or '/' or ',' or ' ';

    // Strictly xxx.xxx.xxx.xxx, optionally /nn or a mask xxx.xxx.xxx.xxx: 1-3 digits per part, nothing else.
    [System.Text.RegularExpressions.GeneratedRegex(@"^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})(?:/(\d{1,2})|\s+(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3}))?$")]
    private static partial System.Text.RegularExpressions.Regex Entry();

    /// <summary>
    /// Reads networks typed at the console, given with --network or kept in settings.json. Only IPv4 in the
    /// form xxx.xxx.xxx.xxx is taken, optionally with /nn or a mask (192.168.1.0/24, 192.168.1.0 255.255.255.0);
    /// a single address means only that device. Up to 4 entries, separated by commas; at most 80 characters.
    /// Empty or "auto" = automatic. Anything else, and every network that is not private, is refused with a reason.
    /// </summary>
    internal static bool TryParse(string? text, out List<(IPAddress Address, int Prefix)> networks, out string error)
    {
        networks = [];
        error = "";
        text = (text ?? "").Trim();
        if (text.Length == 0 || text.Equals("auto", StringComparison.OrdinalIgnoreCase)) return true;
        if (text.Length > MaxInput)
        {
            error = $"Zu lang (höchstens {MaxInput} Zeichen).";
            return false;
        }
        if (text.Any(c => !AllowedChar(c)))
        {
            error = "Nur Ziffern, Punkte, / und Komma erlaubt (Form xxx.xxx.xxx.xxx/nn).";
            return false;
        }
        string[] entries = text.Split(',', StringSplitOptions.TrimEntries);
        if (entries.Length > MaxEntries)
        {
            error = $"Höchstens {MaxEntries} Netze.";
            return false;
        }
        foreach (string raw in entries)
        {
            System.Text.RegularExpressions.Match m = Entry().Match(raw);
            if (!m.Success)
            {
                error = $"„{raw}“ hat nicht die Form xxx.xxx.xxx.xxx oder xxx.xxx.xxx.xxx/nn.";
                return false;
            }
            byte[] bytes = new byte[4];
            for (int i = 0; i < 4; i++)
            {
                int part = int.Parse(m.Groups[i + 1].Value, CultureInfo.InvariantCulture);
                if (part > 255)
                {
                    error = $"„{raw}“: {part} ist größer als 255.";
                    return false;
                }
                bytes[i] = (byte)part;
            }
            var address = new IPAddress(bytes);
            int prefix = 32;
            if (m.Groups[5].Success)
            {
                prefix = int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture);
                if (prefix is < 8 or > 32)
                {
                    error = $"/{prefix} geht nicht (erlaubt /8 bis /32).";
                    return false;
                }
            }
            else if (m.Groups[6].Success)
            {
                byte[] mask = new byte[4];
                for (int i = 0; i < 4; i++)
                {
                    int part = int.Parse(m.Groups[i + 6].Value, CultureInfo.InvariantCulture);
                    if (part > 255)
                    {
                        error = $"„{raw}“: Netzmaske {part} ist größer als 255.";
                        return false;
                    }
                    mask[i] = (byte)part;
                }
                if (MaskToPrefix(new IPAddress(mask)) is not { } fromMask || fromMask < 8)
                {
                    error = $"„{raw}“: ungültige Netzmaske.";
                    return false;
                }
                prefix = fromMask;
            }
            if (bytes[0] == 127)
            {
                error = "127.x ist nicht nötig: 127.0.0.1 (dieser PC) ist immer erlaubt.";
                return false;
            }
            if (!IsPrivate(address, prefix))
            {
                error = $"{raw} ist kein privates Heimnetz. Erlaubt sind nur 10.0.0.0/8, 172.16.0.0/12, 192.168.0.0/16 (und Teile davon), keine Internet-Adressen.";
                return false;
            }
            networks.Add((Network(address, prefix), prefix));
        }
        return true;
    }

    private static int? MaskToPrefix(IPAddress mask)
    {
        byte[] b = mask.GetAddressBytes();
        int prefix = 0;
        bool ended = false;
        foreach (byte x in b)
            for (int bit = 7; bit >= 0; bit--)
            {
                bool set = (x >> bit & 1) == 1;
                if (set && ended) return null;   // not a contiguous mask
                if (set) prefix++; else ended = true;
            }
        return prefix;
    }

    /// <summary>The network address: host bits cleared.</summary>
    internal static IPAddress Network(IPAddress address, int prefix)
    {
        byte[] b = address.GetAddressBytes();
        for (int i = 0; i < b.Length; i++)
        {
            int keep = Math.Clamp(prefix - i * 8, 0, 8);
            b[i] &= (byte)(0xFF << (8 - keep));
        }
        return new IPAddress(b);
    }

    internal static string Format((IPAddress Address, int Prefix) n) => $"{Network(n.Address, n.Prefix)}/{n.Prefix}";

    /// <summary>The unicast addresses and prefix lengths of all adapters that are up (no loopback, no tunnels).</summary>
    internal static IReadOnlyList<(IPAddress Address, int Prefix)> LocalNetworks()
    {
        var list = new List<(IPAddress, int)>();
        foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            foreach (UnicastIPAddressInformation info in nic.GetIPProperties().UnicastAddresses)
                if (info.Address.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6)
                    list.Add((info.Address, info.PrefixLength));
        }
        return list;
    }

    /// <summary>This PC's own IPv4 addresses inside the allowed networks, for the address to type on the tablet.</summary>
    internal IEnumerable<IPAddress> OwnIPv4()
    {
        IReadOnlyList<(IPAddress Address, int Prefix)> allowed = Networks;
        return Adapters.Select(n => n.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && allowed.Any(n => n.Address.AddressFamily == a.AddressFamily && SamePrefix(n.Address, a, n.Prefix)))
            .Distinct();
    }
}
