using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TURZX.StarCitizen.Web;

/// <summary>
/// The access tokens: a few slots, each with an 8-digit token made at the console. A token is entered once on a
/// tablet; that tablet then gets its own session cookie and stays logged in until the token is deleted at the console.
/// One token = one tablet: entering the same token on another tablet moves it there. At most
/// <see cref="MaxClients"/> tablets may watch at the same time. Kept in tokens.json (only a hash of each session).
/// </summary>
internal sealed class TokenStore
{
    /// <summary>A tablet counts as connected while it asked for a picture within this time.</summary>
    internal static readonly TimeSpan ActiveWindow = TimeSpan.FromSeconds(20);

    private readonly Lock gate = new();
    private readonly string? file;
    private readonly Slot?[] slots;
    private readonly Dictionary<string, Failures> failures = [];
    private DateTime globalWindow;
    private int globalFailures;

    internal int MaxClients { get; }
    internal int SlotCount => slots.Length;

    /// <summary>Raised when the list shown at the console changed (token made, used, deleted).</summary>
    internal event Action? Changed;

    internal TokenStore(string? file, int slotCount = 4, int maxClients = 3)
    {
        this.file = file;
        slots = new Slot?[Math.Clamp(slotCount, 1, 9)];
        MaxClients = Math.Clamp(maxClients, 1, slots.Length);
        Load();
    }

    internal sealed class Slot
    {
        public string Token { get; set; } = "";
        public DateTime Created { get; set; }
        /// <summary>SHA-256 of the session cookie of the tablet that uses this token (null = not used yet).</summary>
        public string? SessionHash { get; set; }
        public string? LastIp { get; set; }
        public DateTime? LastLogin { get; set; }
        [System.Text.Json.Serialization.JsonIgnore] public DateTime LastSeen { get; set; }
    }

    private sealed class Failures
    {
        public int Count;
        public DateTime LockedUntil;
    }

    private sealed class Saved
    {
        public List<Slot?> Slots { get; set; } = [];
    }

    internal readonly record struct SlotView(int Number, string? Token, DateTime Created, bool Used, string? LastIp, DateTime LastSeen, bool Active);

    internal IReadOnlyList<SlotView> List()
    {
        lock (gate)
        {
            DateTime now = DateTime.UtcNow;
            return slots.Select((s, i) => s is null
                ? new SlotView(i + 1, null, default, false, null, default, false)
                : new SlotView(i + 1, s.Token, s.Created, s.SessionHash is not null, s.LastIp, s.LastSeen, now - s.LastSeen < ActiveWindow)).ToList();
        }
    }

    /// <summary>A new token in the first free slot, or null when all slots are taken.</summary>
    internal (int Number, string Token)? Create()
    {
        (int, string)? made;
        lock (gate)
        {
            int index = Array.IndexOf(slots, null);
            if (index < 0) return null;
            string token;
            do token = RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8");
            while (slots.Any(s => s?.Token == token));
            slots[index] = new Slot { Token = token, Created = DateTime.UtcNow };
            Save();
            made = (index + 1, token);
        }
        Changed?.Invoke();
        return made;
    }

    /// <summary>Deletes the token in slot <paramref name="number"/> (1-based); its tablet is logged out at once.</summary>
    internal bool Delete(int number)
    {
        lock (gate)
        {
            if (number < 1 || number > slots.Length || slots[number - 1] is null) return false;
            slots[number - 1] = null;
            Save();
        }
        Changed?.Invoke();
        return true;
    }

    internal enum LoginResult { Ok, Wrong, Locked, Full }

    /// <summary>Checks a token typed on a tablet; on success returns the new session cookie value.</summary>
    internal (LoginResult Result, string? Session, int Slot) Login(string typed, IPAddress from)
    {
        string digits = new(typed.Where(char.IsAsciiDigit).ToArray());
        string ip = from.ToString();
        DateTime now = DateTime.UtcNow;
        (LoginResult, string?, int) result;
        lock (gate)
        {
            // Brute force: 5 wrong tries from one address lock it for a minute (then doubling, up to an hour),
            // and more than 20 wrong tries a minute from anywhere lock every login for that minute.
            failures.TryGetValue(ip, out Failures? f);
            if (f is not null && f.LockedUntil > now) return (LoginResult.Locked, null, 0);
            if (now - globalWindow > TimeSpan.FromMinutes(1)) { globalWindow = now; globalFailures = 0; }
            if (globalFailures >= 20) return (LoginResult.Locked, null, 0);

            int index = digits.Length == 8 ? Array.FindIndex(slots, s => s is not null && Same(s.Token, digits)) : -1;
            if (index < 0)
            {
                f ??= failures[ip] = new Failures();
                f.Count++;
                globalFailures++;
                if (f.Count % 5 == 0)
                    f.LockedUntil = now + TimeSpan.FromMinutes(Math.Min(60, 1 << Math.Min(6, f.Count / 5 - 1)));
                return (LoginResult.Wrong, null, 0);
            }
            failures.Remove(ip);
            Slot slot = slots[index]!;
            int othersActive = slots.Count(s => s is not null && s != slot && now - s.LastSeen < ActiveWindow);
            if (othersActive >= MaxClients) return (LoginResult.Full, null, index + 1);

            string session = Base64Url(RandomNumberGenerator.GetBytes(32));
            slot.SessionHash = Hash(session);   // a tablet that had this token before is logged out
            slot.LastIp = ip;
            slot.LastLogin = now;
            slot.LastSeen = now;
            Save();
            result = (LoginResult.Ok, session, index + 1);
        }
        Changed?.Invoke();
        return result;
    }

    internal enum Access { Ok, Unknown, Full }

    /// <summary>Checks a session cookie on each request; marks the tablet as connected.</summary>
    internal (Access Access, int Slot) Check(string? session, IPAddress from)
    {
        if (string.IsNullOrEmpty(session) || session.Length > 100) return (Access.Unknown, 0);
        string hash = Hash(session);
        bool wasIdle;
        int number;
        lock (gate)
        {
            int index = Array.FindIndex(slots, s => s?.SessionHash is { } h && Same(h, hash));
            if (index < 0) return (Access.Unknown, 0);
            Slot slot = slots[index]!;
            DateTime now = DateTime.UtcNow;
            wasIdle = now - slot.LastSeen >= ActiveWindow;
            if (wasIdle && slots.Count(s => s is not null && s != slot && now - s.LastSeen < ActiveWindow) >= MaxClients)
                return (Access.Full, index + 1);
            slot.LastSeen = now;
            slot.LastIp = from.ToString();
            number = index + 1;
        }
        if (wasIdle) Changed?.Invoke();
        return (Access.Ok, number);
    }

    internal void Logout(string? session)
    {
        if (string.IsNullOrEmpty(session)) return;
        string hash = Hash(session);
        lock (gate)
        {
            Slot? slot = slots.FirstOrDefault(s => s?.SessionHash is { } h && Same(h, hash));
            if (slot is null) return;
            slot.SessionHash = null;
            slot.LastSeen = default;
            Save();
        }
        Changed?.Invoke();
    }

    /// <summary>True when some tablet went quiet since the last call (for the console list).</summary>
    internal bool AnyWentIdle(ref int lastActive)
    {
        int now;
        lock (gate)
        {
            DateTime t = DateTime.UtcNow;
            now = slots.Count(s => s is not null && t - s.LastSeen < ActiveWindow);
        }
        bool changed = now != lastActive;
        lastActive = now;
        return changed;
    }

    private static bool Same(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));

    private static string Hash(string session) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(session)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private void Load()
    {
        if (file is null || !File.Exists(file)) return;
        try
        {
            Saved? saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(file));
            if (saved is null) return;
            for (int i = 0; i < slots.Length && i < saved.Slots.Count; i++)
                if (saved.Slots[i] is { Token.Length: 8 } s && s.Token.All(char.IsAsciiDigit))
                    slots[i] = s;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
    }

    private void Save()
    {
        if (file is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            string tmp = file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(new Saved { Slots = [.. slots] }, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
