// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Imaging;

/// <summary>The character encoding of an SVG document, decided by its byte-order mark (FR-IMG-173).</summary>
internal enum SvgTextEncoding
{
    /// <summary>UTF-8, with or without a byte-order mark.</summary>
    Utf8,

    /// <summary>UTF-16 little-endian, announced by a byte-order mark.</summary>
    Utf16LittleEndian,

    /// <summary>UTF-16 big-endian, announced by a byte-order mark.</summary>
    Utf16BigEndian,
}

/// <summary>
/// Skips the prolog of an XML document (byte-order mark, XML declaration, comments, processing instructions and
/// DOCTYPE) and recognizes a root element whose local name is <c>svg</c> (FR-IMG-173). The scan never allocates,
/// never throws and is linear in the input length, whatever the input contains.
/// </summary>
internal static class SvgRootScanner
{
    /// <summary>The most bytes of a document that are examined (FR-IMG-170).</summary>
    internal const int MaxBytes = 64 * 1024;

    // A root element name longer than this cannot be "svg" with a plausible prefix.
    private const int MaxNameUnits = 256;

    /// <summary>Looks for an <c>svg</c> root element after the prolog.</summary>
    /// <param name="data">The start of the document; at most <see cref="MaxBytes"/> bytes are examined.</param>
    /// <param name="encoding">The encoding found from the byte-order mark.</param>
    /// <param name="attributesOffset">The byte offset just after the root element name, where its attributes start.</param>
    /// <returns><see langword="true"/> when the root element is <c>svg</c> and its start tag name ends within the examined bytes.</returns>
    internal static bool TryFindRoot(ReadOnlySpan<byte> data, out SvgTextEncoding encoding, out int attributesOffset)
    {
        encoding = SvgTextEncoding.Utf8;
        attributesOffset = 0;
        if (data.Length > MaxBytes)
        {
            data = data.Slice(0, MaxBytes);
        }

        int start = 0;
        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
        {
            start = 3;
        }
        else if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
        {
            encoding = SvgTextEncoding.Utf16LittleEndian;
            start = 2;
        }
        else if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF)
        {
            encoding = SvgTextEncoding.Utf16BigEndian;
            start = 2;
        }

        Units units = new(data, start, encoding);
        int index = 0;
        while (true)
        {
            index = SkipWhitespace(units, index);
            if (index >= units.Count || units[index] != '<')
            {
                return false;
            }

            if (units.StartsWith(index, "<?"))
            {
                index = SkipPast(units, index + 2, "?>");
            }
            else if (units.StartsWith(index, "<!--"))
            {
                index = SkipPast(units, index + 4, "-->");
            }
            else if (units.StartsWith(index, "<!DOCTYPE"))
            {
                index = SkipDoctype(units, index + 9);
            }
            else if (index + 1 < units.Count && units[index + 1] == '!')
            {
                return false;
            }
            else
            {
                int nameEnd = FindNameEnd(units, index + 1);
                if (nameEnd < 0 || !IsSvgName(units, index + 1, nameEnd))
                {
                    return false;
                }

                attributesOffset = units.ByteOffset(nameEnd);
                return true;
            }

            if (index < 0)
            {
                return false;
            }
        }
    }

    private static int SkipWhitespace(Units units, int index)
    {
        while (index < units.Count && IsXmlSpace(units[index]))
        {
            index++;
        }

        return index;
    }

    private static bool IsXmlSpace(int unit)
    {
        return unit is ' ' or '\t' or '\r' or '\n';
    }

    // Returns the index after the first occurrence of terminator at or after from, or -1 when there is none.
    private static int SkipPast(Units units, int from, string terminator)
    {
        for (int i = from; i + terminator.Length <= units.Count; i++)
        {
            if (units.StartsWith(i, terminator))
            {
                return i + terminator.Length;
            }
        }

        return -1;
    }

    // Skips a DOCTYPE declaration starting after the keyword: quoted literals and the bracketed internal subset
    // (with its comments and processing instructions) may contain '>' without ending it. Returns the index after
    // the closing '>' or -1.
    private static int SkipDoctype(Units units, int from)
    {
        int depth = 0;
        int i = from;
        while (i < units.Count)
        {
            int unit = units[i];
            if (unit is '"' or '\'')
            {
                int close = i + 1;
                while (close < units.Count && units[close] != unit)
                {
                    close++;
                }

                if (close >= units.Count)
                {
                    return -1;
                }

                i = close + 1;
            }
            else if (units.StartsWith(i, "<!--"))
            {
                i = SkipPast(units, i + 4, "-->");
                if (i < 0)
                {
                    return -1;
                }
            }
            else if (units.StartsWith(i, "<?"))
            {
                i = SkipPast(units, i + 2, "?>");
                if (i < 0)
                {
                    return -1;
                }
            }
            else
            {
                if (unit == '[')
                {
                    depth++;
                }
                else if (unit == ']' && depth > 0)
                {
                    depth--;
                }
                else if (unit == '>' && depth == 0)
                {
                    return i + 1;
                }

                i++;
            }
        }

        return -1;
    }

    // Returns the index of the delimiter that ends the element name starting at from, or -1 when the name is too
    // long or the input ends first.
    private static int FindNameEnd(Units units, int from)
    {
        int limit = Math.Min(units.Count, from + MaxNameUnits);
        for (int i = from; i < limit; i++)
        {
            int unit = units[i];
            if (IsXmlSpace(unit) || unit is '/' or '>')
            {
                return i > from ? i : -1;
            }
        }

        return -1;
    }

    // True for "svg" and for "prefix:svg" where the prefix is non-empty and has no colon.
    private static bool IsSvgName(Units units, int from, int to)
    {
        int length = to - from;
        if (length < 3 || units[to - 1] != 'g' || units[to - 2] != 'v' || units[to - 3] != 's')
        {
            return false;
        }

        if (length == 3)
        {
            return true;
        }

        if (length < 5 || units[to - 4] != ':')
        {
            return false;
        }

        for (int i = from; i < to - 4; i++)
        {
            if (units[i] == ':')
            {
                return false;
            }
        }

        return true;
    }

    // A read-only view of the document as UTF-8 bytes or UTF-16 code units, so that the scan is written once.
    private readonly ref struct Units
    {
        private readonly ReadOnlySpan<byte> _data;
        private readonly int _start;
        private readonly int _width;
        private readonly bool _bigEndian;

        public Units(ReadOnlySpan<byte> data, int start, SvgTextEncoding encoding)
        {
            _data = data;
            _start = start;
            _width = encoding == SvgTextEncoding.Utf8 ? 1 : 2;
            _bigEndian = encoding == SvgTextEncoding.Utf16BigEndian;
        }

        public int Count => (_data.Length - _start) / _width;

        public int this[int index]
        {
            get
            {
                int offset = _start + (index * _width);
                if (_width == 1)
                {
                    return _data[offset];
                }

                return _bigEndian ? (_data[offset] << 8) | _data[offset + 1] : (_data[offset + 1] << 8) | _data[offset];
            }
        }

        public int ByteOffset(int index)
        {
            return _start + (index * _width);
        }

        public bool StartsWith(int index, string ascii)
        {
            if (index + ascii.Length > Count)
            {
                return false;
            }

            for (int i = 0; i < ascii.Length; i++)
            {
                if (this[index + i] != ascii[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
