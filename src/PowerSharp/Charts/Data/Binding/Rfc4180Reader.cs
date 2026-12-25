// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace PowerSharp.Charts;

/// <summary>Splits RFC 4180 text into rows of fields.</summary>
internal static class Rfc4180Reader
{
    /// <summary>Reads the text. A quoted field that does not end gives <see langword="false"/> and the place where it starts, from 1.</summary>
    public static bool TryRead(string text, char delimiter, char quote, CancellationToken cancellationToken, out List<List<string>> rows, out (int Row, int Column) open)
    {
        rows = [];
        open = default;
        List<string> row = [];
        var field = new StringBuilder();
        bool quoted = false;
        int fields = 0;
        for (int i = text.Length > 0 && text[0] == '\uFEFF' ? 1 : 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c != quote)
                {
                    _ = field.Append(c);
                }
                else if (i + 1 < text.Length && text[i + 1] == quote)
                {
                    _ = field.Append(quote);
                    i++;
                }
                else
                {
                    quoted = false;
                }
            }
            else if (c == quote && field.Length == 0)
            {
                quoted = true;
                open = (rows.Count + 1, row.Count + 1);
            }
            else if (c == delimiter)
            {
                EndField(row);
            }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                EndField(row);
                rows.Add(row);
                row = [];
            }
            else
            {
                _ = field.Append(c);
            }
        }

        if (quoted)
        {
            return false;
        }

        open = default;
        if (field.Length > 0 || row.Count > 0)
        {
            EndField(row);
            rows.Add(row);
        }

        return true;

        void EndField(List<string> target)
        {
            if ((++fields & 0xFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            target.Add(field.ToString());
            _ = field.Clear();
        }
    }
}
