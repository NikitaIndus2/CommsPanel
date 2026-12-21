using System.Drawing.Drawing2D;

namespace CommsPanel;

internal static class Ui
{
    public static Color Bg = Color.FromArgb(17, 20, 25);
    public static Color Panel = Color.FromArgb(24, 28, 35);
    public static Color Raised = Color.FromArgb(34, 39, 48);
    public static Color Hover = Color.FromArgb(43, 51, 65);
    public static Color Line = Color.FromArgb(42, 48, 59);
    public static Color Text = Color.FromArgb(237, 240, 246);
    public static Color Muted = Color.FromArgb(155, 164, 180);
    public static Color Accent = Color.FromArgb(122, 169, 255);
    public static bool Police { get; private set; }
    public static readonly Color Discord = Color.FromArgb(143, 151, 255);
    public static readonly Color Telegram = Color.FromArgb(91, 187, 240);
    public static readonly Color TeamSpeak = Color.FromArgb(94, 204, 167);
    public static Font Font(float size = 10, FontStyle style = FontStyle.Regular) => new(Police ? "Consolas" : "Segoe UI", size, style);
    public static Color ServiceColor(int service) => service switch { 1 => Discord, 2 => Telegram, 3 => TeamSpeak, _ => Accent };
    public static string ServiceName(int service) => service switch { 1 => "Discord", 2 => "Telegram", 3 => "TeamSpeak", _ => "Обзор" };

    public static GraphicsPath RoundRect(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d < 2) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right-d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right-d, r.Bottom-d, d, d, 0, 90); path.AddArc(r.X, r.Bottom-d, d, d, 90, 90);
        path.CloseFigure(); return path;
    }

    public static Label Label(string text, float size = 10, Color? color = null, FontStyle style = FontStyle.Regular) => new() {
        Text = text, Font = Font(size, style), ForeColor = color ?? Text, BackColor = Color.Transparent,
        AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false
    };

    public static Button Button(string text, bool primary = false)
    {
        var b = new Button { Text = text, Font = Font(9.5f, FontStyle.Bold), FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Accent : Raised, ForeColor = primary ? Bg : Text,
            Cursor = Cursors.Hand, TabStop = true, UseVisualStyleBackColor = false };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(156, 190, 255) : Hover;
        b.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(94, 139, 231) : Panel;
        b.Resize += (_, _) => { if (b.Width > 1 && b.Height > 1) { using var p = RoundRect(new(0,0,b.Width,b.Height), 7); b.Region = new Region(p); } };
        return b;
    }

    public static Panel PanelBox(Color color) => new() { BackColor = color };
    public static void Rounded(Control c, int radius = 10)
    {
        void Set() { if (c.Width > 1 && c.Height > 1) { using var p = RoundRect(new(0, 0, c.Width, c.Height), radius); c.Region = new Region(p); } }
        c.Resize += (_, _) => Set(); Set();
    }

    public static void OpenUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "https" && u.Scheme != "http")) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch { }
    }

    public static void ApplyTheme(string theme, params Control[] roots)
    {
        Color[] old = [Bg, Panel, Raised, Hover, Line, Text, Muted, Accent];
        Police = theme == "police";
        Color[] colors = Police
            ? [Color.FromArgb(5, 14, 23), Color.FromArgb(11, 27, 42), Color.FromArgb(18, 40, 58), Color.FromArgb(26, 56, 76), Color.FromArgb(39, 77, 99), Color.FromArgb(212, 233, 239), Color.FromArgb(126, 164, 181), Color.FromArgb(240, 190, 86)]
            : [Color.FromArgb(17, 20, 25), Color.FromArgb(24, 28, 35), Color.FromArgb(34, 39, 48), Color.FromArgb(43, 51, 65), Color.FromArgb(42, 48, 59), Color.FromArgb(237, 240, 246), Color.FromArgb(155, 164, 180), Color.FromArgb(122, 169, 255)];
        Bg = colors[0]; Panel = colors[1]; Raised = colors[2]; Hover = colors[3]; Line = colors[4]; Text = colors[5]; Muted = colors[6]; Accent = colors[7];
        Color Map(Color color) { int i = Array.FindIndex(old, c => c.ToArgb() == color.ToArgb()); return i < 0 ? color : colors[i]; }
        void Recolor(Control c)
        {
            c.BackColor = Map(c.BackColor); c.ForeColor = Map(c.ForeColor);
            if (c.Font.Name is "Segoe UI" or "Consolas") c.Font = Font(c.Font.Size, c.Font.Style);
            if (c is Button b) { b.FlatAppearance.MouseOverBackColor = Hover; b.FlatAppearance.MouseDownBackColor = Raised; }
            if (c is NavigationButton navigation) navigation.AccentColor = Accent;
            foreach (Control child in c.Controls) Recolor(child);
            if (c is Form form) foreach (Form owned in form.OwnedForms) Recolor(owned);
            c.Invalidate();
        }
        foreach (var root in roots) Recolor(root);
    }
}

internal sealed class BrandMark : Control
{
    public BrandMark() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using var back = new SolidBrush(Ui.Accent);
        using var bg = Ui.RoundRect(new Rectangle(0, 0, Width-1, Height-1), 6); g.FillPath(back, bg);
        using var dark = new SolidBrush(Ui.Bg);
        using var bubble = Ui.RoundRect(new Rectangle(4, 5, Width-8, Height-10), 3); g.FillPath(dark, bubble);
        g.FillPolygon(dark, [new Point(7, Height-7), new Point(7, Height-3), new Point(11, Height-7)]);
        using var dot = new SolidBrush(Ui.Accent);
        for (int i = 0; i < 3; i++) g.FillEllipse(dot, 7+i*3, 9, 2, 2);
    }
}

internal sealed class NavigationButton : Button
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Active { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color AccentColor { get; set; } = Ui.Accent;
    private bool hovered;
    public NavigationButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand; Font = Ui.Font(9.5f, FontStyle.Bold);
    }
    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(hovered ? Ui.Raised : Ui.Panel);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Active ? Ui.Text : Ui.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (Active) { using var brush = new SolidBrush(AccentColor); e.Graphics.FillRectangle(brush, 8, Height - 3, Math.Max(0, Width - 16), 3); }
        if (Focused) { using var pen = new Pen(Ui.Line); e.Graphics.DrawRectangle(pen, 1, 1, Math.Max(1, Width-3), Math.Max(1, Height-3)); }
    }
}

internal sealed class Notice
{
    public int Service { get; init; }
    public string Title { get; init; } = "";
    public string Body { get; init; } = "";
    public DateTime Time { get; init; } = DateTime.Now;
    public Action? Activate { get; set; }
    public Action? Dismiss { get; set; }
    public bool Read { get; set; }
    public void Open() { var action = Activate; Activate = null; Dismiss = null; Read = true; action?.Invoke(); }
    public void Close() { var action = Dismiss; Activate = null; Dismiss = null; action?.Invoke(); }
}

internal sealed class ToastForm : Form
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 6500 };
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x00000080; return p; } }
    public ToastForm(Notice notice, Action open)
    {
        OverlayInput.Register(this);
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; BackColor = Ui.Panel;
        Size = new(340, 92); StartPosition = FormStartPosition.Manual; Ui.Rounded(this, 12);
        var bar = new Panel { BackColor = Ui.ServiceColor(notice.Service), Location = new(0,0), Size = new(4,92), Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom };
        var title = Ui.Label(Ui.ServiceName(notice.Service) + "  ·  " + notice.Title, 10, Ui.Text, FontStyle.Bold);
        title.SetBounds(14, 8, 308, 26); title.AutoEllipsis = true;
        var body = Ui.Label(notice.Body.Replace('\n',' '), 9, Ui.Muted); body.SetBounds(14, 36, 308, 44); body.AutoEllipsis = true;
        Controls.AddRange([bar, title, body]);
        void OpenToast(object? _, EventArgs __) { Close(); open(); }
        Click += OpenToast; title.Click += OpenToast; body.Click += OpenToast; bar.Click += OpenToast;
        timer.Tick += (_, _) => Close(); timer.Start(); FormClosed += (_, _) => timer.Dispose();
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new(area.Right - Width - 16, area.Bottom - Height - 16);
    }
}
