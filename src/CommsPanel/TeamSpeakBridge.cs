namespace CommsPanel;

internal sealed record TsTarget(ulong Handler, int Mode, ulong Id, string Label, string Identity = "")
{
    public override string ToString() => Label;
    public string Key => $"{Handler}:{Mode}:{Id}:{Identity}";
}
internal sealed record TsChannel(ulong Id, ulong Parent, ulong Order, string Name, int Count);
internal sealed record TsMember(ulong Id, ulong Channel, string Name, bool Talking);
internal sealed record TsSnapshot(ulong Handler, ulong OwnId, ulong ChannelId, string Server, string ServerIdentity, IReadOnlyList<TsTarget> Targets, IReadOnlyList<TsChannel> Channels, IReadOnlyList<TsMember> Members, bool? MicMuted);
internal sealed record TsMessage(TsTarget Target, string Sender, string Text, DateTime Time, bool Outgoing = false);

internal sealed class TeamSpeakBridge : IDisposable
{
    private readonly int port;
    public TeamSpeakBridge(int port = 25639) { this.port = port; }
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim operation = new(1, 1);
    private readonly object sync = new();
    private QuerySession? session;
    private TsSnapshot? snapshot;
    public event Action<string>? Status;
    public event Action<TsSnapshot?>? Updated;
    public event Action<TsMessage>? Message;

    public void Start(string key) => _ = RunAsync(key);

    private async Task RunAsync(string key)
    {
        var token = stop.Token;
        while (!token.IsCancellationRequested) {
            using var q = new QuerySession();
            try {
                Status?.Invoke("Подключение к ClientQuery…");
                q.Notification += OnNotification;
                await q.ConnectAsync(key, port, token);
                await q.CommandAsync("clientnotifyregister schandlerid=0 event=notifytextmessage", token);
                lock (sync) session = q;
                Status?.Invoke("ClientQuery подключён");
                while (!token.IsCancellationRequested) {
                    await operation.WaitAsync(token);
                    try { await RefreshAsync(q, token); }
                    finally { operation.Release(); }
                    await Task.Delay(TimeSpan.FromSeconds(15), token);
                }
            } catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch (QueryAuthenticationException) { Status?.Invoke("Ключ ClientQuery отклонён. Проверь настройки."); break; }
            catch (QueryException e) { Status?.Invoke("Ошибка ClientQuery: " + e.Message); }
            catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException or TimeoutException or OperationCanceledException) {
                Status?.Invoke("Нет связи с ClientQuery. Проверь TS3 и плагин.");
            }
            finally {
                lock (sync) { if (ReferenceEquals(session, q)) session = null; snapshot = null; }
                Updated?.Invoke(null);
            }
            try { await Task.Delay(TimeSpan.FromSeconds(8), token); } catch (OperationCanceledException) { break; }
        }
    }

    private static ulong Number(string s) => ulong.TryParse(s, out var n) ? n : 0;
    private static string ServerFingerprint(Dictionary<string, string> f)
    {
        return f.Get("virtualserver_unique_identifier");
    }

    private async Task RefreshAsync(QuerySession q, CancellationToken token)
    {
        ulong handler = Number(QueryProtocol.Fields(await q.CommandAsync("currentschandlerid", token)).Get("schandlerid"));
        if (handler == 0) { SetSnapshot(null); Status?.Invoke("Подключись к серверу в TeamSpeak 3"); return; }
        await q.CommandAsync($"use schandlerid={handler}", token);
        Dictionary<string, string> me;
        try { me = QueryProtocol.Fields(await q.CommandAsync("whoami", token)); }
        catch (QueryException) { SetSnapshot(null); Status?.Invoke("Подключись к серверу в TeamSpeak 3"); return; }
        ulong own = Number(me.Get("clid")), cid = Number(me.Get("cid"));
        if (own == 0 || cid == 0) { SetSnapshot(null); Status?.Invoke("Ожидание подключения к серверу"); return; }
        var serverInfo = QueryProtocol.Fields(await q.CommandAsync("servervariable virtualserver_name virtualserver_id virtualserver_unique_identifier", token));
        string server = serverInfo.Get("virtualserver_name");
        ulong serverId = Number(serverInfo.Get("virtualserver_id"));
        var channels = QueryProtocol.Records(await q.CommandAsync("channellist", token)).ToList();
        var clients = QueryProtocol.Records(await q.CommandAsync("clientlist -uid -voice", token)).ToList();
        string channelName = channels.FirstOrDefault(c => Number(c.Get("cid")) == cid)?.Get("channel_name") ?? cid.ToString();
        var targets = new List<TsTarget> { new(handler, 2, cid, "Канал · " + channelName) };
        if (serverId != 0) targets.Add(new(handler, 3, serverId, "Сервер · " + server));
        foreach (var c in clients.Where(c => c.Get("client_type") == "0" && Number(c.Get("clid")) != own)
                     .OrderBy(c => c.Get("client_nickname"), StringComparer.CurrentCultureIgnoreCase)) {
            ulong id = Number(c.Get("clid"));
            if (id != 0) targets.Add(new(handler, 1, id, "Лично · " + c.Get("client_nickname"), c.Get("client_unique_identifier")));
        }
        var tree = channels.Select(c => new TsChannel(Number(c.Get("cid")), Number(c.Get("pid")), Number(c.Get("channel_order")), c.Get("channel_name"), int.TryParse(c.Get("total_clients"), out int count) ? count : 0)).Where(c => c.Id != 0).ToArray();
        var members = clients.Where(c => c.Get("client_type") == "0").Select(c => new TsMember(Number(c.Get("clid")), Number(c.Get("cid")), c.Get("client_nickname"), c.Get("client_flag_talking") == "1")).ToArray();
        bool? mic = null;
        try { mic = await ReadMicrophoneAsync(q, own, token); } catch (QueryException) { }
        SetSnapshot(new(handler, own, cid, server, ServerFingerprint(serverInfo), targets, tree, members, mic));
        Status?.Invoke("На сервере · " + server);
    }

    private void SetSnapshot(TsSnapshot? value) { lock (sync) snapshot = value; Updated?.Invoke(value); }

    private void OnNotification(string line)
    {
        if (!line.StartsWith("notifytextmessage ", StringComparison.Ordinal)) return;
        var f = QueryProtocol.Fields(line);
        TsSnapshot? s; lock (sync) s = snapshot;
        if (s is null) return;
        ulong handler = Number(f.Get("schandlerid"));
        if (handler != 0 && handler != s.Handler) return;
        ulong senderId = Number(f.Get("invokerid"));
        if (senderId == s.OwnId || senderId == 0) return;
        int.TryParse(f.Get("targetmode"), out int mode);
        string sender = f.Get("invokername"), text = f.Get("msg");
        if (text.Length == 0) text = f.Get("message");
        if (text.Length == 0) return;
        TsTarget? target = mode switch {
            1 => s.Targets.FirstOrDefault(t => t.Mode == 1 && t.Id == senderId) ?? new(s.Handler, 1, senderId, "Лично · " + sender, f.Get("invokeruid")),
            2 => s.Targets.FirstOrDefault(t => t.Mode == 2),
            3 => s.Targets.FirstOrDefault(t => t.Mode == 3), _ => null
        };
        if (target is not null) Message?.Invoke(new(target, sender, text, DateTime.Now));
    }

    public async Task SendAsync(TsTarget target, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Введите сообщение.");
        if (System.Text.Encoding.UTF8.GetByteCount(text) > 8192) throw new ArgumentException("Сообщение превышает 8192 байта.");
        var token = stop.Token;
        await operation.WaitAsync(token);
        try {
            QuerySession q; TsSnapshot s;
            lock (sync) {
                q = session ?? throw new IOException("Нет соединения с TeamSpeak.");
                s = snapshot ?? throw new IOException("Нет подключения к серверу.");
            }
            if (s.Handler != target.Handler) throw new IOException("Сервер изменился. Выбери получателя заново.");
            await q.CommandAsync($"use schandlerid={target.Handler}", token);
            var serverInfo = QueryProtocol.Fields(await q.CommandAsync("servervariable virtualserver_name virtualserver_id virtualserver_unique_identifier", token));
            if (string.IsNullOrEmpty(s.ServerIdentity) || ServerFingerprint(serverInfo) != s.ServerIdentity)
                throw new IOException("Сервер изменился. Выбери получателя заново.");
            if (target.Mode == 2) {
                var me = QueryProtocol.Fields(await q.CommandAsync("whoami", token));
                if (Number(me.Get("cid")) != target.Id) throw new IOException("Канал изменился. Выбери получателя заново.");
            }
            // Client IDs can be reused after a disconnect. Verify the identity before sending privately.
            if (target.Mode == 1) {
                if (string.IsNullOrEmpty(target.Identity)) throw new IOException("Не удалось подтвердить получателя. Обнови список.");
                var clients = QueryProtocol.Records(await q.CommandAsync("clientlist -uid", token));
                if (!clients.Any(c => Number(c.Get("clid")) == target.Id && c.Get("client_unique_identifier") == target.Identity))
                    throw new IOException("Получатель изменился. Выбери его заново.");
            }
            if (!s.Targets.Any(t => t.Key == target.Key)) throw new IOException("Получатель больше недоступен. Обнови список.");
            await q.CommandAsync($"sendtextmessage targetmode={target.Mode} target={target.Id} msg={QueryProtocol.Escape(text)}", token);
            Message?.Invoke(new(target, "Вы", text, DateTime.Now, true));
        } finally { operation.Release(); }
    }

    public async Task JoinChannelAsync(ulong channelId)
    {
        var token = stop.Token;
        await operation.WaitAsync(token);
        try {
            QuerySession q; TsSnapshot s;
            lock (sync) { q = session ?? throw new IOException("Нет соединения"); s = snapshot ?? throw new IOException("Нет сервера"); }
            if (!s.Channels.Any(c => c.Id == channelId)) throw new IOException("Канал недоступен");
            await q.CommandAsync($"use schandlerid={s.Handler}", token);
            var serverInfo = QueryProtocol.Fields(await q.CommandAsync("servervariable virtualserver_name virtualserver_id virtualserver_unique_identifier", token));
            if (string.IsNullOrEmpty(s.ServerIdentity) || ServerFingerprint(serverInfo) != s.ServerIdentity) throw new IOException("Сервер изменился");
            var me = QueryProtocol.Fields(await q.CommandAsync("whoami", token));
            if (Number(me.Get("clid")) != s.OwnId) throw new IOException("Соединение изменилось");
            await q.CommandAsync($"clientmove clid={s.OwnId} cid={channelId}", token);
            await RefreshAsync(q, token);
        } finally { operation.Release(); }
    }

    private static async Task<bool?> ReadMicrophoneAsync(QuerySession q, ulong ownId, CancellationToken token)
    {
        var fields = QueryProtocol.Fields(await q.CommandAsync($"clientvariable clid={ownId} client_input_muted", token));
        return fields.Get("client_input_muted") switch { "0" => false, "1" => true, _ => null };
    }

    public async Task<bool?> ToggleMicrophoneAsync()
    {
        var token = stop.Token;
        await operation.WaitAsync(token);
        try {
            QuerySession q; TsSnapshot s;
            lock (sync) { q = session ?? throw new IOException("Нет соединения"); s = snapshot ?? throw new IOException("Нет сервера"); }
            await q.CommandAsync($"use schandlerid={s.Handler}", token);
            var me = QueryProtocol.Fields(await q.CommandAsync("whoami", token));
            if (Number(me.Get("clid")) != s.OwnId) throw new IOException("Соединение изменилось");
            bool? before = await ReadMicrophoneAsync(q, s.OwnId, token);
            if (before is null) throw new IOException("Не удалось определить состояние микрофона");
            await q.CommandAsync($"clientupdate client_input_muted={(before.Value ? 0 : 1)}", token);
            bool? after = await ReadMicrophoneAsync(q, s.OwnId, token);
            SetSnapshot(s with { MicMuted = after });
            return after;
        } finally { operation.Release(); }
    }

    public void Dispose() { stop.Cancel(); lock (sync) session?.Dispose(); }
}
