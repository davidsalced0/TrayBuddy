using System.IO.Pipes;
using System.Text;

namespace ClaudeTray.App.Services;

/// <summary>
/// Listens on the per-user named pipe and reports every line a hook sends. Each hook run
/// connects, writes one envelope line and disconnects. A new listening instance is created
/// as soon as a client connects, so concurrent hooks (parallel tool calls) don't wait.
/// </summary>
internal sealed class PipeServer : IAsyncDisposable
{
    private const int MaxLineLength = 64 * 1024;

    private readonly string _pipeName;
    private readonly Action<string> _onLine;
    private readonly CancellationTokenSource _cts = new();
    private Task? _acceptLoop;

    public PipeServer(string pipeName, Action<string> onLine)
    {
        _pipeName = pipeName;
        _onLine = onLine;
    }

    public void Start() => _acceptLoop = Task.Run(() => AcceptLoopAsync(_cts.Token));

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync().ConfigureAwait(false);
        if (_acceptLoop is not null)
        {
            try
            {
                await _acceptLoop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        _cts.Dispose();
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream server;
            try
            {
                // CurrentUserOnly: only processes of this user can connect.
                server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.In,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Error($"Cannot create pipe {_pipeName}", ex);
                await Task.Delay(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
                continue;
            }

            try
            {
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                await server.DisposeAsync().ConfigureAwait(false);
                throw;
            }
            catch (IOException ex)
            {
                AppLog.Error("Pipe connection failed", ex);
                await server.DisposeAsync().ConfigureAwait(false);
                continue;
            }

            _ = Task.Run(() => ReadClientAsync(server, ct), ct);
        }
    }

    private async Task ReadClientAsync(NamedPipeServerStream server, CancellationToken ct)
    {
        await using (server.ConfigureAwait(false))
        {
            try
            {
                using var reader = new StreamReader(server, Encoding.UTF8);
                while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
                {
                    if (line.Length is > 0 and <= MaxLineLength)
                    {
                        _onLine(line);
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (IOException ex)
            {
                AppLog.Error("Pipe read failed", ex);
            }
        }
    }
}
