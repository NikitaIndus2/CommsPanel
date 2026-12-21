using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace CommsPanel;

internal static class SelfTests
{
    private static void Check(bool condition, string description) { if (!condition) throw new Exception(description); }
    public static async Task<string> RunAsync()
    {
        string sample = "Привет | / \\ \n\t мир";
        Check(QueryProtocol.Unescape(QueryProtocol.Escape(sample)) == sample, "escaping round trip");
        var records = QueryProtocol.Records("clid=1 name=One\\sTwo|clid=2 name=A\\pB").ToList();
        Check(records.Count == 2 && records[0].Get("name") == "One Two" && records[1].Get("name") == "A|B", "record parser");
        Check(!QueryProtocol.ValidKey("abc\nquit") && QueryProtocol.ValidKey("ABCD-1234-EFGH"), "key validation");
        Check(WebsitesView.ValidUrl("https://mdc.gtaw.io/") && !WebsitesView.ValidUrl("javascript:alert(1)") && !WebsitesView.ValidUrl("file:///C:/test"), "website addresses");
        var oldPrefs = System.Text.Json.JsonSerializer.Deserialize<Preferences>("{\"Width\":700,\"Height\":500}");
        Check(oldPrefs is { Width: 700, Height: 500 } && oldPrefs.Websites.Any(s => s.Url == "https://mdc.gtaw.io/"), "settings migration");
        var toast = NativeNotifications.Parse(new("test", 2, DateTime.UtcNow.ToFileTimeUtc(), Encoding.UTF8.GetBytes("<toast><visual><binding template='ToastGeneric'><text>Никита</text><text>Привет</text></binding></visual></toast>")));
        Check(toast is {Service: 2, Title: "Никита", Body: "Привет"}, "native toast parsing");

        using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var received = new ConcurrentQueue<string>();
        var server = Task.Run(async () => {
            bool muted = false;
            using var client = await listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.UTF8, false, 4096, true);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, true) { AutoFlush = true, NewLine = "\n" };
            await writer.WriteLineAsync("TS3 Client\n\rWelcome to the TeamSpeak 3 ClientQuery interface");
            while (await reader.ReadLineAsync() is string line) {
                received.Enqueue(line);
                if (line.StartsWith("clientupdate client_input_muted=")) muted = line.EndsWith("=1");
                string response = line.Split(' ')[0] switch {
                    "currentschandlerid" => "schandlerid=1",
                    "whoami" => "clid=1 cid=10",
                    "servervariable" => "virtualserver_name=Test\\sServer virtualserver_id=1 virtualserver_unique_identifier=TESTSERVER",
                    "channellist" => "cid=10 pid=0 channel_order=0 total_clients=2 channel_name=General|cid=11 pid=10 channel_order=0 total_clients=0 channel_name=Child",
                    "clientlist" => "clid=1 cid=10 client_nickname=Me client_type=0 client_unique_identifier=SELF|clid=2 cid=10 client_nickname=Alice client_type=0 client_unique_identifier=ALICE",
                    "clientvariable" => "clid=1 client_input_muted=" + (muted ? "1" : "0"),
                    _ => ""
                };
                if (response.Length > 0) await writer.WriteLineAsync(response);
                await writer.WriteLineAsync("error id=0 msg=ok");
            }
        });
        using var bridge = new TeamSpeakBridge(port);
        var snapshot = new TaskCompletionSource<TsSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var incoming = new TaskCompletionSource<TsMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        bridge.Updated += s => { if (s is not null) snapshot.TrySetResult(s); };
        bridge.Message += m => { if (!m.Outgoing) incoming.TrySetResult(m); };
        bridge.Start("ABCD-1234-EFGH");
        var state = await snapshot.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Check(state.Server == "Test Server" && state.Targets.Count == 3 && state.Channels.Count == 2 && state.Channels[1].Parent == 10 && state.Members.Count == 2, "server snapshot and channel tree");
        Check(state.MicMuted == false && await bridge.ToggleMicrophoneAsync() == true && await bridge.ToggleMicrophoneAsync() == false, "confirmed microphone state and toggle");
        var alice = state.Targets.Single(t => t.Mode == 1);
        await bridge.SendAsync(alice, "Привет | мир");
        Check(received.Any(s => s == "sendtextmessage targetmode=1 target=2 msg=Привет\\s\\p\\sмир"), "private send");
        bool rejected = false;
        try { await bridge.SendAsync(alice with { Identity = "OTHER" }, "test"); } catch (IOException) { rejected = true; }
        Check(rejected, "changed identity rejected");
        bridge.Dispose();
        try { await server.WaitAsync(TimeSpan.FromSeconds(2)); } catch (IOException) { } catch (TimeoutException) { }
        return "PASS: protocol escaping, native toast parsing, key validation, local ClientQuery handshake, roster, channel hierarchy, microphone state/toggle, private send, identity guard.";
    }
}
