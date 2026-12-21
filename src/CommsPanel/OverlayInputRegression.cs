using System.Runtime.InteropServices;

namespace CommsPanel;

internal static class OverlayInputRegression
{
    private sealed class ProbeForm : Form
    {
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000; return p; } }
    }
    public static async Task RunAsync()
    {
        static void Check(bool success, string message) { if (!success) throw new InvalidOperationException(message); }
        bool originalMode = OverlayInput.Gaming;
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0,0,1280,720);
        var bounds = new Rectangle(area.Left + 40, area.Top + 60, 260, 180);
        using var underneath = new ProbeForm { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, TopMost = true, Bounds = bounds };
        using var overlay = new ProbeForm { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, TopMost = true, Bounds = bounds };
        overlay.Controls.Add(new Button { Text = "Input test", Dock = DockStyle.Fill });
        try {
            OverlayInput.SetGaming(false);
            underneath.Show(); overlay.Show(); OverlayInput.Register(overlay);
            await Task.Delay(60);
            var point = new Point(bounds.Left + 80, bounds.Top + 70);
            Check(GetAncestor(WindowFromPoint(point), 2) == overlay.Handle, $"Interactive overlay must receive hits on a child button. Hit={GetAncestor(WindowFromPoint(point), 2)}, overlay={overlay.Handle}, underneath={underneath.Handle}, style={OverlayInput.GetWindowLong(overlay.Handle, -20):X}, visible={overlay.Visible}, bounds={overlay.Bounds}");
            int before = OverlayInput.GetWindowLong(overlay.Handle, -20);
            for (int i = 0; i < 3; i++) {
                OverlayInput.SetGaming(true); await Task.Delay(30);
                Check(GetAncestor(WindowFromPoint(point), 2) == underneath.Handle, "Gaming overlay must pass child-control hits to the window underneath");
                OverlayInput.SetGaming(false); await Task.Delay(30);
                Check(GetAncestor(WindowFromPoint(point), 2) == overlay.Handle, "Unlocking must restore child-control interaction");
                Check((OverlayInput.GetWindowLong(overlay.Handle, -20) & 0x08080020) == (before & 0x08080020), "Unlocking must preserve original activation and layer styles");
            }
            OverlayInput.SetGaming(true);
            using var notification = new ProbeForm { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, TopMost = true, Bounds = bounds };
            OverlayInput.Register(notification); notification.Show();
            await Task.Delay(30);
            Check(GetAncestor(WindowFromPoint(point), 2) == underneath.Handle, $"New notification windows must inherit gaming input mode. Hit={GetAncestor(WindowFromPoint(point), 2)}, note={notification.Handle}, underneath={underneath.Handle}, style={OverlayInput.GetWindowLong(notification.Handle, -20):X}, visible={notification.Visible}");
        } finally { OverlayInput.SetGaming(originalMode); }
    }
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flag);
}
