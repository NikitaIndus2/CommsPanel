using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CommsPanel;

internal sealed class WebServiceView : Panel
{
    private readonly int service;
    private readonly string home;
    private readonly WebView2 browser = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Ui.Bg };
    private readonly Label status = Ui.Label("Загрузка…", 9, Ui.Muted);
    private readonly Panel content = new() { Dock = DockStyle.Fill, BackColor = Ui.Bg };
    private readonly Button retry = Ui.Button("↻");
    private readonly Button external = Ui.Button("В браузере ↗");
    private bool initializing;
    private bool missingRuntime;
    private int lastTitleCount;
    private DateTime lastWebNotice = DateTime.MinValue;
    private readonly System.Windows.Forms.Timer titleFallback = new() { Interval = 1400 };
    private CoreWebView2Environment? environment;
    public event Action<Notice>? NoticeReceived;
    public event Action<int, int>? TitleCountChanged;
    public bool Ready { get; private set; }
    public string Diagnostic => $"ready={Ready}; status={status.Text}; source={browser.CoreWebView2?.Source ?? ""}";
    public async Task<string> PageDiagnosticAsync()
    {
        try { return await browser.ExecuteScriptAsync("JSON.stringify({state:document.readyState,title:document.title})"); }
        catch (Exception e) { return "Page diagnostic: " + e.GetType().Name; }
    }

    public WebServiceView(int service)
    {
        this.service = service;
        home = service == 1 ? "https://discord.com/app" : "https://web.telegram.org/k/";
        Dock = DockStyle.Fill; BackColor = Ui.Bg;
        var tool = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Ui.Panel };
        status.SetBounds(10, 0, 260, 40); status.AutoEllipsis = true; status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        retry.SetBounds(0, 5, 36, 30); external.SetBounds(0, 5, 114, 30);
        tool.Controls.AddRange([status, retry, external]);
        void LayoutTools() { external.Left = tool.ClientSize.Width - 120; retry.Left = external.Left - 42; status.Width = Math.Max(30, retry.Left - 16); }
        tool.Resize += (_, _) => LayoutTools(); LayoutTools();
        retry.Click += async (_, _) => { if (Ready) browser.CoreWebView2?.Reload(); else await InitializeAsync(); };
        external.Click += async (_, _) => {
            if (missingRuntime) { if (await RuntimeInstaller.InstallAsync(FindForm())) await InitializeAsync(); }
            else Ui.OpenUrl(Ready ? (browser.CoreWebView2?.Source ?? home) : home);
        };
        content.Controls.Add(browser); Controls.Add(content); Controls.Add(tool);
        titleFallback.Tick += (_, _) => {
            titleFallback.Stop();
            if ((DateTime.Now - lastWebNotice).TotalSeconds > 3)
                NoticeReceived?.Invoke(new Notice { Service = service, Title = "Новые сообщения", Body = "Открой вкладку " + Ui.ServiceName(service) + "." });
        };
        Disposed += (_, _) => titleFallback.Dispose();
    }

    private bool Allowed(string address)
    {
        if (address == "about:blank") return true;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var u) || u.Scheme != "https") return false;
        static bool Domain(string host, string domain) => host.Equals(domain, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);
        return service == 1 ? Domain(u.Host, "discord.com") || Domain(u.Host, "discordapp.com") || Domain(u.Host, "hcaptcha.com") || Domain(u.Host, "hcaptcha.net")
                            : Domain(u.Host, "telegram.org");
    }

    public async Task InitializeAsync()
    {
        if (Ready || initializing || IsDisposed) return;
        initializing = true; status.Text = "Загрузка «" + Ui.ServiceName(service) + "»…";
        try {
            string dir = Path.Combine(LocalSettings.Root, "WebView", Ui.ServiceName(service));
            Directory.CreateDirectory(dir);
            environment = await CoreWebView2Environment.CreateAsync(userDataFolder: dir);
            _ = browser.Handle;
            await browser.EnsureCoreWebView2Async(environment);
            var core = browser.CoreWebView2;
            missingRuntime = false; external.Text = "В браузере ↗";
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.PermissionRequested += (_, e) => {
                if (e.PermissionKind == CoreWebView2PermissionKind.Notifications && Allowed(e.Uri)) e.State = CoreWebView2PermissionState.Allow;
            };
            core.NavigationStarting += (_, e) => {
                if (Allowed(e.Uri)) return;
                e.Cancel = true; if (e.IsUserInitiated) Ui.OpenUrl(e.Uri);
            };
            core.NewWindowRequested += async (_, e) => {
                if (!Allowed(e.Uri)) { e.Handled = true; if (e.IsUserInitiated) Ui.OpenUrl(e.Uri); return; }
                var deferral = e.GetDeferral();
                try {
                    var popup = new BrowserPopup(environment!);
                    await popup.InitializeAsync();
                    e.NewWindow = popup.Core; e.Handled = true; popup.Show(this.FindForm());
                } catch { e.Handled = true; } finally { deferral.Complete(); }
            };
            core.NotificationReceived += (_, e) => {
                if (!Allowed(e.SenderOrigin)) return;
                lastWebNotice = DateTime.Now; titleFallback.Stop();
                e.Handled = true;
                var n = e.Notification;
                var notice = new Notice { Service = service, Title = n.Title ?? Ui.ServiceName(service), Body = n.Body ?? "",
                    Activate = () => { try { n.ReportClicked(); n.ReportClosed(); } catch { } },
                    Dismiss = () => { try { n.ReportClosed(); } catch { } } };
                n.CloseRequested += (_, _) => { notice.Activate = null; notice.Dismiss = null; };
                try { n.ReportShown(); } catch { }
                NoticeReceived?.Invoke(notice);
            };
            core.DocumentTitleChanged += (_, _) => {
                string title = core.DocumentTitle ?? "";
                var match = System.Text.RegularExpressions.Regex.Match(title, @"\((\d{1,5})\)|\[(\d{1,5})\]");
                int count = 0;
                if (match.Success) int.TryParse(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value, out count);
                else if (title.StartsWith('•') || title.StartsWith('●')) count = 1;
                if (count > lastTitleCount) { titleFallback.Stop(); titleFallback.Start(); }
                lastTitleCount = count;
                TitleCountChanged?.Invoke(service, count);
            };
            core.NavigationCompleted += (_, e) => { status.Text = e.IsSuccess ? Ui.ServiceName(service) + " · веб" : "Ошибка загрузки · ↻"; };
            core.ProcessFailed += (_, _) => { status.Text = "Сбой веб-страницы · ↻"; };
            Ready = true; core.Navigate(home);
        } catch (Exception e) {
            missingRuntime = e is WebView2RuntimeNotFoundException;
            status.Text = missingRuntime ? "Требуется WebView2 Runtime" : "WebView2 недоступен · ↻";
            external.Text = missingRuntime ? "Установить" : "В браузере ↗";
        } finally { initializing = false; }
    }
}

internal sealed class BrowserPopup : Form
{
    private readonly WebView2 view = new() { Dock = DockStyle.Fill };
    private readonly CoreWebView2Environment environment;
    public CoreWebView2? Core => view.CoreWebView2;
    public BrowserPopup(CoreWebView2Environment environment)
    {
        this.environment = environment; Text = "Вход"; Size = new(520, 620); StartPosition = FormStartPosition.CenterParent;
        Controls.Add(view); _ = view.Handle;
    }
    public async Task InitializeAsync() => await view.EnsureCoreWebView2Async(environment);
}
