using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CommsPanel;

internal sealed class WebsitesView : Panel
{
    private readonly Preferences prefs;
    private readonly ComboBox sites = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Font = Ui.Font(), BackColor = Ui.Raised, ForeColor = Ui.Text };
    private readonly TextBox name = new() { PlaceholderText = "Название", Dock = DockStyle.Left, Width = 135, Font = Ui.Font(), BackColor = Ui.Raised, ForeColor = Ui.Text };
    private readonly TextBox address = new() { PlaceholderText = "https://…", Dock = DockStyle.Fill, Font = Ui.Font(), BackColor = Ui.Raised, ForeColor = Ui.Text };
    private readonly WebView2 browser = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Ui.Bg };
    private readonly Label status = Ui.Label("Выбери сайт", 8.5f, Ui.Muted);
    private bool initializing;
    private bool refreshing;
    private string? loadedEntryUrl;
    private CoreWebView2Environment? environment;
    public string Diagnostic => $"ready={browser.CoreWebView2 is not null}; source={browser.CoreWebView2?.Source}; {status.Text}";

    public WebsitesView(Preferences prefs)
    {
        this.prefs = prefs;
        prefs.Websites ??= [];
        Dock = DockStyle.Fill; BackColor = Ui.Bg;
        var top = new Panel { Dock = DockStyle.Top, Height = 38, Padding = new(8, 5, 8, 5), BackColor = Ui.Panel };
        var reload = Ui.Button("↻"); reload.Dock = DockStyle.Right; reload.Width = 35;
        var back = Ui.Button("←"); back.Dock = DockStyle.Left; back.Width = 35;
        var external = Ui.Button("↗"); external.Dock = DockStyle.Right; external.Width = 35;
        top.Controls.Add(sites); top.Controls.Add(back); top.Controls.Add(external); top.Controls.Add(reload);
        var edit = new Panel { Dock = DockStyle.Top, Height = 38, Padding = new(8, 5, 8, 5), BackColor = Ui.Panel };
        var add = Ui.Button("+"); add.Dock = DockStyle.Right; add.Width = 35;
        var save = Ui.Button("Сохранить"); save.Dock = DockStyle.Right; save.Width = 100;
        var remove = Ui.Button("−"); remove.Dock = DockStyle.Right; remove.Width = 35;
        edit.Controls.Add(address); edit.Controls.Add(name); edit.Controls.Add(add); edit.Controls.Add(save); edit.Controls.Add(remove);
        status.Dock = DockStyle.Bottom; status.Height = 25; status.Padding = new(8, 0, 0, 0);
        Controls.Add(browser); Controls.Add(status); Controls.Add(edit); Controls.Add(top);
        sites.SelectedIndexChanged += async (_, _) => { if (!refreshing) { FillEditor(); await OpenSelectedAsync(); } };
        add.Click += async (_, _) => { if (!ValidEntry()) return; var site = new SavedWebsite { Name = name.Text.Trim(), Url = address.Text.Trim() }; prefs.Websites.Add(site); LocalSettings.Save(prefs); RefreshSites(site); await OpenSelectedAsync(); };
        save.Click += async (_, _) => { if (!ValidEntry() || sites.SelectedItem is not SavedWebsite site) return; site.Name = name.Text.Trim(); site.Url = address.Text.Trim(); LocalSettings.Save(prefs); RefreshSites(site); await OpenSelectedAsync(); };
        remove.Click += async (_, _) => { if (sites.SelectedItem is not SavedWebsite site) return; prefs.Websites.Remove(site); LocalSettings.Save(prefs); RefreshSites(); await OpenSelectedAsync(); };
        reload.Click += async (_, _) => { if (browser.CoreWebView2 is not null) browser.CoreWebView2.Reload(); else await OpenSelectedAsync(); };
        back.Click += (_, _) => { if (browser.CoreWebView2?.CanGoBack == true) browser.CoreWebView2.GoBack(); };
        external.Click += (_, _) => Ui.OpenUrl(browser.CoreWebView2?.Source ?? address.Text);
        RefreshSites();
    }

    internal static bool ValidUrl(string text) => Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u) && u.Scheme == "https" && !string.IsNullOrEmpty(u.Host) && string.IsNullOrEmpty(u.UserInfo);
    private bool ValidEntry()
    {
        if (name.Text.Trim().Length is < 1 or > 60) { status.Text = "Название должно содержать от 1 до 60 символов"; return false; }
        if (!ValidUrl(address.Text)) { status.Text = "Введи полный адрес сайта с https://"; return false; }
        return true;
    }
    private void FillEditor() { name.Text = (sites.SelectedItem as SavedWebsite)?.Name ?? ""; address.Text = (sites.SelectedItem as SavedWebsite)?.Url ?? ""; }
    private void RefreshSites(SavedWebsite? selected = null)
    {
        refreshing = true;
        sites.Items.Clear(); foreach (var item in prefs.Websites) sites.Items.Add(item);
        if (selected is not null) sites.SelectedItem = selected;
        else if (sites.Items.Count > 0) sites.SelectedIndex = 0;
        refreshing = false; FillEditor();
    }
    public async Task OpenSelectedAsync()
    {
        if (initializing || IsDisposed) return;
        if (browser.CoreWebView2 is null) {
            initializing = true;
            try {
                status.Text = "Подготовка браузера…";
                environment = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(LocalSettings.Root, "SitesBrowser"));
                _ = browser.Handle; await browser.EnsureCoreWebView2Async(environment);
                var core = browser.CoreWebView2 ?? throw new InvalidOperationException("WebView2 initialization did not complete");
                core.Settings.IsPasswordAutosaveEnabled = false;
                core.Settings.IsGeneralAutofillEnabled = false;
                core.NavigationStarting += (_, e) => { if (e.Uri != "about:blank" && !ValidUrl(e.Uri)) { e.Cancel = true; status.Text = "Поддерживаются адреса HTTPS"; } };
                core.NavigationCompleted += (_, e) => status.Text = e.IsSuccess ? "Готово · " + new Uri(core.Source).Host : "Ошибка загрузки · " + e.WebErrorStatus;
                core.NewWindowRequested += async (_, e) => {
                    e.Handled = true;
                    if (!ValidUrl(e.Uri)) return;
                    var deferral = e.GetDeferral();
                    try {
                        var popup = new SitePopup(environment!, FindForm()?.TopMost ?? true);
                        await popup.InitializeAsync(); e.NewWindow = popup.Core; popup.Show(FindForm());
                    } catch { status.Text = "Не удалось открыть новое окно"; }
                    finally { deferral.Complete(); }
                };
            } catch (Exception e) {
                status.Text = e is WebView2RuntimeNotFoundException ? "Требуется Microsoft Edge WebView2 Runtime · открой ↗" : "Ошибка браузера · " + e.GetType().Name;
                return;
            } finally { initializing = false; }
        }
        var readyCore = browser.CoreWebView2;
        if (readyCore is null) return;
        string? url = (sites.SelectedItem as SavedWebsite)?.Url;
        if (url is null) { loadedEntryUrl = null; readyCore.Navigate("about:blank"); status.Text = "Добавь сайт через поля названия и адреса и кнопку +"; return; }
        if (!ValidUrl(url)) { status.Text = "Некорректный адрес сохранённого сайта"; return; }
        if (loadedEntryUrl == url) return;
        loadedEntryUrl = url;
        readyCore.Navigate(url);
    }

    public async Task<string> CaptureDiagnosticAsync(string imagePath)
    {
        try {
            if (browser.CoreWebView2 is null) return Diagnostic;
            using (var file = File.Create(imagePath)) await browser.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file);
            return await browser.ExecuteScriptAsync("JSON.stringify({state:document.readyState,title:document.title})");
        } catch (Exception e) { return e.GetType().Name; }
    }
}

internal sealed class SitePopup : Form
{
    private readonly WebView2 browser = new() { Dock = DockStyle.Fill };
    private readonly CoreWebView2Environment environment;
    public CoreWebView2? Core => browser.CoreWebView2;
    public SitePopup(CoreWebView2Environment environment, bool topmost)
    {
        OverlayInput.Register(this);
        this.environment = environment; Text = "Окно сайта"; Size = new(640, 650); StartPosition = FormStartPosition.CenterParent; TopMost = topmost;
        Controls.Add(browser); _ = browser.Handle;
    }
    protected override bool ShowWithoutActivation => OverlayInput.Gaming || base.ShowWithoutActivation;
    public async Task InitializeAsync()
    {
        await browser.EnsureCoreWebView2Async(environment);
        browser.CoreWebView2.NavigationStarting += (_, e) => { if (e.Uri != "about:blank" && !WebsitesView.ValidUrl(e.Uri)) e.Cancel = true; };
        browser.CoreWebView2.WindowCloseRequested += (_, _) => Close();
    }
}
