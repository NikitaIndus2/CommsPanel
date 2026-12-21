using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CommsPanel;

internal sealed class Preferences
{
    public int X { get; set; } = -1;
    public int Y { get; set; } = -1;
    public int Width { get; set; } = 620;
    public int Height { get; set; } = 460;
    public bool Topmost { get; set; } = true;
    public bool Popups { get; set; } = true;
    public bool ShowEmptyChannels { get; set; } = true;
    public bool ShowTeamSpeakMembers { get; set; } = true;
    public bool ShowChannelCounts { get; set; } = true;
    public bool ShowChannelSpacers { get; set; } = true;
    public int ChannelTreeWidth { get; set; } = 275;
    public string Theme { get; set; } = "professional";
    public bool HappBadge { get; set; } = true;
    public int HappX { get; set; } = -1;
    public int HappY { get; set; } = -1;
    public List<SavedWebsite> Websites { get; set; } = [new() { Name = "GTAW MDC", Url = "https://mdc.gtaw.io/" }];
}

internal sealed class SavedWebsite
{
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public override string ToString() => Name;
}

internal static class LocalSettings
{
    private static string? testRoot;
    public static string Root => testRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CommsPanel");
    public static void UseTestRoot(string root) => testRoot = Path.GetFullPath(root);
    private static string PrefFile => Path.Combine(Root, "settings.json");
    private static string KeyFile => Path.Combine(Root, "ts3-key.bin");
    public static Preferences Load() { try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(PrefFile)) ?? new(); } catch { return new(); } }
    public static void Save(Preferences p) { try { Directory.CreateDirectory(Root); File.WriteAllText(PrefFile, JsonSerializer.Serialize(p)); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    public static string ReadKey() { try { return Transform(File.ReadAllBytes(KeyFile), false) is byte[] data ? Encoding.UTF8.GetString(data) : ""; } catch { return ""; } }
    public static string FindClientQueryKey()
    {
        try {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TS3Client", "clientquery.ini");
            foreach (string line in File.ReadLines(path)) {
                int equals = line.IndexOf('=');
                if (equals < 0 || !line[..equals].Trim().Equals("api_key", StringComparison.OrdinalIgnoreCase)) continue;
                string candidate = line[(equals + 1)..].Trim();
                return QueryProtocol.ValidKey(candidate) ? candidate : "";
            }
        } catch { }
        return "";
    }
    public static void SaveKey(string? key)
    {
        if (key is null) { if (File.Exists(KeyFile)) File.Delete(KeyFile); return; }
        Directory.CreateDirectory(Root);
        byte[] raw = Encoding.UTF8.GetBytes(key);
        try { File.WriteAllBytes(KeyFile, Transform(raw, true)); } finally { CryptographicOperations.ZeroMemory(raw); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Blob { public int Size; public IntPtr Data; }
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref Blob input, string description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
    private static byte[] Transform(byte[] data, bool protect)
    {
        var input = new Blob { Size = data.Length, Data = Marshal.AllocHGlobal(data.Length) };
        Blob output = default;
        try {
            Marshal.Copy(data, 0, input.Data, data.Length);
            bool ok = protect ? CryptProtectData(ref input, "CommsPanel TS3", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output)
                              : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output);
            if (!ok) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            byte[] result = new byte[output.Size]; Marshal.Copy(output.Data, result, 0, result.Length); return result;
        } finally {
            if (input.Data != IntPtr.Zero) { for (int i = 0; i < input.Size; i++) Marshal.WriteByte(input.Data, i, 0); Marshal.FreeHGlobal(input.Data); }
            if (output.Data != IntPtr.Zero) { for (int i = 0; i < output.Size; i++) Marshal.WriteByte(output.Data, i, 0); LocalFree(output.Data); }
        }
    }
}
