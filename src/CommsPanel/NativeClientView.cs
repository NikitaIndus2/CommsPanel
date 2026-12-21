using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CommsPanel;

internal sealed class NativeClientView : Panel
{
    private readonly int service;
    private readonly Label status = Ui.Label("Проверка…", 9, Ui.Muted);
    private readonly Label connection = Ui.Label("Уведомления Windows", 8.5f, Ui.Muted);
    private readonly ListBox list = new() { Dock = DockStyle.Fill, BackColor = Ui.Bg, ForeColor = Ui.Text, BorderStyle = BorderStyle.None, Font = Ui.Font(10), IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 59 };
    private readonly Button reply = Ui.Button("Ответить в приложении ↗", true);
    private readonly Button microphone = Ui.Button("Микрофон ↺");
    private readonly Label micFeedback = Ui.Label("Статус микрофона неизвестен", 8, Ui.Muted);
    private readonly TextBox draft = new() { Dock = DockStyle.Fill, Font = Ui.Font(10), BackColor = Ui.Raised, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "Черновик ответа (необязательно)" };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 3000 };
    public event Action<int, string>? ReplyRequested;
    public event Action<int, string>? StatusChanged;
    public string Diagnostic => $"{status.Text}; hwnd={NativeWindow.Find(service) != IntPtr.Zero}; {connection.Text}";

    public NativeClientView(int service)
    {
        this.service = service; Dock = DockStyle.Fill; BackColor = Ui.Bg;
        var header = new Panel { Dock = DockStyle.Top, Height = 68, Padding = new(12), BackColor = Ui.Panel };
        var title = Ui.Label(Ui.ServiceName(service), 12, Ui.Text, FontStyle.Bold); title.SetBounds(14, 5, 210, 26);
        status.SetBounds(14, 31, 240, 26); status.AutoEllipsis = true;
        connection.SetBounds(260, 31, 220, 26); connection.AutoEllipsis = true; connection.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        header.Controls.AddRange([title, status, connection]);
        if (service == 1) {
            microphone.SetBounds(0, 7, 120, 27); microphone.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            micFeedback.SetBounds(0, 33, 180, 23); micFeedback.AutoEllipsis = true;
            header.Controls.AddRange([microphone, micFeedback]); connection.Visible = false;
            void LayoutMic() { microphone.Left = header.Width - 132; micFeedback.Left = Math.Max(0, header.Width - 200); status.Width = Math.Max(80, micFeedback.Left - 22); }
            header.Resize += (_, _) => LayoutMic(); LayoutMic();
            microphone.Click += async (_, _) => {
                microphone.Enabled = false;
                try { micFeedback.Text = await NativeWindow.ToggleDiscordMicrophoneAsync(FindForm()) ? "Комбинация отправлена · статус ?" : "Не удалось переключить"; }
                catch { micFeedback.Text = "Не удалось переключить"; }
                finally { microphone.Enabled = NativeWindow.Find(1) != IntPtr.Zero; }
            };
        }
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 92, Padding = new(12, 4, 12, 9), BackColor = Ui.Panel };
        reply.Dock = DockStyle.Bottom; reply.Height = 30;
        var wrap = new Panel { Dock = DockStyle.Top, Height = 26, Padding = new(0, 0, 0, 2) }; wrap.Controls.Add(draft);
        var draftLabel = Ui.Label("Черновик ответа · необязательно", 8.5f, Ui.Muted); draftLabel.Dock = DockStyle.Top; draftLabel.Height = 19;
        bottom.Controls.Add(reply); bottom.Controls.Add(wrap); bottom.Controls.Add(draftLabel);
        var empty = Ui.Label("Новые уведомления будут видны в этом списке.\nВключи системные уведомления в самом приложении.", 9.5f, Ui.Muted); empty.Dock = DockStyle.Fill; empty.TextAlign = ContentAlignment.MiddleCenter;
        list.DrawItem += DrawItem;
        list.DoubleClick += (_, _) => RequestReply(); reply.Click += (_, _) => RequestReply();
        draft.TextChanged += (_, _) => reply.Text = draft.Text.Length > 0 ? "Скопировать черновик и открыть ↗" : "Ответить в приложении ↗";
        list.Visible = false; list.Tag = empty;
        Controls.Add(list); Controls.Add(empty); Controls.Add(bottom); Controls.Add(header);
        timer.Tick += (_, _) => UpdateStatus(); timer.Start(); UpdateStatus();
        Disposed += (_, _) => timer.Dispose();
    }

    private void UpdateStatus()
    {
        bool running = NativeWindow.Find(service) != IntPtr.Zero;
        string text = running ? "●  Приложение подключено" : "○  Приложение не запущено / свёрнуто в трей";
        if (status.Text != text) { status.Text = text; status.ForeColor = running ? Ui.Accent : Ui.Muted; StatusChanged?.Invoke(service, text); }
        reply.Enabled = running;
        if (service == 1) microphone.Enabled = running;
    }

    public void SetNotificationStatus(string text) => connection.Text = text;

    public void Add(Notice note)
    {
        list.Items.Insert(0, note); while (list.Items.Count > 60) list.Items.RemoveAt(list.Items.Count - 1);
        if (list.Tag is Control empty) empty.Visible = false;
        list.Visible = true;
    }

    public void Clear() { list.Items.Clear(); list.Visible = false; if (list.Tag is Control empty) empty.Visible = true; }
    private void RequestReply() => ReplyRequested?.Invoke(service, draft.Text);

    private void DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || list.Items[e.Index] is not Notice n) return;
        var selected = (e.State & DrawItemState.Selected) != 0;
        using var brush = new SolidBrush(selected ? Ui.Hover : Ui.Bg); e.Graphics.FillRectangle(brush, e.Bounds);
        var top = new Rectangle(e.Bounds.X + 12, e.Bounds.Y + 7, Math.Max(10, e.Bounds.Width - 95), 22);
        var body = new Rectangle(e.Bounds.X + 12, e.Bounds.Y + 31, Math.Max(10, e.Bounds.Width - 24), 19);
        TextRenderer.DrawText(e.Graphics, n.Title, Ui.Font(10, FontStyle.Bold), top, Ui.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        TextRenderer.DrawText(e.Graphics, n.Body.Replace('\n', ' '), Ui.Font(9), body, Ui.Muted, TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        TextRenderer.DrawText(e.Graphics, n.Time.ToString("HH:mm"), Ui.Font(8.5f), new Rectangle(e.Bounds.Right - 67, e.Bounds.Top + 8, 55, 20), Ui.Muted, TextFormatFlags.Right);
        using var line = new Pen(Ui.Line); e.Graphics.DrawLine(line, e.Bounds.Left + 12, e.Bounds.Bottom-1, e.Bounds.Right-12, e.Bounds.Bottom-1);
    }
}

internal sealed class NativeWindow : IDisposable
{
    private IntPtr handle;
    private WindowPlacement original;
    private bool topmost;
    private bool originallyVisible;
    private uint processId;

    public static IntPtr Find(int service)
    {
        string name = service == 1 ? "Discord" : "Telegram";
        var processIds = new HashSet<uint>();
        foreach (var p in Process.GetProcessesByName(name)) {
            using (p) { try { processIds.Add((uint)p.Id); if (p.MainWindowHandle != IntPtr.Zero) return p.MainWindowHandle; } catch { } }
        }
        IntPtr found = IntPtr.Zero;
        if (processIds.Count == 0) return found;
        EnumWindows((hwnd, _) => {
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (!processIds.Contains(pid) || GetWindow(hwnd, 4) != IntPtr.Zero) return true;
            int length = GetWindowTextLength(hwnd);
            if (length <= 0 || !GetWindowRect(hwnd, out var rect) || rect.Right - rect.Left < 250 || rect.Bottom - rect.Top < 200) return true;
            var title = new System.Text.StringBuilder(length + 1);
            GetWindowText(hwnd, title, title.Capacity);
            if (!title.ToString().Contains(name, StringComparison.OrdinalIgnoreCase)) return true;
            found = hwnd; return false;
        }, IntPtr.Zero);
        return found;
    }

    public bool Open(int service, Rectangle overlayBounds, string draft)
    {
        Dispose(); var hwnd = Find(service); if (hwnd == IntPtr.Zero) return false;
        var placement = new WindowPlacement { Length = Marshal.SizeOf<WindowPlacement>() };
        if (!GetWindowPlacement(hwnd, ref placement)) return false;
        handle = hwnd; original = placement;
        GetWindowThreadProcessId(hwnd, out processId);
        topmost = (GetWindowLong(hwnd, -20) & 8) != 0; originallyVisible = IsWindowVisible(hwnd);
        if (draft.Length > 0) { try { Clipboard.SetText(draft); } catch { } }
        var area = Screen.FromRectangle(overlayBounds).WorkingArea;
        int width = Math.Min(area.Width - 20, Math.Max(service == 1 ? 900 : 540, overlayBounds.Width));
        int height = Math.Min(area.Height - 20, Math.Max(540, overlayBounds.Height));
        int x = Math.Clamp(overlayBounds.Right - width, area.Left, area.Right - width);
        int y = Math.Clamp(overlayBounds.Top, area.Top, area.Bottom - height);
        ShowWindow(hwnd, 9);
        if (!SetWindowPos(hwnd, new IntPtr(-1), x, y, width, height, 0x0040)) { Dispose(); return false; }
        SetForegroundWindow(hwnd);
        return true;
    }

    public static async Task<bool> ToggleDiscordMicrophoneAsync(Form? returnTo)
    {
        IntPtr hwnd = Find(1); if (hwnd == IntPtr.Zero) return false;
        var old = new WindowPlacement { Length = Marshal.SizeOf<WindowPlacement>() };
        if (!GetWindowPlacement(hwnd, ref old)) return false;
        bool wasVisible = IsWindowVisible(hwnd), restore = !wasVisible || old.ShowCmd == 2 || old.ShowCmd == 6 || old.ShowCmd == 7;
        try {
            if (restore) ShowWindow(hwnd, 9);
            if (!SetForegroundWindow(hwnd) && GetForegroundWindow() != hwnd) return false;
            await Task.Delay(100);
            if (GetForegroundWindow() != hwnd || new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0)) return false;
            var input = new[] { KeyInput(0x11), KeyInput(0x10), KeyInput(0x4D), KeyInput(0x4D, true), KeyInput(0x10, true), KeyInput(0x11, true) };
            uint result = SendInput((uint)input.Length, input, Marshal.SizeOf<KeyboardInput>());
            if (result > 0 && result < input.Length) {
                var releases = new[] { KeyInput(0x4D, true), KeyInput(0x10, true), KeyInput(0x11, true) };
                SendInput((uint)releases.Length, releases, Marshal.SizeOf<KeyboardInput>());
            }
            if (result > 0) await Task.Delay(80);
            return result == input.Length;
        } finally {
            bool returnFocus = GetForegroundWindow() == hwnd;
            if (restore) { SetWindowPlacement(hwnd, ref old); if (!wasVisible) ShowWindow(hwnd, 0); }
            if (returnFocus && returnTo is { IsDisposed: false, Visible: true }) returnTo.Activate();
        }
    }

    private static KeyboardInput KeyInput(ushort key, bool up = false) => new() { Type = 1, Key = new KeyData { VirtualKey = key, Flags = up ? 2u : 0u } };

    public void Dispose()
    {
        if (handle == IntPtr.Zero) return;
        var hwnd = handle; handle = IntPtr.Zero;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid != processId || pid == 0) return;
        SetWindowPos(hwnd, new IntPtr(topmost ? -1 : -2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        SetWindowPlacement(hwnd, ref original);
        if (!originallyVisible) ShowWindow(hwnd, 0);
    }

    [StructLayout(LayoutKind.Sequential)] private struct PointNative { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RectNative { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct WindowPlacement { public int Length, Flags, ShowCmd; public PointNative MinPosition, MaxPosition; public RectNative NormalPosition; }
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr hwnd, ref WindowPlacement p);
    [DllImport("user32.dll")] private static extern bool SetWindowPlacement(IntPtr hwnd, ref WindowPlacement p);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr order, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    private delegate bool EnumProc(IntPtr hwnd, IntPtr param);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr param);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RectNative rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int length);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, [In] KeyboardInput[] inputs, int size);
    [StructLayout(LayoutKind.Sequential)] private struct KeyData { public ushort VirtualKey, Scan; public uint Flags, Time; public UIntPtr Extra; }
    // This x64 build uses the 40-byte INPUT structure, with its union aligned at byte 8.
    [StructLayout(LayoutKind.Explicit, Size = 40)] private struct KeyboardInput { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public KeyData Key; }
}
