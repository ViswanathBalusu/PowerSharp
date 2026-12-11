// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Eng.Samples;

/// <summary>Compares the standard output of a sample with its <c>*.expected.txt</c> transcript.</summary>
internal static class SampleOutput
{
    /// <summary>The lines of context before the first difference.</summary>
    private const int ContextLines = 3;

    /// <summary>
    /// Line endings (<c>\r\n</c>, <c>\r</c>) become <c>\n</c> and whitespace at the end of the text is removed. Whitespace inside
    /// the text, including the end of a line, is significant.
    /// </summary>
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').TrimEnd();
    }

    /// <summary>
    /// <see langword="null"/> when the normalized texts are equal, otherwise a unified-style description of the first line
    /// that differs: two header lines, a <c>@@</c> line, up to three lines of context, then the expected line (<c>-</c>) and
    /// the actual line (<c>+</c>).
    /// </summary>
    public static string? FirstDifference(string expected, string actual, string expectedLabel, string actualLabel)
    {
        string[] expectedLines = Lines(Normalize(expected));
        string[] actualLines = Lines(Normalize(actual));

        int index = 0;
        while (index < expectedLines.Length && index < actualLines.Length && string.Equals(expectedLines[index], actualLines[index], StringComparison.Ordinal))
        {
            index++;
        }

        if (index == expectedLines.Length && index == actualLines.Length)
        {
            return null;
        }

        StringBuilder text = new();
        text.Append("--- ").Append(expectedLabel).Append('\n');
        text.Append("+++ ").Append(actualLabel).Append('\n');
        text.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"@@ line {index + 1}: expected {expectedLines.Length} lines, actual {actualLines.Length} lines @@\n"));
        for (int i = Math.Max(0, index - ContextLines); i < index; i++)
        {
            text.Append(' ').Append(Visible(expectedLines[i])).Append('\n');
        }

        if (index < expectedLines.Length)
        {
            text.Append('-').Append(Visible(expectedLines[index])).Append('\n');
        }

        if (index < actualLines.Length)
        {
            text.Append('+').Append(Visible(actualLines[index])).Append('\n');
        }

        if (index < expectedLines.Length
            && index < actualLines.Length
            && string.Equals(expectedLines[index].TrimEnd(), actualLines[index].TrimEnd(), StringComparison.Ordinal))
        {
            text.Append("\\ the lines differ only in whitespace at the end of the line\n");
        }

        return text.ToString().TrimEnd('\n');
    }

    private static string[] Lines(string normalized)
    {
        return normalized.Length == 0 ? [] : normalized.Split('\n');
    }

    /// <summary>Shows tabs and other control characters as escapes so that a difference in them can be seen.</summary>
    private static string Visible(string line)
    {
        StringBuilder text = new(line.Length);
        foreach (char c in line)
        {
            if (c == '\t')
            {
                text.Append("\\t");
            }
            else if (char.IsControl(c))
            {
                text.Append(string.Create(CultureInfo.InvariantCulture, $"\\x{(int)c:X2}"));
            }
            else
            {
                text.Append(c);
            }
        }

        return text.ToString();
    }
}
