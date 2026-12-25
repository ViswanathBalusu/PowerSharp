// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads the intrinsic size of an SVG document (spec 14 sections 6.1.9 and 6.6, FR-IMG-173, FR-IMG-174): the root
/// <c>width</c> and <c>height</c> when they are absolute lengths, else the <c>viewBox</c> size, else 300 by 150 pixels.
/// SVGZ is inflated to at most 64 KiB first. The attributes are scanned in place, in UTF-8 or UTF-16, without allocating.
/// </summary>
internal static class SvgSniffer
{
    private const double PointsPerPixel = 0.75;
    private const double DefaultWidthPixels = 300;
    private const double DefaultHeightPixels = 150;
    private const double DotsPerInch = 96;

    // Digits accumulated before the rest are ignored: a double holds no more.
    private const int MaxDigits = 40;

    // The magnitude of an exponent beyond which the value is not a usable length anyway.
    private const int MaxExponent = 400;

    internal static bool TryRead(ref SniffReader reader, ref SniffedImage image)
    {
        ReadOnlySpan<byte> head = reader.ReadAvailable(0, SvgRootScanner.MaxBytes);
        if (head.Length >= 2 && head[0] == 0x1F && head[1] == 0x8B)
        {
            byte[] buffer = ArrayPool<byte>.Shared.Rent(SvgRootScanner.MaxBytes);
            try
            {
                int written = GzipPrefix.Inflate(head, buffer.AsSpan(0, SvgRootScanner.MaxBytes));
                return written > 0 && Read(buffer.AsSpan(0, written), ref image);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        return Read(head, ref image);
    }

    private static bool Read(ReadOnlySpan<byte> document, ref SniffedImage image)
    {
        if (!SvgRootScanner.TryFindRoot(document, out SvgTextEncoding encoding, out int attributesOffset))
        {
            return false;
        }

        Text text = new(document, attributesOffset, encoding);
        double width = double.NaN;
        double height = double.NaN;
        double boxWidth = double.NaN;
        double boxHeight = double.NaN;
        int index = 0;
        while (TryReadAttribute(text, ref index, out int nameStart, out int nameEnd, out int valueStart, out int valueEnd))
        {
            if (text.Matches(nameStart, nameEnd, "width") && double.IsNaN(width))
            {
                width = ParseLength(text, valueStart, valueEnd);
            }
            else if (text.Matches(nameStart, nameEnd, "height") && double.IsNaN(height))
            {
                height = ParseLength(text, valueStart, valueEnd);
            }
            else if (text.Matches(nameStart, nameEnd, "viewBox") && double.IsNaN(boxWidth))
            {
                ParseViewBox(text, valueStart, valueEnd, out boxWidth, out boxHeight);
            }
        }

        double pixelsWidth;
        double pixelsHeight;
        bool hasWidth = !double.IsNaN(width);
        bool hasHeight = !double.IsNaN(height);
        bool hasBox = !double.IsNaN(boxWidth);
        if (hasWidth && hasHeight)
        {
            pixelsWidth = width;
            pixelsHeight = height;
        }
        else if (hasBox)
        {
            // One absolute side with a view box keeps the aspect ratio of the box; no absolute side takes the box size.
            pixelsWidth = hasWidth ? width : (hasHeight ? height * boxWidth / boxHeight : boxWidth);
            pixelsHeight = hasHeight ? height : (hasWidth ? width * boxHeight / boxWidth : boxHeight);
        }
        else
        {
            pixelsWidth = hasWidth ? width : DefaultWidthPixels;
            pixelsHeight = hasHeight ? height : DefaultHeightPixels;
        }

        float pointsWidth = (float)(pixelsWidth * PointsPerPixel);
        float pointsHeight = (float)(pixelsHeight * PointsPerPixel);
        if (!(float.IsFinite(pointsWidth) && pointsWidth > 0))
        {
            pointsWidth = (float)(DefaultWidthPixels * PointsPerPixel);
        }

        if (!(float.IsFinite(pointsHeight) && pointsHeight > 0))
        {
            pointsHeight = (float)(DefaultHeightPixels * PointsPerPixel);
        }

        image.VectorSize = new SizeF(pointsWidth, pointsHeight);
        image.SetDensity(DotsPerInch, DotsPerInch, primary: true);
        return true;
    }

    // Reads the next name="value" pair of the start tag. False at the end of the tag, at a malformed attribute and at the end of the data.
    private static bool TryReadAttribute(Text text, ref int index, out int nameStart, out int nameEnd, out int valueStart, out int valueEnd)
    {
        nameStart = 0;
        nameEnd = 0;
        valueStart = 0;
        valueEnd = 0;
        int i = SkipSpaces(text, index);
        if (i >= text.Count || text[i] == '>' || text[i] == '/')
        {
            return false;
        }

        nameStart = i;
        while (i < text.Count && !IsSpace(text[i]) && text[i] != '=' && text[i] != '>' && text[i] != '/')
        {
            i++;
        }

        nameEnd = i;
        i = SkipSpaces(text, i);
        if (nameEnd == nameStart || i >= text.Count || text[i] != '=')
        {
            return false;
        }

        i = SkipSpaces(text, i + 1);
        if (i >= text.Count || (text[i] != '"' && text[i] != '\''))
        {
            return false;
        }

        int quote = text[i];
        valueStart = i + 1;
        int close = valueStart;
        while (close < text.Count && text[close] != quote)
        {
            close++;
        }

        if (close >= text.Count)
        {
            return false;
        }

        valueEnd = close;
        index = close + 1;
        return true;
    }

    // A length in pixels, or NaN when the value is not an absolute length (relative units, percentages, nonsense, zero or negative).
    private static double ParseLength(Text text, int start, int end)
    {
        int i = SkipSpaces(text, start);
        if (!TryParseNumber(text, ref i, end, out double number) || !(number > 0))
        {
            return double.NaN;
        }

        int unitStart = i;
        while (i < end && IsLetter(text[i]))
        {
            i++;
        }

        double factor;
        if (i == unitStart || text.Matches(unitStart, i, "px"))
        {
            factor = 1;
        }
        else if (text.Matches(unitStart, i, "pt"))
        {
            factor = 4.0 / 3.0;
        }
        else if (text.Matches(unitStart, i, "pc"))
        {
            factor = 16;
        }
        else if (text.Matches(unitStart, i, "mm"))
        {
            factor = 96 / 25.4;
        }
        else if (text.Matches(unitStart, i, "cm"))
        {
            factor = 96 / 2.54;
        }
        else if (text.Matches(unitStart, i, "in"))
        {
            factor = 96;
        }
        else
        {
            return double.NaN;
        }

        if (SkipSpaces(text, i) < end)
        {
            return double.NaN;
        }

        return number * factor;
    }

    // viewBox: four numbers (min-x, min-y, width, height) separated by spaces and at most one comma each; the size must be positive.
    private static void ParseViewBox(Text text, int start, int end, out double width, out double height)
    {
        width = double.NaN;
        height = double.NaN;
        int i = start;
        Span<double> values = stackalloc double[4];
        for (int n = 0; n < 4; n++)
        {
            i = SkipSpaces(text, i);
            if (n > 0 && i < end && text[i] == ',')
            {
                i = SkipSpaces(text, i + 1);
            }

            if (!TryParseNumber(text, ref i, end, out values[n]))
            {
                return;
            }
        }

        if (SkipSpaces(text, i) < end || !(values[2] > 0) || !(values[3] > 0))
        {
            return;
        }

        width = values[2];
        height = values[3];
    }

    // [+-] digits [. digits] [e [+-] digits]; advances index past the number. Not culture-dependent and allocation-free.
    private static bool TryParseNumber(Text text, ref int index, int end, out double value)
    {
        value = 0;
        int i = index;
        bool negative = false;
        if (i < end && (text[i] == '+' || text[i] == '-'))
        {
            negative = text[i] == '-';
            i++;
        }

        double mantissa = 0;
        int digits = 0;
        int significant = 0;
        int scale = 0;
        while (i < end && IsDigit(text[i]))
        {
            digits++;
            if (significant < MaxDigits)
            {
                mantissa = (mantissa * 10) + (text[i] - '0');
                significant++;
            }
            else
            {
                scale++;
            }

            i++;
        }

        if (i < end && text[i] == '.')
        {
            i++;
            while (i < end && IsDigit(text[i]))
            {
                digits++;
                if (significant < MaxDigits)
                {
                    mantissa = (mantissa * 10) + (text[i] - '0');
                    significant++;
                    scale--;
                }

                i++;
            }
        }

        if (digits == 0)
        {
            return false;
        }

        // An exponent needs a digit after it (with an optional sign): "1em" is a length with the unit em.
        if (i < end && (text[i] == 'e' || text[i] == 'E'))
        {
            int j = i + 1;
            bool negativeExponent = false;
            if (j < end && (text[j] == '+' || text[j] == '-'))
            {
                negativeExponent = text[j] == '-';
                j++;
            }

            if (j < end && IsDigit(text[j]))
            {
                int exponent = 0;
                while (j < end && IsDigit(text[j]))
                {
                    exponent = Math.Min((exponent * 10) + (text[j] - '0'), MaxExponent);
                    j++;
                }

                scale += negativeExponent ? -exponent : exponent;
                i = j;
            }
        }

        if (mantissa != 0)
        {
            mantissa = scale < 0 ? mantissa / DeterministicMath.Pow(10, -scale) : mantissa * DeterministicMath.Pow(10, scale);
        }

        index = i;
        value = negative ? -mantissa : mantissa;
        return !double.IsNaN(value);
    }

    private static int SkipSpaces(Text text, int index)
    {
        while (index < text.Count && IsSpace(text[index]))
        {
            index++;
        }

        return index;
    }

    private static bool IsSpace(int unit)
    {
        return unit is ' ' or '\t' or '\r' or '\n';
    }

    private static bool IsDigit(int unit)
    {
        return unit >= '0' && unit <= '9';
    }

    private static bool IsLetter(int unit)
    {
        return (unit >= 'a' && unit <= 'z') || (unit >= 'A' && unit <= 'Z') || unit == '%';
    }

    // The document after the root element name, as UTF-8 bytes or UTF-16 code units.
    private readonly ref struct Text
    {
        private readonly ReadOnlySpan<byte> _data;
        private readonly int _start;
        private readonly int _width;
        private readonly bool _bigEndian;

        internal Text(ReadOnlySpan<byte> data, int start, SvgTextEncoding encoding)
        {
            _data = data;
            _start = start;
            _width = encoding == SvgTextEncoding.Utf8 ? 1 : 2;
            _bigEndian = encoding == SvgTextEncoding.Utf16BigEndian;
        }

        internal int Count => (_data.Length - _start) / _width;

        internal int this[int index]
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

        internal bool Matches(int start, int end, string ascii)
        {
            if (end - start != ascii.Length)
            {
                return false;
            }

            for (int i = 0; i < ascii.Length; i++)
            {
                if (this[start + i] != ascii[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
