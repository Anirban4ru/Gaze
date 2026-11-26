using System.Buffers.Binary;
using System.Text.Json;
using Gaze.Ipc.Messages;
using Microsoft.Extensions.Logging;

namespace Gaze.Ipc.Transport;

/// <summary>
/// 4-byte little-endian length-prefixed framing + source-generated JSON serialization (§3.6).
/// Size-bounded and tolerant of unknown/malformed payloads.
/// </summary>
public static class PipeFraming
{
    public const int MaxMessageBytes = 256 * 1024;
    public const int SupportedProtocolVersion = 1;

    private static readonly Action<ILogger, int, Exception?> s_logInvalidLen =
        LoggerMessage.Define<int>(LogLevel.Warning, new EventId(2001, nameof(ReadMessageAsync)),
            "Dropped IPC frame with invalid length {Length} bytes");

    private static readonly Action<ILogger, Exception?> s_logParseError =
        LoggerMessage.Define(LogLevel.Warning, new EventId(2002, nameof(ReadMessageAsync)),
            "Dropped malformed or unknown-type IPC message");

    private static readonly Action<ILogger, int, Exception?> s_logBadVersion =
        LoggerMessage.Define<int>(LogLevel.Warning, new EventId(2003, nameof(ReadMessageAsync)),
            "Dropped IPC message with unsupported protocolVersion={ProtocolVersion}");

    public static async Task WriteMessageAsync(Stream stream, IpcMessage message, CancellationToken ct)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(message, GazeIpcJsonContext.Default.IpcMessage);
        if (payload.Length > MaxMessageBytes)
            throw new InvalidOperationException($"IPC payload size {payload.Length} exceeds max {MaxMessageBytes} bytes.");

        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);

        await stream.WriteAsync(header, ct).ConfigureAwait(false);
        await stream.WriteAsync(payload, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads one message from the stream. Returns (ReachedEof, Message).
    /// Returns (false, null) if a malformed or unknown message was safely dropped.
    /// </summary>
    public static async Task<(bool Eof, IpcMessage? Message)> ReadMessageAsync(
        Stream stream,
        ILogger? logger,
        CancellationToken ct)
    {
        byte[] header = new byte[4];
        int read = await ReadExactAsync(stream, header, ct).ConfigureAwait(false);
        if (read == 0)
            return (true, null);
        if (read < 4)
            return (true, null);

        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > MaxMessageBytes)
        {
            if (logger != null) s_logInvalidLen(logger, length, null);
            return (true, null); // stream out of sync; close connection
        }

        byte[] payload = new byte[length];
        int bodyRead = await ReadExactAsync(stream, payload, ct).ConfigureAwait(false);
        if (bodyRead < length)
            return (true, null);

        try
        {
            var msg = JsonSerializer.Deserialize(payload, GazeIpcJsonContext.Default.IpcMessage);
            if (msg is null)
            {
                if (logger != null) s_logParseError(logger, null);
                return (false, null);
            }
            if (msg.ProtocolVersion != SupportedProtocolVersion)
            {
                if (logger != null) s_logBadVersion(logger, msg.ProtocolVersion, null);
                return (false, null);
            }
            return (false, msg);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            if (logger != null) s_logParseError(logger, ex);
            return (false, null); // drop malformed / unknown message type cleanly
        }
    }

    private static async Task<int> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(total), ct).ConfigureAwait(false);
            if (n == 0)
                return total;
            total += n;
        }
        return total;
    }
}
