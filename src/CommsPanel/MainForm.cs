using System.Runtime.InteropServices;

namespace CommsPanel;

internal sealed class MainForm : Form
{
    private readonly string? smokeReport;
    private readonly bool dialogTest;
    private const int HotkeyId = 0xC041, InputHotkeyId = 0xC042, WmHotkey = 0x0312, WmNcHitTest = 0x0084;
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);

    private readonly Preferences prefs = LocalSettings.Load();
    private readonly Panel header = new() { Dock = DockStyle.Top, Height = 50, BackColor = Ui.Panel };
    private readonly TableLayoutPanel nav = new() { Dock = DockStyle.Top, Height = 38, ColumnCount = 4, RowCount = 1, BackColor = Ui.Panel, Padding = new(8, 0, 8, 0) };
    private readonly Panel body = new() { Dock = DockStyle.Fill, BackColor = Ui.Bg };
    private readonly Panel footer = new() { Dock = DockStyle.Bottom, Height = 48, BackColor = Ui.Panel };
    private readonly Label footerText = Ui.Label("Ctrl + Alt + Space  ·  показать / скрыть", 8.5f, Ui.Muted);
    private readonly Button pin = Ui.Button("Закреплено");
    private readonly Button help = Ui.Button("?");
    private readonly Button hide = Ui.Button("×");
    private readonly Button[] tabs = new Button[5];
    private readonly Panel[] pages = new Panel[5];
    private readonly Label happText = Ui.Label("Happ · проверка…", 8.5f, Ui.Muted);
    private readonly Label credit = Ui.Label("by Никита Индус", 8, Ui.Muted);
    private readonly Button sizeButton = Ui.Button("Размер");
    private readonly Button gameButton = Ui.Button("В игру · Ctrl+Alt+I");
    private readonly ToolStripMenuItem gameTrayItem = new("Игровой режим · Ctrl+Alt+I");
    private readonly System.Windows.Forms.Timer focusTimer = new() { Interval = 300 };
    private IntPtr previousExternalWindow;
    private bool inputHotkey;
    private readonly HappStatus happ = new();
    private readonly HappBadge happBadge;
    private readonly WebsitesView websites;
    private readonly NativeClientView discord = new(1), telegram = new(2);
    private readonly NativeNotifications nativeNotifications = new();
    private readonly NativeWindow nativeWindow = new();
    private readonly TeamSpeakView teamSpeak;
    private readonly FlowLayoutPanel feed = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new(12, 4, 12, 12), BackColor = Ui.Bg };
    private readonly List<Notice> notices = new();
    private readonly int[] titleCounts = new int[5];
    private readonly Label?[] cardStatus = new Label?[5];
    private readonly NotifyIcon tray;
    private ToastForm? toast;
    private HelpForm? helpWindow;
    private int page;
    private bool exiting, hotkey, shown;

    public MainForm(string? smokeReport = null, bool dialogTest = false)
    {
        this.smokeReport = smokeReport;
        this.dialogTest = dialogTest;
        OverlayInput.Register(this);
        teamSpeak = new TeamSpeakView(prefs);
        websites = new WebsitesView(prefs);
        happBadge = new HappBadge(prefs);
        Text = "Панель связи"; BackColor = Ui.Bg; ForeColor = Ui.Text;
        Font = Ui.Font(); FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false;
        MinimumSize = new(530, 380);
        var initialArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        Size = new(Math.Clamp(prefs.Width, 530, Math.Max(530, initialArea.Width)), Math.Clamp(prefs.Height, 380, Math.Max(380, initialArea.Height)));
        TopMost = prefs.Topmost; Ui.Rounded(this, 12);
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0,0,1280,720);
        var desired = new Rectangle(prefs.X, prefs.Y, Width, Height);
        if (prefs.X >= 0 && prefs.Y >= 0 && Screen.AllScreens.Any(s => s.WorkingArea.Contains(new Point(desired.X + 40, desired.Y + 25)))) Location = desired.Location;
        else Location = new(area.Right - Width - 24, area.Top + 48);

        var mark = new BrandMark(); mark.SetBounds(14, 13, 23, 23);
        var title = Ui.Label("Панель связи", 13, Ui.Text, FontStyle.Bold); title.SetBounds(44, 0, 170, 50);
        pin.SetBounds(0, 9, 94, 32); help.SetBounds(0, 9, 32, 32); hide.SetBounds(0, 9, 32, 32); sizeButton.SetBounds(0, 9, 70, 32);
        header.Controls.AddRange([mark, title, sizeButton, pin, help, hide]);
        void LayoutHeader() { hide.Left = header.Width - 40; help.Left = hide.Left - 38; pin.Left = help.Left - 100; sizeButton.Left = pin.Left - 77; title.Width = Math.Max(0, sizeButton.Left - 50); }
        header.Resize += (_, _) => LayoutHeader(); LayoutHeader();
        void Drag(object? _, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0x00A1, (IntPtr)2, IntPtr.Zero); } }
        header.MouseDown += Drag; title.MouseDown += Drag; mark.MouseDown += Drag;
        void UpdatePin() { pin.Text = TopMost ? "Закреплено" : "Закрепить"; pin.ForeColor = TopMost ? Ui.Accent : Ui.Text; }
        pin.Click += (_, _) => { TopMost = prefs.Topmost = !TopMost; if (helpWindow is { IsDisposed: false }) helpWindow.SetTopmost(TopMost); UpdatePin(); SavePrefs(); }; UpdatePin();
        hide.Click += (_, _) => HidePanel(); help.Click += (_, _) => ShowHelp();
        sizeButton.Click += (_, _) => { ShowHelp(); helpWindow?.FocusSize(); };
        nav.ColumnCount = 5;
        foreach (int i in Enumerable.Range(0, 5)) {
            nav.ColumnStyles.Add(new(SizeType.Percent, 20));
            var tab = tabs[i] = new NavigationButton { Text = TabName(i), AccentColor = Ui.ServiceColor(i) }; tab.Dock = DockStyle.Fill; tab.Margin = new(3, 0, 3, 0);
            int n = i; tab.Click += (_, _) => SelectPage(n); nav.Controls.Add(tab, i, 0);
        }
        pages[0] = BuildOverview(); pages[1] = discord; pages[2] = telegram; pages[3] = teamSpeak; pages[4] = websites;
        foreach (var p in pages) { p.Dock = DockStyle.Fill; p.Visible = false; body.Controls.Add(p); }
        teamSpeak.NoticeReceived += AddNotice;
        discord.ReplyRequested += OpenNative; telegram.ReplyRequested += OpenNative;
        discord.StatusChanged += NativeStatus; telegram.StatusChanged += NativeStatus;
        nativeNotifications.Status += s => { if (!IsDisposed) { discord.SetNotificationStatus(s); telegram.SetNotificationStatus(s); } };
        nativeNotifications.Received += (note, popup) => { if (IsDisposed || exiting) return; note.Activate = () => { }; (note.Service == 1 ? discord : telegram).Add(note); AddNotice(note, popup); };
        teamSpeak.StatusChanged += s => { if (cardStatus[3] is Label l) l.Text = s; };
        footerText.SetBounds(12, 0, 350, 23); credit.SetBounds(0, 0, 140, 23); credit.TextAlign = ContentAlignment.MiddleRight;
        happText.SetBounds(12, 23, 350, 23); footer.Controls.AddRange([footerText, credit, happText]);
        var grip = Ui.Label("◢", 12, Ui.Muted); grip.SetBounds(0, 23, 26, 23); grip.TextAlign = ContentAlignment.BottomRight; grip.Cursor = Cursors.SizeNWSE;
        grip.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0x00A1, (IntPtr)17, IntPtr.Zero); } };
        footer.Controls.Add(grip);
        gameButton.SetBounds(0, 24, 215, 22); gameButton.Font = Ui.Font(8.5f); footer.Controls.Add(gameButton);
        gameButton.Click += (_, _) => ToggleGaming(); gameTrayItem.Click += (_, _) => ToggleGaming();
        footer.Resize += (_, _) => { credit.Left = footer.Width - credit.Width - 12; footerText.Width = Math.Max(80, credit.Left - 20); grip.Left = footer.Width - grip.Width; gameButton.Left = grip.Left - gameButton.Width - 7; happText.Width = Math.Max(90, gameButton.Left - 20); };
        focusTimer.Tick += (_, _) => {
            IntPtr hwnd = GetForegroundWindow();
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid != 0 && pid != Environment.ProcessId) previousExternalWindow = hwnd;
        };
        focusTimer.Start();
        happ.Changed += state => { if (IsDisposed || exiting) return; happText.Text = state.Text; happText.ForeColor = state.Active ? Ui.TeamSpeak : Ui.Muted; happBadge.UpdateStatus(state); };
        Controls.Add(body); Controls.Add(footer); Controls.Add(nav); Controls.Add(header);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Показать панель", null, (_, _) => ShowPanel());
        menu.Items.Add("Настройка", null, (_, _) => { ShowPanel(); ShowHelp(); });
        menu.Items.Add(gameTrayItem);
        menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("Выход", null, (_, _) => ExitApp());
        Icon appIcon;
        try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application; } catch { appIcon = SystemIcons.Application; }
        Icon = appIcon; tray = new NotifyIcon { Icon = appIcon, Text = "Панель связи", ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => ShowPanel();
        SelectPage(0);
        ApplyTheme(prefs.Theme);
        ResizeEnd += (_, _) => SavePrefs();
        FormClosing += (_, e) => { if (!exiting) { e.Cancel = true; HidePanel(); } };
        KeyPreview = true; KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape && !e.Control && !e.Alt) { e.Handled = true; HidePanel(); } };
        if (smokeReport is not null) { ShowInTaskbar = false; Location = new(-10000, -10000); }
    }

    private static string TabName(int index) => index == 4 ? "Сайты" : Ui.ServiceName(index);
    private void ApplyTheme(string theme)
    {
        prefs.Theme = theme;
        Ui.ApplyTheme(theme, this, happBadge);
        Padding = theme == "police" ? new Padding(2) : Padding.Empty;
        BackColor = theme == "police" ? Ui.Line : Ui.Bg;
        var title = header.Controls.OfType<Label>().FirstOrDefault();
        if (title is not null) { title.Text = theme == "police" ? "MOBILE DATA TERMINAL" : "Панель связи"; title.Font = Ui.Font(theme == "police" ? 10 : 13, FontStyle.Bold); }
        RenderFeed(); UpdateTabs(); SavePrefs();
    }

    private void ApplySize(int width, int height)
    {
        var area = Screen.FromControl(this).WorkingArea;
        Size = new(Math.Clamp(width, MinimumSize.Width, Math.Max(MinimumSize.Width, area.Width)), Math.Clamp(height, MinimumSize.Height, Math.Max(MinimumSize.Height, area.Height)));
        Location = new(Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right-Width)), Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom-Height)));
        SavePrefs();
    }

    private Panel BuildOverview()
    {
        var p = new Panel { BackColor = Ui.Bg };
        var quick = new Panel { Dock = DockStyle.Top, Height = 80, BackColor = Ui.Bg, Padding = new(12, 12, 12, 8) };
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = Ui.Bg };
        for (int i = 1; i <= 3; i++) {
            row.ColumnStyles.Add(new(SizeType.Percent, 100f/3));
            int n = i; var card = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Panel, Margin = new(0,0,6,0), Cursor = Cursors.Hand };
            Ui.Rounded(card, 9);
            var badge = Ui.Label(i == 1 ? "D" : i == 2 ? "T" : "TS", 10, Ui.ServiceColor(i), FontStyle.Bold);
            badge.BackColor = Ui.Raised; badge.TextAlign = ContentAlignment.MiddleCenter; badge.SetBounds(8, 14, 31, 31); Ui.Rounded(badge, 8);
            var name = Ui.Label(Ui.ServiceName(i), 9.5f, Ui.Text, FontStyle.Bold); name.SetBounds(46, 7, 120, 23); name.AutoEllipsis = true;
            var sub = cardStatus[i] = Ui.Label(i == 3 ? "ClientQuery" : NativeWindow.Find(i) != IntPtr.Zero ? "●  Подключено" : "○  Не запущено", 8, Ui.Muted);
            sub.SetBounds(46, 30, 120, 22); sub.AutoEllipsis = true;
            card.Resize += (_, _) => { name.Width = sub.Width = Math.Max(12, card.Width - 51); };
            void Open(object? _, EventArgs __) => SelectPage(n);
            card.Click += Open; badge.Click += Open; name.Click += Open; sub.Click += Open;
            card.Controls.AddRange([badge, name, sub]); row.Controls.Add(card, i-1, 0);
        }
        quick.Controls.Add(row);
        var bar = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Ui.Bg };
        var recent = Ui.Label("Входящие", 14, Ui.Text, FontStyle.Bold); recent.SetBounds(12, 0, 180, 40);
        var clear = Ui.Button("Очистить"); clear.SetBounds(0, 5, 85, 30);
        bar.Resize += (_, _) => { clear.Left = bar.Width - 97; };
        clear.Click += (_, _) => { foreach (var n in notices) n.Close(); notices.Clear(); discord.Clear(); telegram.Clear(); RenderFeed(); UpdateTabs(); };
        bar.Controls.AddRange([recent, clear]);
        p.Controls.Add(feed); p.Controls.Add(bar); p.Controls.Add(quick);
        feed.Resize += (_, _) => ResizeFeedItems();
        RenderFeed(); return p;
    }

    private void ResizeFeedItems()
    {
        int width = Math.Max(100, feed.ClientSize.Width - feed.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 3);
        foreach (Control c in feed.Controls) c.Width = width;
    }

    private void RenderFeed()
    {
        feed.SuspendLayout();
        foreach (Control c in feed.Controls.Cast<Control>().ToArray()) c.Dispose();
        feed.Controls.Clear();
        if (notices.Count == 0) {
            var empty = new Panel { Height = 92, BackColor = Ui.Panel, Margin = new(0, 4, 0, 0) }; Ui.Rounded(empty, 10);
            var title = Ui.Label("Пока тихо", 11, Ui.Text, FontStyle.Bold); title.SetBounds(14, 13, 240, 26);
            var detail = Ui.Label("Входящие сообщения появятся здесь.", 9.5f, Ui.Muted); detail.SetBounds(14, 40, 260, 28); detail.AutoEllipsis = true;
            empty.Controls.AddRange([title, detail]); feed.Controls.Add(empty);
        } else foreach (var n in notices) {
            var card = new Panel { Height = 67, BackColor = Ui.Panel, Margin = new(0,0,0,7), Cursor = Cursors.Hand };
            var stripe = new Panel { BackColor = Ui.ServiceColor(n.Service), Dock = DockStyle.Left, Width = 3 };
            var t = Ui.Label($"{Ui.ServiceName(n.Service)}  ·  {n.Title}", 9.5f, Ui.ServiceColor(n.Service), FontStyle.Bold);
            t.SetBounds(12, 5, 240, 24); t.AutoEllipsis = true; t.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            var text = Ui.Label(n.Body.Replace('\n',' '), 9, Ui.Text); text.SetBounds(12, 29, 240, 29); text.AutoEllipsis = true;
            text.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            var time = Ui.Label(n.Time.ToString("HH:mm"), 8, Ui.Muted); time.SetBounds(0, 5, 45, 24); time.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            void LayoutCard() { time.Left = card.Width - 52; t.Width = Math.Max(10, time.Left - 16); text.Width = Math.Max(10, card.Width - 24); }
            card.Resize += (_, _) => LayoutCard(); LayoutCard();
            void Open(object? _, EventArgs __) => OpenNotice(n);
            card.Click += Open; stripe.Click += Open; t.Click += Open; text.Click += Open; time.Click += Open;
            card.Controls.AddRange([stripe, t, text, time]); feed.Controls.Add(card);
        }
        ResizeFeedItems(); feed.ResumeLayout();
    }

    private void OnTitleCount(int service, int count) { titleCounts[service] = Math.Min(9999, count); UpdateTabs(); }
    private void UpdateTabs()
    {
        for (int i = 0; i < tabs.Length; i++) {
            int n = i == 0 ? notices.Count(x => !x.Read) : Math.Max(notices.Count(x => x.Service == i && !x.Read), titleCounts[i]);
            var tab = tabs[i]; if (tab is null) continue;
            tab.Text = TabName(i) + (n > 0 ? $" · {Math.Min(n, 99)}" + (n > 99 ? "+" : "") : "");
            if (tab is NavigationButton navigation) { navigation.Active = i == page; navigation.Invalidate(); }
        }
    }

    private void SelectPage(int selected)
    {
        page = selected;
        for (int i = 0; i < pages.Length; i++) if (pages[i] is not null) pages[i].Visible = i == selected;
        if (pages[selected] is not null) pages[selected].BringToFront();
        if (selected > 0) foreach (var n in notices.Where(n => n.Service == selected)) n.Read = true;
        UpdateTabs();
        if (selected == 4 && shown) _ = websites.OpenSelectedAsync();
    }

    private void AddNotice(Notice notice) => AddNotice(notice, true);

    private void AddNotice(Notice notice, bool popup)
    {
        if (exiting) { notice.Close(); return; }
        notice.Read = Visible && page == notice.Service && GetForegroundWindow() == Handle;
        notices.Insert(0, notice);
        if (notices.Count > 60) { notices[^1].Close(); notices.RemoveAt(notices.Count - 1); }
        RenderFeed(); UpdateTabs();
        if (smokeReport is null && popup && prefs.Popups && !notice.Read) {
            toast?.Close();
            var current = new ToastForm(notice, () => OpenNotice(notice)); toast = current;
            current.FormClosed += (_, _) => { if (toast == current) toast = null; current.Dispose(); };
            current.Show();
        }
    }

    private void OpenNotice(Notice n)
    {
        ShowPanel(); SelectPage(n.Service);
        try { n.Open(); } catch { }
        RenderFeed(); UpdateTabs();
    }

    private void NativeStatus(int service, string value)
    {
        if (cardStatus[service] is Label card) card.Text = value;
    }

    private void OpenNative(int service, string draft)
    {
        var bounds = Bounds;
        HidePanel();
        if (!nativeWindow.Open(service, bounds, draft)) {
            ShowPanel(); MessageBox.Show(this, "Открой окно " + Ui.ServiceName(service) + " из трея и попробуй снова.", "Приложение недоступно");
        }
    }

    private void ToggleGaming()
    {
        bool gaming = !OverlayInput.Gaming;
        if (gaming && !inputHotkey) { footerText.Text = "Ctrl+Alt+I занята · используй значок в трее"; return; }
        if (gaming) { helpWindow?.HideWindows(); teamSpeak.CloseFilters(); tray.ContextMenuStrip?.Close(); }
        try { OverlayInput.SetGaming(gaming); }
        catch { footerText.Text = "Не удалось переключить режим мыши"; return; }
        UpdateGamingLabel();
        if (!gaming) { ShowPanel(); return; }
        IntPtr foreground = GetForegroundWindow();
        GetWindowThreadProcessId(foreground, out uint pid);
        if (pid == Environment.ProcessId && previousExternalWindow != IntPtr.Zero && IsWindow(previousExternalWindow)) SetForegroundWindow(previousExternalWindow);
    }

    private void UpdateGamingLabel()
    {
        gameButton.Text = OverlayInput.Gaming ? "Клики → игра · Ctrl+Alt+I" : "В игру · Ctrl+Alt+I";
        gameButton.ForeColor = OverlayInput.Gaming ? Ui.TeamSpeak : Ui.Text;
        gameTrayItem.Checked = OverlayInput.Gaming;
    }

    public void ShowPanel()
    {
        if (OverlayInput.Gaming) { OverlayInput.SetGaming(false); UpdateGamingLabel(); }
        nativeWindow.Dispose(); Show(); WindowState = FormWindowState.Normal;
        if (helpWindow is { IsDisposed: false }) helpWindow.Reveal(this);
        else { Activate(); BringToFront(); }
    }
    private void HidePanel() { SavePrefs(); helpWindow?.HideWindows(); Hide(); }
    private void SavePrefs()
    {
        if (!shown) return;
        prefs.X = Left; prefs.Y = Top; prefs.Width = Width; prefs.Height = Height; LocalSettings.Save(prefs);
    }
    private void ExitApp()
    {
        if (exiting) return; exiting = true; SavePrefs();
        focusTimer.Stop(); focusTimer.Dispose();
        helpWindow?.Close();
        happ.Dispose(); happBadge.Close(); happBadge.Dispose();
        toast?.Close(); foreach (var n in notices) n.Close(); notices.Clear();
        nativeNotifications.Dispose(); nativeWindow.Dispose(); teamSpeak.Shutdown(); tray.Visible = false; tray.Dispose(); Close();
    }

    private void ShowHelp()
    {
        if (helpWindow is null || helpWindow.IsDisposed) {
            var form = new HelpForm(prefs, Width, Height);
            helpWindow = form;
            form.PopupsChanged += value => { prefs.Popups = value; SavePrefs(); };
            form.SizeRequested += ApplySize;
            form.ThemeRequested += ApplyTheme;
            form.HappBadgeChanged += value => { prefs.HappBadge = value; if (smokeReport is null) { if (value) happBadge.Show(); else happBadge.Hide(); } SavePrefs(); };
            form.FormClosed += (_, _) => { if (helpWindow == form) helpWindow = null; };
        }
        helpWindow.Reveal(this);
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e); shown = true;
        if (dialogTest && smokeReport is not null) {
            try {
                SelectPage(3);
                await teamSpeak.RunFilterRegressionAsync();
                RunDialogRegression();
                await OverlayInputRegression.RunAsync();
                File.WriteAllText(smokeReport, "PASS: gaming click-through over a child button, restoration of interactive mode and window styles, new notification inheritance; channel display menu, display settings persistence, help windows, size and themes.");
            } catch (Exception error) { File.WriteAllText(smokeReport, "FAIL: " + error); Environment.ExitCode = 1; }
            ExitApp(); return;
        }
        if (smokeReport is not null) {
            try { using var image = new Bitmap(Width, Height); DrawToBitmap(image, new Rectangle(0, 0, Width, Height)); image.Save(smokeReport + ".png"); } catch { }
        }
        teamSpeak.StartSaved();
        nativeNotifications.Start();
        happ.Start();
        if (prefs.HappBadge && smokeReport is null) happBadge.Show();
        if (smokeReport is not null) {
            SelectPage(1); await Task.Delay(1200);
            try { using var image = new Bitmap(Width, Height); DrawToBitmap(image, new Rectangle(0,0,Width,Height)); image.Save(smokeReport + ".native.png"); } catch { }
            SelectPage(2); await Task.Delay(1200);
            SelectPage(3); await Task.Delay(400);
            try { using var image = new Bitmap(Width, Height); DrawToBitmap(image, new Rectangle(0,0,Width,Height)); image.Save(smokeReport + ".ts.png"); } catch { }
            if (IsDisposed) return;
            SelectPage(4); await websites.OpenSelectedAsync(); await Task.Delay(7000);
            string webDiagnostic = await websites.CaptureDiagnosticAsync(smokeReport + ".mdc.png");
            SelectPage(0); ApplyTheme("professional");
            CaptureWindow(smokeReport + ".professional.png");
            ApplyTheme("police"); CaptureWindow(smokeReport + ".police.png");
            ShowHelp();
            if (helpWindow is not null) {
                using var settingsImage = new Bitmap(helpWindow.Width, helpWindow.Height);
                helpWindow.DrawToBitmap(settingsImage, new Rectangle(0,0,helpWindow.Width,helpWindow.Height)); settingsImage.Save(smokeReport + ".settings.png");
                helpWindow.Close();
            }
            File.WriteAllText(smokeReport, $"UI started: {Width}x{Height}\nHotkey: {hotkey}\nDiscord: {discord.Diagnostic}\nTelegram: {telegram.Diagnostic}\nTeamSpeak: {teamSpeak.Diagnostic}\nHapp: {happText.Text}\nWebsites: {websites.Diagnostic}\n{webDiagnostic}\n");
            ExitApp();
        }
    }
    private void CaptureWindow(string path) { using var image = new Bitmap(Width, Height); DrawToBitmap(image, new Rectangle(0,0,Width,Height)); image.Save(path); }
    protected override bool ShowWithoutActivation => smokeReport is not null || OverlayInput.Gaming || base.ShowWithoutActivation;

    private void RunDialogRegression()
    {
        static void Check(bool success, string message) { if (!success) throw new InvalidOperationException(message); }
        foreach (bool topmost in new[] { true, false }) {
            TopMost = topmost;
            help.PerformClick();
            var form = helpWindow ?? throw new InvalidOperationException("Help did not open");
            Check(form.Visible && Enabled && form.Owner == this && form.TopMost == topmost, "Help must be visible and keep owner enabled");
            Check(Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(form.Bounds)), "Help must be on screen");
            help.PerformClick(); Check(helpWindow == form, "Repeated click must reuse help window");
            var licenses = form.Controls.OfType<Button>().Single(b => b.Text == "Лицензии");
            licenses.PerformClick();
            var license = form.OwnedForms.Single();
            Check(license.Visible && form.Enabled && Enabled && license.TopMost == topmost, "Licenses must keep both owners enabled");
            HidePanel(); Check(!form.Visible && !license.Visible, "Hide must hide secondary windows");
            ShowPanel(); Check(form.Visible && license.Visible && Enabled, "Show must restore secondary windows");
            license.Close();
            var checkbox = form.Controls.OfType<CheckBox>().Single(c => c.Text.StartsWith("Показывать всплывающие"));
            checkbox.Checked = !checkbox.Checked;
            Check(prefs.Popups == checkbox.Checked, "Settings must apply immediately");
            form.Controls.OfType<Button>().Single(b => b.Text == "Готово").PerformClick();
            Check(helpWindow is null && Enabled && Visible, "Done must release help");
            help.PerformClick(); helpWindow!.Close();
            Check(helpWindow is null && Enabled, "Close must release help");
        }
        ApplySize(900, 600); Check(Width == 900 && Height == 600, "Exact size must apply");
        ApplySize(620, 460); Check(Width == 620 && Height == 460, "Default size must restore");
        ApplyTheme("police"); Check(Ui.Police && credit.Text == "by Никита Индус", "Police theme and credit");
        ApplyTheme("professional"); Check(!Ui.Police, "Professional theme must restore");
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e); hotkey = RegisterHotKey(Handle, HotkeyId, 0x0001 | 0x0002 | 0x4000, 0x20);
        inputHotkey = RegisterHotKey(Handle, InputHotkeyId, 0x0001 | 0x0002 | 0x4000, 0x49);
        gameButton.Enabled = inputHotkey;
        if (!hotkey) footerText.Text = "Горячая клавиша занята · открой через значок в трее";
    }
    protected override void OnHandleDestroyed(EventArgs e) { if (hotkey) UnregisterHotKey(Handle, HotkeyId); if (inputHotkey) UnregisterHotKey(Handle, InputHotkeyId); base.OnHandleDestroyed(e); }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == InputHotkeyId) { ToggleGaming(); return; }
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId) {
            IntPtr foreground = GetForegroundWindow();
            bool ownFocus = foreground == Handle || (helpWindow?.OwnsWindow(foreground) ?? false);
            if (Visible && ownFocus) HidePanel(); else ShowPanel();
            return;
        }
        if (m.Msg == WmNcHitTest && WindowState == FormWindowState.Normal) {
            base.WndProc(ref m);
            if (m.Result.ToInt32() != 1) return;
            int packed = unchecked((int)(long)m.LParam);
            var pt = PointToClient(new Point(unchecked((short)(packed & 0xffff)), unchecked((short)((packed >> 16) & 0xffff))));
            int edge = Math.Max(5, DeviceDpi / 16);
            bool l = pt.X < edge, r = pt.X >= ClientSize.Width-edge, t = pt.Y < edge, b = pt.Y >= ClientSize.Height-edge;
            int hit = t && l ? 13 : t && r ? 14 : b && l ? 16 : b && r ? 17 : l ? 10 : r ? 11 : t ? 12 : b ? 15 : 1;
            m.Result = (IntPtr)hit; return;
        }
        base.WndProc(ref m);
    }
}

internal sealed class HelpForm : Form
{
    private readonly CheckBox popups = new() { Text = "Показывать всплывающие уведомления", Checked = true, AutoSize = true, ForeColor = Ui.Text, BackColor = Ui.Panel };
    public bool Popups => popups.Checked;
    public event Action<bool>? PopupsChanged;
    public event Action<int, int>? SizeRequested;
    public event Action<string>? ThemeRequested;
    public event Action<bool>? HappBadgeChanged;
    private readonly NumericUpDown widthInput = new() { Minimum = 530, Maximum = 10000, Increment = 10, Font = Ui.Font(), BackColor = Ui.Raised, ForeColor = Ui.Text };
    private readonly NumericUpDown heightInput = new() { Minimum = 380, Maximum = 10000, Increment = 10, Font = Ui.Font(), BackColor = Ui.Raised, ForeColor = Ui.Text };
    public void FocusSize() { widthInput.Focus(); widthInput.Select(0, widthInput.Text.Length); }
    private Form? licenseWindow;

    public void SetTopmost(bool value) { TopMost = value; if (licenseWindow is { IsDisposed: false }) licenseWindow.TopMost = value; }
    public bool OwnsWindow(IntPtr hwnd) => hwnd == Handle || (licenseWindow is { IsDisposed: false } && licenseWindow.Handle == hwnd);
    public void HideWindows() { licenseWindow?.Hide(); Hide(); }
    public void Reveal(Form owner)
    {
        SetTopmost(owner.TopMost);
        if (!Visible) {
            var area = Screen.FromControl(owner).WorkingArea;
            int x = owner.Left + (owner.Width - Width) / 2;
            int y = owner.Top + (owner.Height - Height) / 2;
            Location = new Point(Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - Width)), Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - Height)));
            Show(owner);
        }
        WindowState = FormWindowState.Normal; BringToFront(); Activate();
        if (licenseWindow is { IsDisposed: false }) { licenseWindow.Show(this); licenseWindow.BringToFront(); licenseWindow.Activate(); }
    }

    public HelpForm(Preferences p, int currentWidth, int currentHeight)
    {
        OverlayInput.Register(this);
        Text = "Настройка панели"; ClientSize = new(530, 520); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        StartPosition = FormStartPosition.Manual; ShowInTaskbar = true; BackColor = Ui.Panel; ForeColor = Ui.Text; Font = Ui.Font();
        var title = Ui.Label("Настройка и управление", 15, Ui.Text, FontStyle.Bold); title.SetBounds(18, 12, 450, 32);
        var info = Ui.Label("Ctrl + Alt + Space — показать / скрыть панель.\nРазмер можно менять за края и угол ◢.\nСайты добавляются во вкладке «Сайты» кнопкой +.\nВ игре используй режим «Окно без рамки».", 9.5f, Ui.Text);
        info.SetBounds(18, 52, 490, 90); info.TextAlign = ContentAlignment.TopLeft;
        var sizeLabel = Ui.Label("Размер окна в пикселях", 10, Ui.Text, FontStyle.Bold); sizeLabel.SetBounds(18, 153, 400, 24);
        widthInput.SetBounds(18, 184, 115, 29); heightInput.SetBounds(159, 184, 115, 29);
        widthInput.Value = Math.Clamp(currentWidth, 530, 10000); heightInput.Value = Math.Clamp(currentHeight, 380, 10000);
        var cross = Ui.Label("×"); cross.SetBounds(139, 184, 18, 29);
        var applySize = Ui.Button("Применить"); applySize.SetBounds(290, 182, 110, 31);
        applySize.Click += (_, _) => SizeRequested?.Invoke((int)widthInput.Value, (int)heightInput.Value);
        var reset = Ui.Button("620 × 460"); reset.SetBounds(410, 182, 100, 31);
        reset.Click += (_, _) => { widthInput.Value = 620; heightInput.Value = 460; SizeRequested?.Invoke(620,460); };
        var themeLabel = Ui.Label("Оформление", 10, Ui.Text, FontStyle.Bold); themeLabel.SetBounds(18, 232, 400, 24);
        var theme = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Ui.Font(), BackColor = Ui.Raised, ForeColor = Ui.Text };
        theme.SetBounds(18, 264, 492, 30); theme.Items.AddRange(["Профессиональный", "Police MDT · бортовой компьютер"]); theme.SelectedIndex = p.Theme == "police" ? 1 : 0;
        theme.SelectedIndexChanged += (_, _) => ThemeRequested?.Invoke(theme.SelectedIndex == 1 ? "police" : "professional");
        popups.Location = new(18, 316); popups.Checked = p.Popups;
        popups.CheckedChanged += (_, _) => PopupsChanged?.Invoke(popups.Checked);
        var happ = new CheckBox { Text = "Индикатор Happ поверх всех окон", ForeColor = Ui.Text, BackColor = Ui.Panel, AutoSize = true, Font = Ui.Font(), Checked = p.HappBadge }; happ.Location = new(18, 349);
        happ.CheckedChanged += (_, _) => HappBadgeChanged?.Invoke(happ.Checked);
        var happHint = Ui.Label("Статус Happ проверяется через локальный прокси.\nИндикатор можно перемещать мышью.", 9, Ui.Muted); happHint.SetBounds(18, 382, 490, 48);
        var ok = Ui.Button("Готово", true); ok.SetBounds(412, 465, 98, 32); ok.Click += (_, _) => Close();
        var licenses = Ui.Button("Лицензии"); licenses.SetBounds(18, 465, 95, 32);
        licenses.Click += (_, _) => {
            if (licenseWindow is { IsDisposed: false }) { licenseWindow.Show(this); licenseWindow.Activate(); return; }
            var dialog = new Form { Text = "Лицензии компонентов", Size = new(740, 540), StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false, TopMost = TopMost };
            OverlayInput.Register(dialog);
            licenseWindow = dialog;
            dialog.FormClosed += (_, _) => { if (licenseWindow == dialog) licenseWindow = null; };
            using var stream = typeof(HelpForm).Assembly.GetManifestResourceStream("CommsPanel.licenses.txt");
            using var reader = stream is null ? null : new StreamReader(stream);
            dialog.Controls.Add(new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Text = reader?.ReadToEnd() ?? "" });
            dialog.Show(this);
        };
        Controls.AddRange([title, info, sizeLabel, widthInput, heightInput, cross, applySize, reset, themeLabel, theme, popups, happ, happHint, licenses, ok]); AcceptButton = ok;
        KeyPreview = true; KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Close(); } };
        FormClosed += (_, _) => licenseWindow?.Close();
    }
}
