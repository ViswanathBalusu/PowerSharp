// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Media;

/// <summary>
/// Converts SubRip to WebVTT (spec 15 section 6.4, FR-MED-064): cue numbers become identifiers, the decimal comma becomes a point, <c>b</c>, <c>i</c> and <c>u</c> markup stays and other markup is
/// removed. A block without timings continues the text of the cue before it. One pass, no recursion.
/// </summary>
internal static class SrtConverter
{
    private const string Arrow = "-->";

    /// <summary>Converts a file.</summary>
    /// <param name="data">The bytes: UTF-8 or UTF-16 with a byte order mark, else UTF-8, else Windows-1252.</param>
    /// <returns>The WebVTT bytes in UTF-8.</returns>
    /// <exception cref="ArgumentException">The file is too large, has no cue or a bad timing line. The message gives the line.</exception>
    internal static byte[] Convert(ReadOnlySpan<byte> data)
    {
        if (data.Length > WebVttParser.MaxBytes)
        {
            throw new ArgumentException("The file is larger than the caption limit of 10 MiB.", nameof(data));
        }

        string[] lines = Decode(data).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Replace('\0', '\uFFFD').Split('\n');
        var cues = new List<(string Identifier, string Timings, List<string> Text)>();
        int i = 0;
        while (i < lines.Length)
        {
            if (lines[i].AsSpan().Trim().IsEmpty)
            {
                i++;
                continue;
            }

            int start = i;
            while (i < lines.Length && !lines[i].AsSpan().Trim().IsEmpty)
            {
                i++;
            }

            // The timing line is the first or, after a number, the second of the block.
            int timing = lines[start].Contains(Arrow, StringComparison.Ordinal) ? start
                : start + 1 < i && lines[start + 1].Contains(Arrow, StringComparison.Ordinal) ? start + 1
                : -1;
            if (timing < 0)
            {
                if (cues.Count == 0)
                {
                    throw Bad(start, "A cue without timings.", nameof(data));
                }

                for (int line = start; line < i; line++)
                {
                    cues[^1].Text.Add(Markup(lines[line]));
                }

                continue;
            }

            if (cues.Count == WebVttParser.MaxCues)
            {
                throw Bad(start, "The file has more cues than the limit of 100,000.", nameof(data));
            }

            string identifier = timing > start && IsNumber(lines[start].AsSpan().Trim()) ? lines[start].Trim() : string.Empty;
            var text = new List<string>();
            for (int line = timing + 1; line < i; line++)
            {
                text.Add(Markup(lines[line]));
            }

            cues.Add((identifier, Timings(lines[timing], timing, nameof(data)), text));
        }

        if (cues.Count == 0)
        {
            throw Bad(0, "The file has no cue.", nameof(data));
        }

        var result = new StringBuilder("WEBVTT\n");
        foreach ((string identifier, string timings, List<string> text) in cues)
        {
            _ = result.Append('\n');
            if (identifier.Length > 0)
            {
                _ = result.Append(identifier).Append('\n');
            }

            _ = result.Append(timings).Append('\n');
            foreach (string line in text)
            {
                // An empty line would end the cue.
                if (line.Length > 0)
                {
                    _ = result.Append(line).Append('\n');
                }
            }
        }

        return Encoding.UTF8.GetBytes(result.ToString());
    }

    private static ArgumentException Bad(int line, string message, string parameter)
    {
        return new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Line {line + 1}: {message}"), parameter);
    }

    private static bool IsNumber(ReadOnlySpan<char> text)
    {
        return !text.IsEmpty && text.IndexOfAnyExceptInRange('0', '9') < 0;
    }

    private static string Decode(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]))
        {
            return Encoding.Unicode.GetString(data[2..]);
        }

        if (data.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            return Encoding.BigEndianUnicode.GetString(data[2..]);
        }

        if (data.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            data = data[3..];
        }

        Encoding encoding = System.Text.Unicode.Utf8.IsValid(data) ? Encoding.UTF8 : CodePagesEncodingProvider.Instance.GetEncoding(1252) ?? Encoding.Latin1;
        return encoding.GetString(data);
    }

    // "00:00:01,500 --> 00:00:04,000"; anything after the end time (positions of some programs) is dropped.
    private static string Timings(string line, int number, string parameter)
    {
        int arrow = line.IndexOf(Arrow, StringComparison.Ordinal);
        string after = line[(arrow + Arrow.Length)..].Trim();
        int space = after.AsSpan().IndexOfAny(' ', '\t');
        if (!TryReadTime(line.AsSpan(0, arrow).Trim(), out TimeSpan start) || !TryReadTime(space < 0 ? after : after.AsSpan(0, space), out TimeSpan end))
        {
            throw Bad(number, "The timings are not 'hh:mm:ss,mmm --> hh:mm:ss,mmm'.", parameter);
        }

        if (end < start)
        {
            throw Bad(number, "The cue ends before it starts.", parameter);
        }

        return Format(start) + " --> " + Format(end);
    }

    private static string Format(TimeSpan time)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{(long)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}.{time.Milliseconds:000}");
    }

    // [hh:]mm:ss with ',' or '.' and one to three digits of a fraction.
    private static bool TryReadTime(ReadOnlySpan<char> text, out TimeSpan time)
    {
        time = default;
        long milliseconds = 0;
        int mark = text.IndexOfAny(',', '.');
        if (mark >= 0)
        {
            ReadOnlySpan<char> fraction = text[(mark + 1)..];
            if (fraction.Length > 3 || !IsNumber(fraction))
            {
                return false;
            }

            milliseconds = long.Parse(fraction, NumberStyles.None, CultureInfo.InvariantCulture) * (fraction.Length == 1 ? 100 : fraction.Length == 2 ? 10 : 1);
            text = text[..mark];
        }

        long seconds = 0;
        int parts = 0;
        while (true)
        {
            int colon = text.IndexOf(':');
            ReadOnlySpan<char> part = colon < 0 ? text : text[..colon];
            if (part.Length > 9 || !IsNumber(part) || ++parts > 3)
            {
                return false;
            }

            long value = long.Parse(part, NumberStyles.None, CultureInfo.InvariantCulture);
            if (parts > 1 && value > 59 && colon < 0)
            {
                return false;
            }

            seconds = (seconds * 60) + value;
            if (colon < 0)
            {
                break;
            }

            text = text[(colon + 1)..];
        }

        if (parts < 2 || seconds > 1_000_000_000_000)
        {
            return false;
        }

        time = TimeSpan.FromTicks((seconds * TimeSpan.TicksPerSecond) + (milliseconds * TimeSpan.TicksPerMillisecond));
        return true;
    }

    // Keeps <b>, <i>, <u> and their ends, drops other tags and {\...} overrides, and escapes what WebVTT reads as markup.
    private static string Markup(string line)
    {
        var result = new StringBuilder(line.Length);

        // The next '>' and '}' are searched once for all the openings before them, so that a line of openings stays linear.
        int angle = 0;
        int brace = 0;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '<' && i + 1 < line.Length && (char.IsAsciiLetter(line[i + 1]) || line[i + 1] == '/') && Next(line, '>', i, ref angle) is int end and > 0)
            {
                ReadOnlySpan<char> name = line.AsSpan(i + 1, end - i - 1);
                if (name is "b" or "i" or "u" or "/b" or "/i" or "/u" or "B" or "I" or "U" or "/B" or "/I" or "/U")
                {
                    _ = result.Append('<').Append(name.ToString().ToLowerInvariant()).Append('>');
                }

                i = end;
            }
            else if (c == '{' && i + 1 < line.Length && line[i + 1] == '\\' && Next(line, '}', i, ref brace) is int close and > 0)
            {
                i = close;
            }
            else
            {
                _ = result.Append(c == '&' ? "&amp;" : c == '<' ? "&lt;" : c == '>' ? "&gt;" : c.ToString());
            }
        }

        return result.ToString().Trim();
    }

    // The first position of the character after start, or -1; found is the result of the last search, and -1 once there is none.
    private static int Next(string line, char value, int start, ref int found)
    {
        if (found >= 0 && found <= start)
        {
            found = line.IndexOf(value, start + 1);
        }

        return found;
    }
}
