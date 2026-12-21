using System.Net;
using System.Net.Sockets;
using System.Text;

namespace CommsPanel;

internal sealed class QuerySession : IDisposable
{
    private readonly TcpClient client = new();
    private readonly SemaphoreSlim commands = new(1, 1);
    private readonly object sync = new();
    private StreamWriter? writer;
    private TaskCompletionSource<string>? pending;
    private bool disposed;
    public event Action<string>? Notification;
    public event Action? Disconnected;

    public async Task ConnectAsync(string key, int port = 25639, CancellationToken token = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(6));
        await client.ConnectAsync(IPAddress.Loopback, port, timeout.Token);
        var stream = client.GetStream();
        writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
        _ = ReadLoopAsync(new StreamReader(stream, Encoding.UTF8, false, 4096, leaveOpen: true));
        try { await CommandAsync("auth apikey=" + key, token); }
        catch (QueryException e) { throw new QueryAuthenticationException(e.Message); }
    }

    public async Task<string> CommandAsync(string command, CancellationToken token = default)
    {
        await commands.WaitAsync(token);
        try {
            TaskCompletionSource<string> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (sync) {
                if (disposed || writer is null) throw new IOException("Соединение закрыто");
                pending = response;
            }
            await writer.WriteLineAsync(command.AsMemory(), token);
            // A timed-out reply makes the stream ambiguous, so close it before another command.
            try { return await response.Task.WaitAsync(TimeSpan.FromSeconds(8), token); }
            catch { Dispose(); throw; }
        }
        finally { lock (sync) pending = null; commands.Release(); }
    }

    private async Task ReadLoopAsync(StreamReader reader)
    {
        var lines = new List<string>();
        try {
            while (await reader.ReadLineAsync() is string line) {
                line = line.TrimEnd('\r');
                if (line.Length == 0) continue;
                if (line.StartsWith("notify", StringComparison.Ordinal)) { Notification?.Invoke(line); continue; }
                TaskCompletionSource<string>? target;
                lock (sync) target = pending;
                if (line.StartsWith("error ", StringComparison.Ordinal)) {
                    var fields = QueryProtocol.Fields(line);
                    if (target is not null) {
                        if (fields.Get("id") == "0") target.TrySetResult(string.Join("\n", lines));
                        else target.TrySetException(new QueryException(fields.Get("id"), fields.Get("msg")));
                    }
                    lines.Clear();
                } else if (target is not null) lines.Add(line);
            }
        } catch (IOException) { } catch (ObjectDisposedException) { }
        finally { reader.Dispose(); Dispose(); Disconnected?.Invoke(); }
    }

    public void Dispose()
    {
        lock (sync) {
            if (disposed) return;
            disposed = true;
            pending?.TrySetException(new IOException("Соединение с TeamSpeak закрыто"));
            client.Dispose();
        }
    }
}

internal sealed class QueryException(string id, string message) : Exception($"TeamSpeak: {message} ({id})");
internal sealed class QueryAuthenticationException(string message) : Exception(message);
