// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;

namespace PowerSharp.Media;

/// <summary>
/// The file parsing rules of W3C WebVTT (section 6: signature, header, block collection, cue timings and settings, region settings, cue text), with the errors of the syntax rules (section 4) that the
/// parser rules pass over. One pass, no recursion, bounded by <see cref="MaxBytes"/> and <see cref="MaxCues"/> (spec 15 section 8, FR-MED-061, TR-MED-003).
/// </summary>
internal static class WebVttParser
{
    /// <summary><c>MaxCaptionBytes</c> of spec 15 section 8.</summary>
    internal const int MaxBytes = MediaLimits.MaxCaptionBytes;

    /// <summary><c>MaxCaptionCues</c> of spec 15 section 8.</summary>
    internal const int MaxCues = MediaLimits.MaxCaptionCues;

    private const int MaxErrors = 100;
    private const string Arrow = "-->";

    /// <summary>Parses a file.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The document; it never throws for bad content.</returns>
    internal static WebVttDocument Parse(ReadOnlySpan<byte> data)
    {
        var state = new State();
        if (data.Length > MaxBytes)
        {
            state.Fail(0, "The file is larger than the caption limit of 10 MiB.");
            return state.ToDocument();
        }

        if (data.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            data = data[3..];
        }

        state.Lines = SplitLines(Decode(data, state));
        ParseFile(state);
        return state.ToDocument();
    }

    /// <summary>Removes the cue markup and decodes the character references of cue text.</summary>
    /// <param name="text">The cue text.</param>
    /// <returns>The plain text.</returns>
    internal static string ToPlainText(string text)
    {
        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '<')
            {
                // A tag runs to the next '>' or to the end of the text (tag, class, annotation and timestamp states).
                int end = text.IndexOf('>', i + 1);
                if (end < 0)
                {
                    break;
                }

                i = end;
            }
            else if (c == '&' && ReferenceEnd(text, i) is int end and > 0)
            {
                string reference = text[i..(end + 1)];
                _ = result.Append(WebUtility.HtmlDecode(reference));
                i = end;
            }
            else
            {
                _ = result.Append(c);
            }
        }

        return result.ToString();
    }

    // The position of the ';' that ends a character reference at start, or -1. The longest names of HTML have 32 characters.
    private static int ReferenceEnd(string text, int start)
    {
        for (int i = start + 1; i < text.Length && i <= start + 33; i++)
        {
            if (text[i] == ';')
            {
                return i > start + 1 ? i : -1;
            }

            if (!char.IsAsciiLetterOrDigit(text[i]) && text[i] != '#')
            {
                return -1;
            }
        }

        return -1;
    }

    private static string Decode(ReadOnlySpan<byte> data, State state)
    {
        if (!System.Text.Unicode.Utf8.IsValid(data))
        {
            int line = 1;
            int position = 0;
            while (position < data.Length)
            {
                System.Buffers.OperationStatus status = Rune.DecodeFromUtf8(data[position..], out _, out int used);
                if (status != System.Buffers.OperationStatus.Done)
                {
                    break;
                }

                line += data[position] == (byte)'\n' ? 1 : 0;
                position += used;
            }

            state.Fail(line, "The file is not UTF-8.");
        }

        return Encoding.UTF8.GetString(data).Replace('\0', '\uFFFD').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }

    private static List<string> SplitLines(string text)
    {
        var lines = new List<string>();
        int start = 0;
        while (start < text.Length)
        {
            int end = text.IndexOf('\n', start);
            if (end < 0)
            {
                lines.Add(text[start..]);
                break;
            }

            lines.Add(text[start..end]);
            start = end + 1;
        }

        return lines;
    }

    private static void ParseFile(State state)
    {
        List<string> lines = state.Lines;
        if (lines.Count == 0 || !lines[0].StartsWith("WEBVTT", StringComparison.Ordinal) || (lines[0].Length > 6 && lines[0][6] is not (' ' or '\t')))
        {
            state.Fail(1, "The file does not start with the WEBVTT signature.");
            return;
        }

        int next = 1;
        if (lines.Count > 1 && lines[1].Length > 0)
        {
            state.Fail(2, "An empty line must follow the signature.");
            next = CollectBlock(state, 1, isHeader: true);
        }

        while (next < lines.Count && !state.IsFull)
        {
            next = lines[next].Length == 0 ? next + 1 : CollectBlock(state, next, isHeader: false);
        }
    }

    // "Collect a WebVTT block": returns the index of the first line that is not part of it.
    private static int CollectBlock(State state, int start, bool isHeader)
    {
        List<string> lines = state.Lines;
        int count = 0;
        bool seenArrow = false;
        bool isStyle = false;
        bool isRegion = false;
        WebVttCue? cue = null;
        string identifier = string.Empty;
        var buffer = new StringBuilder();
        int i = start;
        for (; i < lines.Count; i++)
        {
            string line = lines[i];
            count++;
            if (line.Contains(Arrow, StringComparison.Ordinal))
            {
                if (!isHeader && (count == 1 || (count == 2 && !seenArrow)) && !isStyle && !isRegion)
                {
                    seenArrow = true;
                    identifier = buffer.ToString();
                    _ = buffer.Clear();
                    cue = ParseTimings(state, i + 1, line, identifier);
                    continue;
                }

                state.Fail(i + 1, isStyle || isRegion ? "A STYLE or REGION block must not contain '-->'." : "A cue must be separated from what precedes it by an empty line.");
                break;
            }

            if (line.Length == 0)
            {
                break;
            }

            if (!isHeader && count == 2 && !seenArrow)
            {
                bool style = IsBlockKeyword(buffer, "STYLE");
                if (style || IsBlockKeyword(buffer, "REGION"))
                {
                    if (state.Cues.Count == 0 && !state.SeenCue)
                    {
                        isStyle = style;
                        isRegion = !style;
                        _ = buffer.Clear();
                    }
                    else
                    {
                        state.Fail(start + 1, "STYLE and REGION blocks must come before the first cue.");
                        return SkipBlock(lines, i);
                    }
                }
            }

            if (buffer.Length > 0)
            {
                _ = buffer.Append('\n');
            }

            _ = buffer.Append(line);
        }

        if (seenArrow)
        {
            state.SeenCue = true;
            if (cue is not null)
            {
                state.Add(cue with { Text = buffer.ToString() }, start + 1);
            }
        }
        else if (isStyle)
        {
            state.StyleSheets.Add(buffer.ToString());
        }
        else if (isRegion)
        {
            ParseRegion(state, start + 2, buffer.ToString());
        }
        else if (!isHeader && !IsComment(lines[start]))
        {
            state.Fail(start + 1, "The block is not a cue, NOTE, STYLE or REGION.");
        }

        return i;
    }

    private static int SkipBlock(List<string> lines, int i)
    {
        while (i < lines.Count && lines[i].Length > 0 && !lines[i].Contains(Arrow, StringComparison.Ordinal))
        {
            i++;
        }

        return i;
    }

    private static bool IsBlockKeyword(StringBuilder buffer, string keyword)
    {
        if (buffer.Length < keyword.Length)
        {
            return false;
        }

        for (int i = 0; i < buffer.Length; i++)
        {
            if (i < keyword.Length ? buffer[i] != keyword[i] : buffer[i] is not (' ' or '\t' or '\f'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsComment(string line)
    {
        return line.StartsWith("NOTE", StringComparison.Ordinal) && (line.Length == 4 || line[4] is ' ' or '\t');
    }

    private static WebVttCue? ParseTimings(State state, int number, string line, string identifier)
    {
        int position = 0;
        SkipSpaces(line, ref position);
        TimeSpan end = default;
        bool ok = TryReadTimestamp(line, ref position, out TimeSpan start);
        if (ok)
        {
            SkipSpaces(line, ref position);
            ok = string.CompareOrdinal(line, position, Arrow, 0, Arrow.Length) == 0;
            position += Arrow.Length;
        }

        if (ok)
        {
            SkipSpaces(line, ref position);
            ok = TryReadTimestamp(line, ref position, out end);
        }

        if (!ok)
        {
            state.Fail(number, "The cue timings are not 'hh:mm:ss.ttt --> hh:mm:ss.ttt' (hours optional).");
            return null;
        }

        if (end < start)
        {
            state.Fail(number, "The cue ends before it starts.");
        }

        string settings = line[position..].Trim(' ', '\t', '\f');
        CheckSettings(state, number, settings);
        return new WebVttCue(identifier, start, end, settings, string.Empty);
    }

    private static void SkipSpaces(string line, ref int position)
    {
        while (position < line.Length && line[position] is ' ' or '\t' or '\f')
        {
            position++;
        }
    }

    // "Collect a WebVTT timestamp". Hours are limited to nine digits so that the sum fits.
    private static bool TryReadTimestamp(string text, ref int position, out TimeSpan time)
    {
        time = default;
        if (!TryReadDigits(text, ref position, out long first, out int length))
        {
            return false;
        }

        bool hasHours = length != 2 || first > 59;
        if (!TryReadSeparator(text, ref position, ':') || !TryReadDigits(text, ref position, out long second, out int secondLength) || secondLength != 2)
        {
            return false;
        }

        long hours = 0;
        long minutes = first;
        long seconds = second;
        if (hasHours || (position < text.Length && text[position] == ':'))
        {
            if (!TryReadSeparator(text, ref position, ':') || !TryReadDigits(text, ref position, out long third, out int thirdLength) || thirdLength != 2)
            {
                return false;
            }

            hours = first;
            minutes = second;
            seconds = third;
        }

        if (minutes > 59 || seconds > 59 || !TryReadSeparator(text, ref position, '.')
            || !TryReadDigits(text, ref position, out long milliseconds, out int fraction) || fraction != 3)
        {
            return false;
        }

        time = TimeSpan.FromTicks((((((hours * 60) + minutes) * 60) + seconds) * TimeSpan.TicksPerSecond) + (milliseconds * TimeSpan.TicksPerMillisecond));
        return true;
    }

    private static bool TryReadSeparator(string text, ref int position, char separator)
    {
        if (position >= text.Length || text[position] != separator)
        {
            return false;
        }

        position++;
        return true;
    }

    private static bool TryReadDigits(string text, ref int position, out long value, out int length)
    {
        value = 0;
        int start = position;
        while (position < text.Length && char.IsAsciiDigit(text[position]))
        {
            if (position - start < 9)
            {
                value = (value * 10) + (text[position] - '0');
            }

            position++;
        }

        length = position - start;
        return length is > 0 and <= 9;
    }

    private static void CheckSettings(State state, int number, string settings)
    {
        int seen = 0;
        foreach (string token in settings.Split([' ', '\t', '\f'], StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = token.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0 || colon == token.Length - 1)
            {
                state.Fail(number, "A cue setting is not 'name:value'.");
                continue;
            }

            string value = token[(colon + 1)..];
            (int bit, bool valid) = token[..colon] switch
            {
                "vertical" => (1, value is "rl" or "lr"),
                "line" => (2, IsLine(value)),
                "position" => (4, IsPosition(value)),
                "size" => (8, IsPercentage(value)),
                "align" => (16, value is "start" or "center" or "end" or "left" or "right"),
                "region" => (32, true),
                _ => (0, false),
            };
            if (bit == 0)
            {
                state.Fail(number, "Unknown cue setting.");
            }
            else if (!valid)
            {
                state.Fail(number, "A cue setting has a bad value.");
            }
            else if ((seen & bit) != 0)
            {
                state.Fail(number, "A cue setting appears twice.");
            }

            seen |= bit;
        }
    }

    private static bool IsLine(string value)
    {
        int comma = value.IndexOf(',', StringComparison.Ordinal);
        if (comma >= 0 && value[(comma + 1)..] is not ("start" or "center" or "end"))
        {
            return false;
        }

        ReadOnlySpan<char> position = comma < 0 ? value : value.AsSpan(0, comma);
        if (position.EndsWith("%"))
        {
            return IsPercentage(position);
        }

        return IsNumber(position.StartsWith("-") ? position[1..] : position);
    }

    private static bool IsPosition(string value)
    {
        int comma = value.IndexOf(',', StringComparison.Ordinal);
        if (comma >= 0 && value[(comma + 1)..] is not ("line-left" or "center" or "line-right"))
        {
            return false;
        }

        return IsPercentage(comma < 0 ? value : value.AsSpan(0, comma));
    }

    // Digits, with at most one decimal point that has digits on both sides.
    private static bool IsNumber(ReadOnlySpan<char> text)
    {
        int dot = text.IndexOf('.');
        return dot < 0 ? AllDigits(text) : AllDigits(text[..dot]) && AllDigits(text[(dot + 1)..]);
    }

    private static bool AllDigits(ReadOnlySpan<char> text)
    {
        return !text.IsEmpty && text.IndexOfAnyExceptInRange('0', '9') < 0;
    }

    private static bool IsPercentage(ReadOnlySpan<char> text)
    {
        return text.EndsWith("%") && IsNumber(text[..^1])
            && double.Parse(text[..^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture) <= 100;
    }

    private static void ParseRegion(State state, int number, string settings)
    {
        state.Regions.Add(settings);
        foreach (string token in settings.Split([' ', '\t', '\f', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = token.IndexOf(':', StringComparison.Ordinal);
            string value = colon <= 0 ? string.Empty : token[(colon + 1)..];
            bool valid = value.Length > 0 && token[..colon] switch
            {
                "id" => true,
                "width" => IsPercentage(value),
                "lines" => AllDigits(value),
                "regionanchor" or "viewportanchor" => IsAnchor(value),
                "scroll" => value == "up",
                _ => false,
            };
            if (!valid)
            {
                state.Fail(number, "A region setting is unknown or has a bad value.");
            }
        }
    }

    private static bool IsAnchor(string value)
    {
        int comma = value.IndexOf(',', StringComparison.Ordinal);
        return comma > 0 && IsPercentage(value.AsSpan(0, comma)) && IsPercentage(value.AsSpan(comma + 1));
    }

    private sealed class State
    {
        private readonly List<WebVttError> _errors = [];

        public List<string> Lines { get; set; } = [];

        public List<WebVttCue> Cues { get; } = [];

        public List<string> StyleSheets { get; } = [];

        public List<string> Regions { get; } = [];

        public bool SeenCue { get; set; }

        public bool IsFull { get; private set; }

        public void Fail(int line, string message)
        {
            if (_errors.Count < MaxErrors)
            {
                _errors.Add(new WebVttError(line, message));
            }
        }

        public void Add(WebVttCue cue, int line)
        {
            if (Cues.Count >= MaxCues)
            {
                IsFull = true;
                Fail(line, "The file has more cues than the limit of 100,000.");
                return;
            }

            Cues.Add(cue);
        }

        public WebVttDocument ToDocument()
        {
            return new WebVttDocument(Cues, StyleSheets, Regions, _errors);
        }
    }
}
