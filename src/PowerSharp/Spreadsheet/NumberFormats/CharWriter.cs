// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// Writes characters into a caller-supplied buffer and counts the characters that do not fit, so that one pass tells both the
/// text and the length it needs. The formatters of the number-format engine write through it and never allocate.
/// </summary>
internal ref struct CharWriter
{
    private readonly Span<char> _buffer;
    private int _length;

    /// <summary>Initializes a new instance of the <see cref="CharWriter"/> struct.</summary>
    /// <param name="buffer">The buffer that receives the characters.</param>
    public CharWriter(Span<char> buffer)
    {
        _buffer = buffer;
        _length = 0;
    }

    /// <summary>Gets the number of characters written, counting those that did not fit.</summary>
    public readonly int Length => _length;

    /// <summary>Gets a value indicating whether every character written fits the buffer.</summary>
    public readonly bool Fits => _length <= _buffer.Length;

    /// <summary>Writes one character.</summary>
    /// <param name="value">The character.</param>
    public void Write(char value)
    {
        if (_length < _buffer.Length)
        {
            _buffer[_length] = value;
        }

        _length++;
    }

    /// <summary>Writes a run of characters.</summary>
    /// <param name="value">The characters.</param>
    public void Write(ReadOnlySpan<char> value)
    {
        int room = _buffer.Length - _length;
        if (room > 0)
        {
            (value.Length <= room ? value : value[..room]).CopyTo(_buffer[_length..]);
        }

        _length += value.Length;
    }
}
