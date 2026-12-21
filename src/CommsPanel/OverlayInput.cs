using System.Runtime.InteropServices;

namespace CommsPanel;

// Layered + transparent makes Windows pass mouse input to the window underneath,
// including points occupied by child controls such as TreeView and WebView2.
internal static class OverlayInput
{
    private const int Layered = 0x00080000, Transparent = 0x00000020, NoActivate = 0x08000000;
    private const int ChangedBits = Layered | Transparent | NoActivate;
    private sealed class Entry(Form form)
    {
        public Form Form { get; } = form;
        public int OriginalBits { get; set; }
        public bool Applied { get; set; }
    }
    private static readonly List<Entry> windows = [];
    public static bool Gaming { get; private set; }

    public static void Register(Form form)
    {
        if (windows.Any(e => e.Form == form)) return;
        var entry = new Entry(form);
        windows.Add(entry);
        form.HandleCreated += (_, _) => { entry.Applied = false; if (Gaming) Apply(entry, true); };
        // WinForms can update extended styles during Show(), after HandleCreated.
        form.Shown += (_, _) => { if (Gaming) Apply(entry, true); };
        form.VisibleChanged += (_, _) => { if (Gaming && form.Visible && form.IsHandleCreated) Apply(entry, true); };
        form.Disposed += (_, _) => windows.Remove(entry);
        if (Gaming && form.IsHandleCreated) Apply(entry, true);
    }

    public static void SetGaming(bool gaming)
    {
        bool previous = Gaming;
        try {
            foreach (var entry in windows.ToArray()) if (!entry.Form.IsDisposed && entry.Form.IsHandleCreated) Apply(entry, gaming);
            Gaming = gaming;
        } catch {
            foreach (var entry in windows.ToArray()) {
                try { if (!entry.Form.IsDisposed && entry.Form.IsHandleCreated) Apply(entry, previous); } catch { }
            }
            throw;
        }
    }

    private static void Apply(Entry entry, bool gaming)
    {
        var hwnd = entry.Form.Handle;
        int style = GetWindowLong(hwnd, -20);
        if (gaming) {
            if (!entry.Applied) entry.OriginalBits = style & ChangedBits;
            SetStyle(hwnd, style | ChangedBits);
            entry.Applied = true;
            if (!SetLayeredWindowAttributes(hwnd, 0, 255, 2)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        } else if (entry.Applied) {
            SetStyle(hwnd, (style & ~ChangedBits) | entry.OriginalBits);
            entry.Applied = false;
        }
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
    }

    private static void SetStyle(IntPtr hwnd, int style)
    {
        Marshal.SetLastPInvokeError(0);
        if (SetWindowLong(hwnd, -20, style) == 0 && Marshal.GetLastWin32Error() != 0)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] internal static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)] private static extern int SetWindowLong(IntPtr hwnd, int index, int style);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint color, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}
