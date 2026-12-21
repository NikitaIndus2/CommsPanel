namespace CommsPanel;

internal sealed class TeamSpeakView : Panel
{
    private readonly Label status = Ui.Label("ClientQuery не настроен", 9, Ui.Muted);
    private readonly Button settings = Ui.Button("Настройка");
    private readonly Button microphone = Ui.Button("Микрофон · ?");
    private readonly Panel config = new() { Dock = DockStyle.Top, Height = 105, BackColor = Ui.Panel, Padding = new(10) };
    private readonly TextBox key = new() { UseSystemPasswordChar = true, BackColor = Ui.Raised, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.Font() };
    private readonly CheckBox remember = new() { Text = "Запомнить ключ на этом компьютере", ForeColor = Ui.Muted, BackColor = Ui.Panel, AutoSize = true, Font = Ui.Font(9) };
    private readonly Button connect = Ui.Button("Подключить", true);
    private readonly Button forget = Ui.Button("Забыть");
    private readonly ComboBox target = new() { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Ui.Raised, ForeColor = Ui.Text, Font = Ui.Font(10), FlatStyle = FlatStyle.Flat };
    private readonly RichTextBox log = new() { ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Ui.Bg, ForeColor = Ui.Text, Font = Ui.Font(10), DetectUrls = false, ScrollBars = RichTextBoxScrollBars.Vertical };
    private readonly TextBox message = new() { BackColor = Ui.Raised, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.Font(11), PlaceholderText = "Сообщение…" };
    private readonly Button send = Ui.Button("Отправить", true);
    private readonly Label hint = Ui.Label("Выбери канал или собеседника", 9, Ui.Muted);
    private readonly TreeView tree = new() { Dock = DockStyle.Fill, BackColor = Ui.Bg, ForeColor = Ui.Text, BorderStyle = BorderStyle.None, Font = Ui.Font(9), HideSelection = false, FullRowSelect = true, ShowLines = false, ItemHeight = 23, Indent = 15 };
    private readonly TextBox search = new() { PlaceholderText = "Поиск каналов…", BackColor = Ui.Raised, ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle, Font = Ui.Font(9) };
    private readonly Button filters = Ui.Button("Вид ▾");
    private readonly ContextMenuStrip filterMenu = new();
    private readonly Button join = Ui.Button("Войти в канал");
    private readonly Preferences prefs;
    private readonly HashSet<ulong> expanded = new();
    private TsSnapshot? currentSnapshot;
    private bool rebuildingTree;
    private bool firstTree = true;
    private readonly Dictionary<string, List<TsMessage>> history = new();
    private readonly Dictionary<string, int> unread = new();
    private TeamSpeakBridge? bridge;
    private string? displayed;
    private bool updating;
    private string? savedKey;
    public event Action<Notice>? NoticeReceived;
    public event Action<string>? StatusChanged;
    public string Diagnostic => $"channels={currentSnapshot?.Channels.Count ?? 0}; members={currentSnapshot?.Members.Count ?? 0}; roots={tree.Nodes.Count}; micStateKnown={currentSnapshot?.MicMuted is not null}";

    public TeamSpeakView(Preferences prefs)
    {
        this.prefs = prefs;
        status.TextChanged += (_, _) => StatusChanged?.Invoke(status.Text);
        Dock = DockStyle.Fill; BackColor = Ui.Bg;
        var top = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Ui.Panel };
        status.SetBounds(10, 0, 200, 40); status.AutoEllipsis = true;
        settings.SetBounds(0, 5, 95, 30); microphone.SetBounds(0, 5, 137, 30); microphone.Enabled = false;
        top.Controls.AddRange([status, microphone, settings]);
        top.Resize += (_, _) => { settings.Left = top.Width - 103; microphone.Left = settings.Left - 144; status.Width = Math.Max(30, microphone.Left - 16); };
        settings.Click += (_, _) => { config.Visible = !config.Visible; if (config.Visible) key.Focus(); };
        microphone.Click += async (_, _) => {
            if (bridge is null) return;
            microphone.Enabled = false;
            try { await bridge.ToggleMicrophoneAsync(); }
            catch (Exception e) { status.Text = "Микрофон · " + e.Message; }
            finally { UpdateMicrophone(); }
        };
        var instruction = Ui.Label("TS3 → Настройки → Дополнения → ClientQuery → Settings → API Key", 8.5f, Ui.Muted);
        instruction.SetBounds(10, 3, 500, 23); instruction.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; instruction.AutoEllipsis = true;
        key.SetBounds(10, 29, 180, 26); key.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        connect.SetBounds(0, 28, 94, 29); forget.SetBounds(0, 28, 66, 29);
        remember.Location = new(10, 65); config.Controls.AddRange([instruction, key, connect, forget, remember]);
        void LayoutConfig() { forget.Left = config.Width - 76; connect.Left = forget.Left - 100; key.Width = Math.Max(55, connect.Left - 16); }
        config.Resize += (_, _) => LayoutConfig(); LayoutConfig();
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 70, BackColor = Ui.Panel, Padding = new(10) };
        message.SetBounds(10, 36, 200, 26); send.SetBounds(0, 34, 88, 30); target.SetBounds(10, 6, 250, 25);
        bottom.Controls.AddRange([message, send, target]);
        void LayoutBottom() { target.Width = bottom.Width - 20; send.Left = bottom.Width - 98; message.Width = Math.Max(40, send.Left - 17); }
        bottom.Resize += (_, _) => LayoutBottom(); LayoutBottom();
        var center = new Panel { Dock = DockStyle.Fill, Padding = new(10), BackColor = Ui.Bg };
        hint.Dock = DockStyle.Top; hint.Height = 22; log.Dock = DockStyle.Fill;
        center.Controls.Add(log); center.Controls.Add(hint);
        var chat = new Panel { Dock = DockStyle.Fill }; chat.Controls.Add(center); chat.Controls.Add(bottom);
        var channelPanel = new Panel { Dock = DockStyle.Left, Width = Math.Clamp(prefs.ChannelTreeWidth, 150, 500), Padding = new(10, 4, 7, 7), BackColor = Ui.Panel };
        var channelTitle = Ui.Label("Каналы сервера", 10, Ui.Text, FontStyle.Bold); channelTitle.Dock = DockStyle.Top; channelTitle.Height = 25;
        var searchBar = new Panel { Dock = DockStyle.Top, Height = 33 };
        filters.Dock = DockStyle.Right; filters.Width = 63; search.Dock = DockStyle.Fill;
        searchBar.Controls.Add(search); searchBar.Controls.Add(filters);
        join.Dock = DockStyle.Bottom; join.Height = 30; join.Enabled = false;
        channelPanel.Controls.Add(tree); channelPanel.Controls.Add(join); channelPanel.Controls.Add(searchBar); channelPanel.Controls.Add(channelTitle);
        var splitter = new Splitter { Dock = DockStyle.Left, Width = 4, BackColor = Ui.Line, MinSize = 125, MinExtra = 180 };
        var content = new Panel { Dock = DockStyle.Fill }; content.Controls.Add(chat); content.Controls.Add(splitter); content.Controls.Add(channelPanel);
        splitter.SplitterMoved += (_, _) => { prefs.ChannelTreeWidth = channelPanel.Width; LocalSettings.Save(prefs); };
        content.Resize += (_, _) => { if (content.Width >= 330) channelPanel.Width = Math.Min(Math.Clamp(prefs.ChannelTreeWidth, 150, 500), content.Width - 184); };
        Controls.Add(content); Controls.Add(config); Controls.Add(top);
        search.TextChanged += (_, _) => RenderTree();
        ConfigureFilters();
        filters.Click += (_, _) => ShowFilters();
        tree.AfterExpand += (_, e) => { if (!rebuildingTree && e.Node?.Tag is TsChannel c) expanded.Add(c.Id); };
        tree.AfterCollapse += (_, e) => { if (!rebuildingTree && e.Node?.Tag is TsChannel c) expanded.Remove(c.Id); };
        tree.AfterSelect += (_, _) => { join.Enabled = currentSnapshot is not null && tree.SelectedNode?.Tag is TsChannel c && c.Id != currentSnapshot.ChannelId; if (tree.SelectedNode?.Tag is TsMember member && currentSnapshot is not null) { var t = currentSnapshot.Targets.FirstOrDefault(x => x.Mode == 1 && x.Id == member.Id); if (t is not null) SelectTarget(t.Key); } };
        join.Click += async (_, _) => { if (bridge is not null && tree.SelectedNode?.Tag is TsChannel c) { join.Enabled = false; try { await bridge.JoinChannelAsync(c.Id); } catch (Exception e) { status.Text = "Не удалось войти · " + e.Message; } finally { join.Enabled = tree.SelectedNode?.Tag is TsChannel selected && selected.Id != currentSnapshot?.ChannelId; } } };
        target.SelectedIndexChanged += (_, _) => { if (!updating) DisplayHistory(); };
        connect.Click += (_, _) => Connect();
        key.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Connect(); } };
        forget.Click += (_, _) => { try { LocalSettings.SaveKey(null); savedKey = null; key.Clear(); remember.Checked = false; Stop(); status.Text = "Ключ удалён"; } catch (Exception e) { status.Text = e.Message; } };
        send.Click += async (_, _) => await SendAsync();
        message.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await SendAsync(); } };
        savedKey = LocalSettings.ReadKey(); remember.Checked = !string.IsNullOrEmpty(savedKey);
        if (string.IsNullOrEmpty(savedKey)) savedKey = LocalSettings.FindClientQueryKey();
        key.Text = savedKey;
        config.Visible = string.IsNullOrEmpty(savedKey);
        RefreshEnabled();
    }

    public void StartSaved() { if (!string.IsNullOrEmpty(savedKey)) Connect(); }

    private void OnUi(Action action)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired) { try { BeginInvoke(action); } catch (InvalidOperationException) { } }
        else action();
    }

    private void Stop()
    {
        var old = bridge; bridge = null; old?.Dispose(); UpdateSnapshot(null);
    }

    private void Connect()
    {
        string value = key.Text.Trim();
        if (!QueryProtocol.ValidKey(value)) { status.Text = "Введи корректный API Key ClientQuery"; return; }
        try { LocalSettings.SaveKey(remember.Checked ? value : null); }
        catch (Exception e) { status.Text = "Не удалось сохранить ключ: " + e.Message; return; }
        Stop(); config.Visible = false;
        var b = new TeamSpeakBridge(); bridge = b;
        b.Status += s => OnUi(() => { if (bridge == b) status.Text = s; });
        b.Updated += s => OnUi(() => { if (bridge == b) UpdateSnapshot(s); });
        b.Message += m => OnUi(() => { if (bridge == b) AddMessage(m); });
        b.Start(value);
    }

    private void UpdateSnapshot(TsSnapshot? snapshot)
    {
        if (snapshot?.ServerIdentity != currentSnapshot?.ServerIdentity) { expanded.Clear(); firstTree = true; }
        currentSnapshot = snapshot;
        UpdateMicrophone();
        string? previous = (target.SelectedItem as TsTarget)?.Key;
        updating = true;
        try {
            target.BeginUpdate(); target.Items.Clear();
            if (snapshot is not null) {
                foreach (var t in snapshot.Targets) target.Items.Add(t);
                int idx = -1;
                for (int i = 0; i < target.Items.Count; i++) if (target.Items[i] is TsTarget item && item.Key == previous) { idx = i; break; }
                if (target.Items.Count > 0) target.SelectedIndex = idx >= 0 ? idx : 0;
            }
        } finally { target.EndUpdate(); updating = false; }
        hint.Text = snapshot is null ? "Подключение через запущенный TeamSpeak 3" : "Чат · " + snapshot.Server;
        DisplayHistory(); RefreshEnabled(); RenderTree();
    }

    private void UpdateMicrophone()
    {
        bool? muted = currentSnapshot?.MicMuted;
        microphone.Text = muted switch { true => "Микрофон · выкл", false => "Микрофон · вкл", _ => "Микрофон · ?" };
        microphone.ForeColor = muted switch { true => Color.FromArgb(245, 139, 143), false => Ui.TeamSpeak, _ => Ui.Muted };
        microphone.Enabled = muted is not null && bridge is not null;
    }

    private void ConfigureFilters()
    {
        void Option(string text, bool current, Action<bool> set) {
            var item = new ToolStripMenuItem(text) { Checked = current, CheckOnClick = true, ForeColor = Ui.Text };
            item.CheckedChanged += (_, _) => { set(item.Checked); LocalSettings.Save(prefs); RenderTree(); };
            filterMenu.Items.Add(item);
        }
        Option("Показывать пустые каналы", prefs.ShowEmptyChannels, v => prefs.ShowEmptyChannels = v);
        Option("Показывать пользователей", prefs.ShowTeamSpeakMembers, v => prefs.ShowTeamSpeakMembers = v);
        Option("Показывать число участников", prefs.ShowChannelCounts, v => prefs.ShowChannelCounts = v);
        Option("Показывать разделители", prefs.ShowChannelSpacers, v => prefs.ShowChannelSpacers = v);
        filterMenu.Items.Add(new ToolStripSeparator());
        filterMenu.Items.Add("Развернуть всё", null, (_, _) => { if (currentSnapshot is not null) foreach (var c in currentSnapshot.Channels) expanded.Add(c.Id); RenderTree(); });
        filterMenu.Items.Add("Свернуть всё", null, (_, _) => { expanded.Clear(); firstTree = false; RenderTree(); });
    }

    private void ShowFilters()
    {
        filterMenu.BackColor = Ui.Panel;
        filterMenu.ForeColor = Ui.Text;
        filterMenu.Font = Ui.Font(9);
        foreach (ToolStripItem item in filterMenu.Items) item.ForeColor = Ui.Text;
        filterMenu.Show(filters, new Point(0, filters.Height));
    }
    internal void CloseFilters() => filterMenu.Close();

    protected override void Dispose(bool disposing)
    {
        if (disposing) filterMenu.Dispose();
        base.Dispose(disposing);
    }

    internal async Task RunFilterRegressionAsync()
    {
        static void Check(bool success, string message) { if (!success) throw new InvalidOperationException(message); }
        UpdateSnapshot(new TsSnapshot(1, 1, 10, "Test server", "test-server", [],
            [new(10, 0, 0, "Current", 1), new(11, 10, 0, "Empty", 0), new(12, 10, 11, "[spacer0]", 0), new(13, 0, 10, "Other", 1)],
            [new(1, 10, "Self", false), new(2, 13, "Other user", false)], false));

        for (int pass = 0; pass < 3; pass++) {
            for (int index = 0; index < 4; index++) {
                filters.PerformClick();
                Check(filterMenu.Visible && !filterMenu.IsDisposed, "Filter menu must open");
                var option = (ToolStripMenuItem)filterMenu.Items[index];
                bool previous = option.Checked;
                option.PerformClick();
                filterMenu.Close(ToolStripDropDownCloseReason.ItemClicked);
                await Task.Yield();
                Check(!filterMenu.IsDisposed && !filterMenu.Visible, "Closing a menu must keep it reusable");
                Check(option.Checked != previous, "Menu option must toggle");
                var saved = LocalSettings.Load();
                bool actual = index switch { 0 => saved.ShowEmptyChannels, 1 => saved.ShowTeamSpeakMembers, 2 => saved.ShowChannelCounts, _ => saved.ShowChannelSpacers };
                Check(actual == option.Checked, "Display settings must persist");
            }
            foreach (int index in new[] { 5, 6 }) {
                filters.PerformClick();
                ((ToolStripMenuItem)filterMenu.Items[index]).PerformClick();
                filterMenu.Close(ToolStripDropDownCloseReason.ItemClicked);
                await Task.Yield();
                Check(!filterMenu.IsDisposed, "Expand/collapse must keep menu reusable");
            }
            filters.PerformClick(); filterMenu.Close(ToolStripDropDownCloseReason.AppClicked);
            await Task.Yield();
            Check(!filterMenu.IsDisposed, "Outside-click dismissal must keep menu reusable");
        }
        filters.PerformClick();
        Check(filterMenu.Visible, "Menu must reopen after repeated interactions");
        filterMenu.Close();
    }

    private void RenderTree()
    {
        var s = currentSnapshot;
        ulong? selected = (tree.SelectedNode?.Tag as TsChannel)?.Id;
        var topChannel = (tree.TopNode?.Tag as TsChannel)?.Id;
        var nodes = new Dictionary<ulong, TreeNode>();
        rebuildingTree = true; tree.BeginUpdate();
        try {
            tree.Nodes.Clear();
            if (s is null) { tree.Nodes.Add("Нет подключения"); join.Enabled = false; return; }
            var channels = s.Channels.ToDictionary(c => c.Id);
            var children = s.Channels.GroupBy(c => channels.ContainsKey(c.Parent) ? c.Parent : 0).ToDictionary(g => g.Key, g => g.ToList());
            var members = s.Members.GroupBy(m => m.Channel).ToDictionary(g => g.Key, g => g.ToList());
            string query = search.Text.Trim();
            var visited = new HashSet<ulong>();
            if (firstTree) { ulong id = s.ChannelId; while (channels.TryGetValue(id, out var c) && expanded.Add(id)) id = c.Parent; firstTree = false; }

            IEnumerable<TsChannel> Ordered(List<TsChannel> group) {
                var left = group.OrderBy(c => c.Id).ToList(); ulong after = 0;
                while (left.Count > 0) { int i = left.FindIndex(c => c.Order == after); if (i < 0) i = 0; TsChannel c = left[i]; left.RemoveAt(i); after = c.Id; yield return c; }
            }
            TreeNode? Build(TsChannel c) {
                if (!visited.Add(c.Id)) return null;
                string text = (c.Id == s.ChannelId ? "●  " : "") + c.Name + (prefs.ShowChannelCounts ? $"  [{c.Count}]" : "");
                var node = new TreeNode(text) { Tag = c, ForeColor = c.Id == s.ChannelId ? Ui.TeamSpeak : Ui.Text };
                if (children.TryGetValue(c.Id, out var sub)) foreach (var child in Ordered(sub)) { var n = Build(child); if (n is not null) node.Nodes.Add(n); }
                bool match = query.Length == 0 || c.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
                if (prefs.ShowTeamSpeakMembers && members.TryGetValue(c.Id, out var people)) foreach (var member in people.OrderBy(m => m.Name)) {
                    if (!match && !member.Name.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                    node.Nodes.Add(new TreeNode((member.Talking ? "●  " : "○  ") + member.Name + (member.Id == s.OwnId ? "  (вы)" : "")) { Tag = member, ForeColor = member.Talking ? Ui.TeamSpeak : Ui.Muted });
                }
                if (query.Length > 0 && !match && node.Nodes.Count == 0) return null;
                if (!prefs.ShowEmptyChannels && c.Count == 0 && node.Nodes.Count == 0 && c.Id != s.ChannelId) return null;
                if (!prefs.ShowChannelSpacers && c.Count == 0 && node.Nodes.Count == 0 && c.Id != s.ChannelId && System.Text.RegularExpressions.Regex.IsMatch(c.Name, @"^\[[clr*]?spacer", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return null;
                nodes[c.Id] = node; return node;
            }
            if (children.TryGetValue(0, out var root)) foreach (var c in Ordered(root)) { var n = Build(c); if (n is not null) tree.Nodes.Add(n); }
            foreach (var pair in nodes) if (query.Length > 0 || expanded.Contains(pair.Key)) pair.Value.Expand();
            if (selected is ulong selectedId && nodes.TryGetValue(selectedId, out var selectedNode)) tree.SelectedNode = selectedNode;
            else if (nodes.TryGetValue(s.ChannelId, out var ownNode)) tree.SelectedNode = ownNode;
            if (topChannel is ulong topId && nodes.TryGetValue(topId, out var topNode) && topNode.IsVisible) tree.TopNode = topNode;
            if (tree.Nodes.Count == 0) tree.Nodes.Add("Нет подходящих каналов");
        } finally { tree.EndUpdate(); rebuildingTree = false; }
    }

    private void RefreshEnabled() { bool ready = target.SelectedItem is TsTarget && bridge is not null; message.Enabled = ready; send.Enabled = ready; }
    private void DisplayHistory()
    {
        displayed = (target.SelectedItem as TsTarget)?.Key;
        if (displayed is not null) unread.Remove(displayed);
        log.Clear();
        if (displayed is null || !history.TryGetValue(displayed, out var messages)) {
            log.Text = displayed is null ? "" : "Сообщения появятся здесь после подключения панели.";
            log.ForeColor = Ui.Muted; return;
        }
        foreach (var m in messages) Append(m);
        log.SelectionStart = log.TextLength; log.ScrollToCaret();
    }
    private void Append(TsMessage m)
    {
        log.SelectionStart = log.TextLength; log.SelectionColor = m.Outgoing ? Ui.Accent : Ui.TeamSpeak;
        log.AppendText($"{m.Sender}  ·  {m.Time:HH:mm}\n");
        log.SelectionColor = Ui.Text; log.AppendText(m.Text + "\n\n");
        log.SelectionStart = log.TextLength; log.ScrollToCaret();
    }
    private void AddMessage(TsMessage m)
    {
        if (!history.TryGetValue(m.Target.Key, out var list)) history[m.Target.Key] = list = new();
        list.Add(m); if (list.Count > 200) list.RemoveAt(0);
        if (displayed == m.Target.Key) { if (list.Count == 1) log.Clear(); Append(m); }
        if (!m.Outgoing) {
            if (displayed != m.Target.Key) unread[m.Target.Key] = 1;
            NoticeReceived?.Invoke(new Notice { Service = 3, Title = m.Sender, Body = m.Text, Time = m.Time,
                Activate = () => SelectTarget(m.Target.Key) });
        }
    }
    public void SelectTarget(string targetKey)
    {
        for (int i = 0; i < target.Items.Count; i++) if (target.Items[i] is TsTarget item && item.Key == targetKey) { target.SelectedIndex = i; message.Focus(); return; }
    }
    private async Task SendAsync()
    {
        string text = message.Text.Trim(); var b = bridge;
        if (b is null || target.SelectedItem is not TsTarget t || text.Length == 0) return;
        send.Enabled = false;
        try { await b.SendAsync(t, text); if (message.Text.Trim() == text) message.Clear(); }
        catch (Exception e) { status.Text = "Не отправлено · " + e.Message; }
        finally { RefreshEnabled(); }
    }
    public void Shutdown() => Stop();
}
