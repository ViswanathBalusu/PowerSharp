// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Vba;

/// <summary>Line-ending handling of module source (IR-VBA-002, FR-VBA-041).</summary>
internal static class VbaSourceText
{
    /// <summary>
    /// Returns <paramref name="text"/> with every line break stored as CR LF. LF, CR LF and a lone CR are
    /// accepted as line breaks. The same instance is returned when the text is already normalized.
    /// </summary>
    /// <param name="text">The source text.</param>
    /// <returns>The text with CR LF line endings.</returns>
    internal static string NormalizeLineEndings(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        int loneBreaks = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }
                else
                {
                    loneBreaks++;
                }
            }
            else if (c == '\n')
            {
                loneBreaks++;
            }
        }

        if (loneBreaks == 0)
        {
            return text;
        }

        return string.Create(text.Length + loneBreaks, text, static (destination, source) =>
        {
            int written = 0;
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                if (c == '\r')
                {
                    if (i + 1 < source.Length && source[i + 1] == '\n')
                    {
                        i++;
                    }

                    destination[written++] = '\r';
                    destination[written++] = '\n';
                }
                else if (c == '\n')
                {
                    destination[written++] = '\r';
                    destination[written++] = '\n';
                }
                else
                {
                    destination[written++] = c;
                }
            }
        });
    }
}
