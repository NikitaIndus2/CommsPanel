using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace CommsPanel;

internal sealed record HappConnection(string Text, bool Active);

internal sealed class HappStatus : IDisposable
{
    private readonly CancellationTokenSource stop = new();
    public event Action<HappConnection>? Changed;
    public void Start() => _ = MonitorAsync();
    private async Task MonitorAsync()
    {
        while (!stop.IsCancellationRequested) {
            try { var result = await Task.Run(() => ReadAsync(stop.Token), stop.Token); if (!stop.IsCancellationRequested) Changed?.Invoke(result); }
            catch (OperationCanceledException) { return; }
            catch { Changed?.Invoke(new("Happ · статус недоступен", false)); }
            try { await Task.Delay(4000, stop.Token); } catch (OperationCanceledException) { return; }
        }
    }
    internal static async Task<HappConnection> ReadAsync(CancellationToken token)
    {
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcessesByName("Happ")) using (p) { try { string? path = p.MainModule?.FileName; if (path is not null) directories.Add(Path.GetDirectoryName(path)!); } catch { } }
        if (directories.Count == 0) return new("Happ · приложение закрыто", false);
        var engines = new HashSet<uint>();
        foreach (string process in new[] { "xray", "sing-box" }) foreach (var p in Process.GetProcessesByName(process)) using (p) {
            try { string? path = p.MainModule?.FileName; if (path is not null && directories.Any(d => path.StartsWith(d + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))) engines.Add((uint)p.Id); } catch { }
        }
        if (engines.Count == 0) return new("Happ · подключение выключено", false);
        foreach (int port in ListeningPorts(engines)) {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(600);
            using var client = new TcpClient();
            try {
                await client.ConnectAsync(IPAddress.Loopback, port, timeout.Token);
                var stream = client.GetStream();
                await stream.WriteAsync(new byte[] { 5, 1, 0 }, timeout.Token);
                byte[] response = new byte[2]; await stream.ReadExactlyAsync(response, timeout.Token);
                if (response[0] == 5) return new("Happ · прокси отвечает", true);
            } catch (OperationCanceledException) when (!token.IsCancellationRequested) { } catch (IOException) { } catch (SocketException) { }
        }
        return new("Happ · ядро работает, статус ?", false);
    }
    private static IEnumerable<int> ListeningPorts(HashSet<uint> processes)
    {
        int size = 0; GetExtendedTcpTable(IntPtr.Zero, ref size, true, 2, 3, 0);
        if (size <= 0) return [];
        IntPtr table = Marshal.AllocHGlobal(size);
        try {
            if (GetExtendedTcpTable(table, ref size, true, 2, 3, 0) != 0) return [];
            int count = Marshal.ReadInt32(table); var ports = new List<int>();
            for (int i = 0; i < count; i++) {
                var row = Marshal.PtrToStructure<TcpRow>(IntPtr.Add(table, 4 + i * Marshal.SizeOf<TcpRow>()));
                if (!processes.Contains(row.Pid) || row.State != 2 || row.LocalAddress != 0x0100007f) continue;
                int port = (int)(((row.LocalPort & 0xff) << 8) | ((row.LocalPort >> 8) & 0xff));
                if (port > 0) ports.Add(port);
            }
            return ports.Distinct().OrderBy(p => p).Take(8).ToArray();
        } finally { Marshal.FreeHGlobal(table); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct TcpRow { public uint State, LocalAddress, LocalPort, RemoteAddress, RemotePort, Pid; }
    [DllImport("iphlpapi.dll")] private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, uint family, int tableClass, uint reserved);
    public void Dispose() => stop.Cancel();
}

internal sealed class HappBadge : Form
{
    private readonly Label text = Ui.Label("Happ · проверка…", 9, Ui.Muted);
    private readonly Preferences prefs;
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x00000080; return p; } }
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wparam, IntPtr lparam);
    public HappBadge(Preferences prefs)
    {
        OverlayInput.Register(this);
        this.prefs = prefs; Text = "Happ status"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        BackColor = Ui.Panel; Size = new(245, 33); StartPosition = FormStartPosition.Manual;
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0,0,1280,720);
        var desired = new Rectangle(prefs.HappX, prefs.HappY, Width, Height);
        Location = prefs.HappX >= 0 && Screen.AllScreens.Any(s => s.WorkingArea.Contains(desired)) ? desired.Location : new(area.Right-Width-18, area.Top+14);
        text.Dock = DockStyle.Fill; text.Padding = new(10,0,4,0); text.Cursor = Cursors.SizeAll; Controls.Add(text); Ui.Rounded(this, 7);
        text.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0x00A1, (IntPtr)2, IntPtr.Zero); } };
        ResizeEnd += (_, _) => { prefs.HappX = Left; prefs.HappY = Top; LocalSettings.Save(prefs); };
    }
    public void UpdateStatus(HappConnection state) { text.Text = state.Text; text.ForeColor = state.Active ? Ui.TeamSpeak : Ui.Muted; }
}
