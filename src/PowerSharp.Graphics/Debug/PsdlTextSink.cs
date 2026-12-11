// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;

namespace PowerSharp.Graphics.Debug;

/// <summary>
/// The character buffer behind <see cref="DisplayListTextWriter"/>: it collects the text of a display list in a pooled array and, for a
/// <see cref="TextWriter"/> or an <see cref="IBufferWriter{T}"/> destination, hands it over in chunks at the end of a line, so that a large
/// list never exists as one string.
/// </summary>
internal sealed class PsdlTextSink : IDisposable
{
    private const int InitialCapacity = 4096;
    private const int FlushThreshold = 8192;

    private readonly TextWriter? _textWriter;
    private readonly IBufferWriter<char>? _bufferWriter;
    private char[] _buffer;
    private int _length;

    /// <summary>Creates a sink that keeps everything until <see cref="ToString"/>.</summary>
    internal PsdlTextSink()
    {
        _buffer = ArrayPool<char>.Shared.Rent(InitialCapacity * 4);
    }

    /// <summary>Creates a sink that passes the text to a text writer.</summary>
    /// <param name="writer">The destination.</param>
    internal PsdlTextSink(TextWriter writer)
    {
        _textWriter = writer;
        _buffer = ArrayPool<char>.Shared.Rent(InitialCapacity * 2);
    }

    /// <summary>Creates a sink that passes the text to a buffer writer.</summary>
    /// <param name="writer">The destination.</param>
    internal PsdlTextSink(IBufferWriter<char> writer)
    {
        _bufferWriter = writer;
        _buffer = ArrayPool<char>.Shared.Rent(InitialCapacity * 2);
    }

    /// <summary>Appends one character.</summary>
    /// <param name="value">The character.</param>
    internal void Append(char value)
    {
        if (_length == _buffer.Length)
        {
            Grow(1);
        }

        _buffer[_length++] = value;
    }

    /// <summary>Appends a string.</summary>
    /// <param name="value">The text.</param>
    internal void Append(string value)
    {
        Append(value.AsSpan());
    }

    /// <summary>Appends characters.</summary>
    /// <param name="value">The text.</param>
    internal void Append(ReadOnlySpan<char> value)
    {
        if (_buffer.Length - _length < value.Length)
        {
            Grow(value.Length);
        }

        value.CopyTo(_buffer.AsSpan(_length));
        _length += value.Length;
    }

    /// <summary>Appends a character several times.</summary>
    /// <param name="value">The character.</param>
    /// <param name="count">The number of copies.</param>
    internal void Append(char value, int count)
    {
        if (_buffer.Length - _length < count)
        {
            Grow(count);
        }

        _buffer.AsSpan(_length, count).Fill(value);
        _length += count;
    }

    /// <summary>Gets a span of at least <paramref name="size"/> characters to write into; commit what was written with <see cref="Advance"/>.</summary>
    /// <param name="size">The number of characters needed.</param>
    /// <returns>The span.</returns>
    internal Span<char> GetSpan(int size)
    {
        if (_buffer.Length - _length < size)
        {
            Grow(size);
        }

        return _buffer.AsSpan(_length);
    }

    /// <summary>Commits characters written into the span of <see cref="GetSpan"/>.</summary>
    /// <param name="count">The number of characters written.</param>
    internal void Advance(int count)
    {
        _length += count;
    }

    /// <summary>Appends the line break and, when the buffer is large, hands the text over to the destination.</summary>
    internal void EndLine()
    {
        Append('\n');
        if (_length >= FlushThreshold && (_textWriter is not null || _bufferWriter is not null))
        {
            Flush();
        }
    }

    /// <summary>Hands everything that is buffered to the destination.</summary>
    internal void Flush()
    {
        if (_length == 0 || (_textWriter is null && _bufferWriter is null))
        {
            return;
        }

        ReadOnlySpan<char> text = _buffer.AsSpan(0, _length);
        if (_textWriter is not null)
        {
            _textWriter.Write(text);
        }
        else if (_bufferWriter is not null)
        {
            Span<char> destination = _bufferWriter.GetSpan(text.Length);
            text.CopyTo(destination);
            _bufferWriter.Advance(text.Length);
        }

        _length = 0;
    }

    /// <summary>Gets everything that was appended, for a sink without a destination.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return new string(_buffer, 0, _length);
    }

    /// <summary>Returns the buffer to the pool.</summary>
    public void Dispose()
    {
        char[] buffer = _buffer;
        _buffer = [];
        _length = 0;
        if (buffer.Length != 0)
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    private void Grow(int additional)
    {
        int needed = checked(_length + additional);
        int size = Math.Max(_buffer.Length * 2, needed);
        char[] larger = ArrayPool<char>.Shared.Rent(size);
        _buffer.AsSpan(0, _length).CopyTo(larger);
        ArrayPool<char>.Shared.Return(_buffer);
        _buffer = larger;
    }
}
