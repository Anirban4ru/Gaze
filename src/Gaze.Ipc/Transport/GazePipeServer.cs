using System.IO.Pipes;
using Gaze.Ipc.Messages;
using Microsoft.Extensions.Logging;

namespace Gaze.Ipc.Transport;

/// <summary>
/// Full-duplex named pipe server with user-only ACL, serialised writes, and resilient client accept loop.
/// </summary>
public sealed class GazePipeServer : IAsyncDisposable
{
    private readonly string _pipeName;
    private readonly ILogger _logger;
    private readonly Func<IpcMessage, Task>? _onMessage;
    private readonly Action? _onClientConnected;
    private readonly Action? _onClientDisconnected;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    private CancellationTokenSource? _cts;
    private Task? _acceptLoop;
    private volatile NamedPipeServerStream? _activeStream;
    private bool _disposed;

    private static readonly Action<ILogger, string, Exception?> s_logListening =
        LoggerMessage.Define<string>(LogLevel.Debug, new EventId(2101, nameof(Start)),
            "Pipe server listening on {PipeName}");

    private static readonly Action<ILogger, string, Exception?> s_logConnected =
        LoggerMessage.Define<string>(LogLevel.Information, new EventId(2102, nameof(AcceptLoopAsync)),
            "Client connected to pipe {PipeName}");

    private static readonly Action<ILogger, string, Exception?> s_logDisconnected =
        LoggerMessage.Define<string>(LogLevel.Information, new EventId(2103, nameof(AcceptLoopAsync)),
            "Client disconnected from pipe {PipeName}");

    private static readonly Action<ILogger, string, Exception?> s_logLoopErr =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(2104, nameof(AcceptLoopAsync)),
            "Pipe loop error on {PipeName}");

    public GazePipeServer(
        string pipeName,
        ILogger logger,
        Func<IpcMessage, Task>? onMessage = null,
        Action? onClientConnected = null,
        Action? onClientDisconnected = null)
    {
        _pipeName = pipeName;
        _logger = logger;
        _onMessage = onMessage;
        _onClientConnected = onClientConnected;
        _onClientDisconnected = onClientDisconnected;
    }

    public bool IsClientConnected => _activeStream?.IsConnected == true;

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_cts != null) return;
        _cts = new CancellationTokenSource();
        _acceptLoop = Task.Run(() => AcceptLoopAsync(_cts.Token));
        s_logListening(_logger, _pipeName, null);
    }

    public async Task<bool> TrySendAsync(IpcMessage message, CancellationToken ct = default)
    {
        var stream = _activeStream;
        if (stream == null || !stream.IsConnected)
            return false;

        await _writeLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_activeStream == null || !_activeStream.IsConnected)
                return false;
            await PipeFraming.WriteMessageAsync(_activeStream, message, ct).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            return false;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        var security = PipeNames.CreateCurrentUserOnlyPipeSecurity();

        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = NamedPipeServerStreamAcl.Create(
                    _pipeName,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.WriteThrough,
                    inBufferSize: 65536,
                    outBufferSize: 65536,
                    security);

                await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);
                _activeStream = pipe;
                s_logConnected(_logger, _pipeName, null);
                _onClientConnected?.Invoke();

                while (!ct.IsCancellationRequested && pipe.IsConnected)
                {
                    var (eof, msg) = await PipeFraming.ReadMessageAsync(pipe, _logger, ct).ConfigureAwait(false);
                    if (eof) break;
                    if (msg != null && _onMessage != null)
                        await _onMessage(msg).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                s_logLoopErr(_logger, _pipeName, ex);
            }
            finally
            {
                bool wasConnected = _activeStream != null;
                _activeStream = null;
                if (pipe != null)
                {
                    await pipe.DisposeAsync().ConfigureAwait(false);
                }
                if (wasConnected)
                {
                    s_logDisconnected(_logger, _pipeName, null);
                    _onClientDisconnected?.Invoke();
                }
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        if (_cts != null)
        {
            await _cts.CancelAsync().ConfigureAwait(false);
            if (_acceptLoop != null)
            {
                try { await _acceptLoop.ConfigureAwait(false); } catch { /* ignore */ }
            }
            _cts.Dispose();
        }
        _writeLock.Dispose();
    }
}
