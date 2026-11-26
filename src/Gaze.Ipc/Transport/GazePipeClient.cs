using System.IO.Pipes;
using Gaze.Ipc.Messages;
using Microsoft.Extensions.Logging;

namespace Gaze.Ipc.Transport;

/// <summary>
/// Full-duplex named pipe client with bounded connect timeout and clean disposal.
/// </summary>
public sealed class GazePipeClient : IAsyncDisposable
{
    private readonly string _pipeName;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    private NamedPipeClientStream? _stream;
    private CancellationTokenSource? _readCts;
    private Task? _readLoop;
    private bool _disposed;

    public GazePipeClient(string pipeName, ILogger logger)
    {
        _pipeName = pipeName;
        _logger = logger;
    }

    public bool IsConnected => _stream?.IsConnected == true;

    public async Task ConnectAsync(
        Func<IpcMessage, Task>? onMessage,
        Action? onDisconnected = null,
        int timeoutMs = 5000,
        CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _stream = new NamedPipeClientStream(
            ".",
            _pipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.WriteThrough);

        await _stream.ConnectAsync(timeoutMs, ct).ConfigureAwait(false);

        if (onMessage != null)
        {
            _readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var readToken = _readCts.Token;
            _readLoop = Task.Run(() => ReadLoopAsync(_stream, onMessage, onDisconnected, readToken), CancellationToken.None);
        }
    }

    public async Task SendAsync(IpcMessage message, CancellationToken ct = default)
    {
        var s = _stream ?? throw new InvalidOperationException("Not connected.");
        await _writeLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await PipeFraming.WriteMessageAsync(s, message, ct).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    /// <summary>One-shot request/response helper for single-instance CLI commands.</summary>
    public static async Task<IpcMessage?> RequestOnceAsync(
        string pipeName,
        IpcMessage request,
        int timeoutMs = 2000,
        CancellationToken ct = default)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(timeoutMs, ct).ConfigureAwait(false);
        await PipeFraming.WriteMessageAsync(pipe, request, ct).ConfigureAwait(false);
        var (_, resp) = await PipeFraming.ReadMessageAsync(pipe, null, ct).ConfigureAwait(false);
        return resp;
    }

    private async Task ReadLoopAsync(
        NamedPipeClientStream stream,
        Func<IpcMessage, Task> onMessage,
        Action? onDisconnected,
        CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && stream.IsConnected)
            {
                var (eof, msg) = await PipeFraming.ReadMessageAsync(stream, _logger, ct).ConfigureAwait(false);
                if (eof) break;
                if (msg != null)
                    await onMessage(msg).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        finally
        {
            onDisconnected?.Invoke();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        if (_readCts != null)
        {
            await _readCts.CancelAsync().ConfigureAwait(false);
            _readCts.Dispose();
        }
        if (_stream != null)
        {
            await _stream.DisposeAsync().ConfigureAwait(false);
        }
        if (_readLoop != null)
        {
            try { await _readLoop.ConfigureAwait(false); } catch { /* ignore */ }
        }
        _writeLock.Dispose();
    }
}
