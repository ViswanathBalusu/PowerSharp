// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Unicode;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>
/// Finds out whether a file is text, and which kind. Text is valid UTF-8 without control characters, from its first to its last byte. Markdown and CSV are text that has the signs
/// of them; when in doubt it is plain text, as which nothing in it is lost.
/// </summary>
internal static class TextSniffer
{
    private const int BufferSize = 64 * 1024;

    // The kind is judged by the beginning. A longer table is one there too.
    private const int SampleBytes = 64 * 1024;

    private static readonly ContentType s_plain = new(UploadType.Text, "text/plain", ".txt", ".text", ".md", ".markdown", ".csv", ".tsv");
    private static readonly ContentType s_markdown = new(UploadType.Text, "text/markdown", ".md", ".markdown", ".txt");
    private static readonly ContentType s_csv = new(UploadType.Text, "text/csv", ".csv", ".tsv", ".txt");

    // Documents of other formats that are text as well. They would only pretend to be what the host takes.
    private static readonly string[] s_otherFormats = ["%PDF-", "%!PS", "{\\rtf", "<?xml", "<!doctype", "<html", "<script", "<svg"];

    internal static async ValueTask<ContentType?> FindAsync(Stream content, CancellationToken cancellationToken)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            string? sample = null;
            int kept = 0;
            bool isWhole;
            do
            {
                // A character that the end of the buffer cuts off stays for the next turn.
                int count = await content.ReadAtLeastAsync(buffer.AsMemory(kept), buffer.Length - kept, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                int length = kept + count;
                isWhole = length < buffer.Length;
                if (Check(buffer.AsSpan(0, length), isWhole) is not { } used)
                {
                    return null;
                }

                sample ??= Encoding.UTF8.GetString(buffer, 0, Math.Min(used, SampleBytes)).TrimStart('\uFEFF');
                kept = length - used;
                buffer.AsSpan(used, kept).CopyTo(buffer);
            }
            while (!isWhole);

            return string.IsNullOrWhiteSpace(sample) || IsOtherFormat(sample) ? null : IsMarkdown(sample) ? s_markdown : IsCsv(sample) ? s_csv : s_plain;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    // How many bytes are text, or null when the bytes are not.
    private static int? Check(ReadOnlySpan<byte> bytes, bool isEnd)
    {
        if (bytes.IndexOfAnyInRange((byte)0x00, (byte)0x08) >= 0 || bytes.IndexOfAnyInRange((byte)0x0E, (byte)0x1F) >= 0 || bytes.IndexOfAny((byte)0x0B, (byte)0x7F) >= 0)
        {
            return null;
        }

        for (int cut = 0; cut <= (isEnd ? 0 : 3) && cut <= bytes.Length; cut++)
        {
            if (Utf8.IsValid(bytes[..^cut]))
            {
                return bytes.Length - cut;
            }
        }

        return null;
    }

    private static bool IsOtherFormat(string text)
    {
        ReadOnlySpan<char> start = text.AsSpan().TrimStart();
        foreach (string sign in s_otherFormats)
        {
            if (start.StartsWith(sign, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // A heading, a fence or a link: what plain text and tables do not have at these places.
    private static bool IsMarkdown(string text)
    {
        foreach (ReadOnlySpan<char> line in text.AsSpan().EnumerateLines())
        {
            ReadOnlySpan<char> trimmed = line.TrimStart(' ');
            int level = trimmed.IndexOfAnyExcept('#');
            if ((level is >= 1 and <= 6 && trimmed[level] == ' ')
                || trimmed.StartsWith("```", StringComparison.Ordinal)
                || trimmed.StartsWith("~~~", StringComparison.Ordinal)
                || HasLink(trimmed))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasLink(ReadOnlySpan<char> line)
    {
        int middle = line.IndexOf("](", StringComparison.Ordinal);
        return middle > 0 && line[..middle].Contains('[') && line[middle..].Contains(')');
    }

    // At least two records with the same number of fields, two or more.
    private static bool IsCsv(string text)
    {
        foreach (char separator in ",;\t")
        {
            List<int> records = CountFields(text, separator);
            if (records.Count >= 2 && records[0] >= 2 && records.TrueForAll(count => count == records[0]))
            {
                return true;
            }
        }

        return false;
    }

    // The fields of the records that are whole in the text, by RFC 4180: a separator or a line end between quotation marks belongs to the field.
    private static List<int> CountFields(string text, char separator)
    {
        var records = new List<int>();
        int fields = 1;
        bool isQuoted = false;
        bool isEmpty = true;
        foreach (char c in text)
        {
            if (c == '"')
            {
                isQuoted = !isQuoted;
                isEmpty = false;
            }
            else if (!isQuoted && c == '\n')
            {
                EndRecord();
            }
            else if (!isQuoted && c == separator)
            {
                fields++;
                isEmpty = false;
            }
            else if (c != '\r')
            {
                isEmpty = false;
            }
        }

        if (text.Length < SampleBytes / 4)
        {
            EndRecord();
        }

        return records;

        void EndRecord()
        {
            if (!isEmpty)
            {
                records.Add(fields);
            }

            fields = 1;
            isEmpty = true;
        }
    }
}
