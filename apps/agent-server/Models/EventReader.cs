// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.AgentServer.Models;

/// <summary>Reads the data of server-sent events, one after the other, and takes no line and no event that is longer than a bound.</summary>
internal sealed class EventReader(Stream stream, int maxBytes)
{
    private byte[] _buffer = new byte[16 * 1024];
    private int _start;
    private int _end;
    private bool _isFirst = true;

    /// <summary>Reads the data of the next event that has any.</summary>
    /// <returns>The data, or <see langword="null"/> at the end. An event that the end cuts off is not one.</returns>
    internal async Task<string?> ReadAsync(CancellationToken cancellationToken)
    {
        StringBuilder? data = null;
        while (await ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.Length == 0)
            {
                if (data is not null)
                {
                    return data.ToString();
                }
            }
            else if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                ReadOnlySpan<char> value = line.AsSpan(line.Length > 5 && line[5] == ' ' ? 6 : 5);
                if (data is null)
                {
                    data = new StringBuilder(value.Length).Append(value);
                }
                else
                {
                    _ = data.Append('\n').Append(value);
                }

                if (data.Length > maxBytes)
                {
                    throw TooLong();
                }
            }
        }

        // Some services leave out the empty line after the last event.
        return data?.ToString() == "[DONE]" ? "[DONE]" : null;
    }

    private async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        int seen = _start;
        while (true)
        {
            int at = _buffer.AsSpan(seen, _end - seen).IndexOf((byte)'\n');
            if (at >= 0)
            {
                return Take(seen + at, 1);
            }

            seen = _end;
            if (_end - _start > maxBytes)
            {
                throw TooLong();
            }

            if (_end == _buffer.Length)
            {
                byte[] target = _start > 0 && _end - _start <= _buffer.Length / 2 ? _buffer : new byte[_buffer.Length * 2];
                _buffer.AsSpan(_start, _end - _start).CopyTo(target);
                _end -= _start;
                seen -= _start;
                _start = 0;
                _buffer = target;
            }

            int read = await stream.ReadAsync(_buffer.AsMemory(_end), cancellationToken);
            if (read == 0)
            {
                return _end > _start ? Take(_end, 0) : null;
            }

            _end += read;
        }
    }

    private string Take(int end, int separator)
    {
        ReadOnlySpan<byte> line = _buffer.AsSpan(_start, end - _start);
        _start = end + separator;
        if (_isFirst)
        {
            _isFirst = false;
            line = line.StartsWith("\uFEFF"u8) ? line[3..] : line;
        }

        return Encoding.UTF8.GetString(line.EndsWith("\r"u8) ? line[..^1] : line);
    }

    private static HttpRequestException TooLong()
    {
        return new HttpRequestException("The model service sent an event that is longer than the server takes.");
    }
}
