using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;

namespace CommsPanel;

// Windows 10/11 stores desktop toast notifications in this per-user database.
// Open it read-only and filter the two selected desktop application identities in SQL.
internal sealed class NativeNotifications : IDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly HashSet<string> seen = new();
    private readonly string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Notifications", "wpndatabase.db");
    public event Action<Notice, bool>? Received;
    public event Action<string>? Status;
    public void Start() => _ = RunAsync();

    private async Task RunAsync()
    {
        bool initial = true;
        while (!stop.IsCancellationRequested) {
            try {
                var rows = await Task.Run(() => Read(path), stop.Token);
                if (stop.IsCancellationRequested) return;
                foreach (var row in rows.OrderBy(r => r.Arrived)) {
                    if (!seen.Add(row.Key)) continue;
                    var notice = Parse(row);
                    if (notice is not null) Received?.Invoke(notice, !initial);
                }
                if (seen.Count > 2000) { seen.Clear(); foreach (var row in rows) seen.Add(row.Key); }
                initial = false;
                Status?.Invoke("Уведомления Windows · подключены");
            } catch (OperationCanceledException) { return; }
            catch { Status?.Invoke("Уведомления Windows · недоступны"); }
            try { await Task.Delay(1500, stop.Token); } catch (OperationCanceledException) { return; }
        }
    }

    internal sealed record Row(string Key, int Service, long Arrived, byte[] Payload);
    internal static Notice? Parse(Row row)
    {
        try {
            bool unicode = (row.Payload.Length > 2 && row.Payload[0] == 0xff && row.Payload[1] == 0xfe) || (row.Payload.Length > 3 && row.Payload[1] == 0);
            string xml = (unicode ? Encoding.Unicode : Encoding.UTF8).GetString(row.Payload).Trim('\0', '\ufeff');
            using var reader = System.Xml.XmlReader.Create(new StringReader(xml), new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2_000_000 });
            var doc = XDocument.Load(reader);
            var texts = doc.Descendants().Where(x => x.Name.LocalName == "text" && x.Attribute("placement")?.Value != "attribution").Select(x => x.Value.Trim()).Where(x => x.Length > 0).ToArray();
            if (texts.Length == 0) return null;
            DateTime time; try { time = DateTime.FromFileTimeUtc(row.Arrived).ToLocalTime(); } catch { time = DateTime.Now; }
            return new Notice { Service = row.Service, Title = texts[0], Body = string.Join("\n", texts.Skip(1)), Time = time };
        } catch { return null; }
    }

    internal static List<Row> Read(string path)
    {
        IntPtr db = IntPtr.Zero, stmt = IntPtr.Zero;
        try {
            if (sqlite3_open_v2(path, out db, 1, IntPtr.Zero) != 0) throw new IOException("Windows notification database unavailable");
            sqlite3_busy_timeout(db, 500);
            const string sql = "SELECT n.Id, n.ArrivalTime, h.PrimaryId, n.Payload FROM Notification n JOIN NotificationHandler h ON h.RecordId=n.HandlerId WHERE lower(n.Type)='toast' AND (lower(h.PrimaryId) LIKE '%discord%' OR lower(h.PrimaryId) LIKE '%telegram%') AND lower(h.PrimaryId) NOT LIKE '%yourphone%' ORDER BY n.ArrivalTime DESC LIMIT 200";
            if (sqlite3_prepare_v2(db, sql, -1, out stmt, IntPtr.Zero) != 0) throw new IOException("Unsupported notification schema");
            var result = new List<Row>();
            int code;
            while ((code = sqlite3_step(stmt)) == 100) {
                long id = sqlite3_column_int64(stmt, 0), arrived = sqlite3_column_int64(stmt, 1);
                string appId = Marshal.PtrToStringUTF8(sqlite3_column_text(stmt, 2)) ?? "";
                int service = appId.Contains("discord", StringComparison.OrdinalIgnoreCase) ? 1 : 2;
                int length = sqlite3_column_bytes(stmt, 3);
                if (length <= 0 || length > 2_000_000) continue;
                byte[] payload = new byte[length]; Marshal.Copy(sqlite3_column_blob(stmt, 3), payload, 0, length);
                result.Add(new Row($"{appId}:{id}:{arrived}", service, arrived, payload));
            }
            if (code != 101) throw new IOException("Could not read Windows notifications");
            return result;
        } finally { if (stmt != IntPtr.Zero) sqlite3_finalize(stmt); if (db != IntPtr.Zero) sqlite3_close(db); }
    }

    public void Dispose() => stop.Cancel();
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out IntPtr db, int flags, IntPtr vfs);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_busy_timeout(IntPtr db, int ms);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int bytes, out IntPtr stmt, IntPtr tail);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_step(IntPtr stmt);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern long sqlite3_column_int64(IntPtr stmt, int col);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr sqlite3_column_blob(IntPtr stmt, int col);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_column_bytes(IntPtr stmt, int col);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_close(IntPtr db);
}
