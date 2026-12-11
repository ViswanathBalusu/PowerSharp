// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

/// <summary>
/// The XML Schema <c>whiteSpace</c> facet <c>collapse</c> for UTF-16 and UTF-8 text (FR-CORE-230). XML whitespace
/// is exactly U+0020, U+0009, U+000D and U+000A; other Unicode spaces (U+00A0, U+2003, ...) are ordinary characters.
/// </summary>
/// <remarks>
/// The numeric, boolean, hex and GUID codecs use <see cref="Trim(ReadOnlySpan{char})"/> and then treat any whitespace
/// left inside as invalid; types that keep inner whitespace (token lists) use <c>TryCollapse</c>. Nothing here allocates.
/// </remarks>
internal static class XmlWhitespace
{
    /// <summary>Tells whether a UTF-16 code unit is XML whitespace.</summary>
    /// <param name="value">The code unit.</param>
    /// <returns><see langword="true"/> for U+0020, U+0009, U+000D and U+000A.</returns>
    internal static bool IsWhitespace(char value)
    {
        return value == ' ' || value == '\t' || value == '\r' || value == '\n';
    }

    /// <summary>Tells whether a UTF-8 code unit is XML whitespace.</summary>
    /// <param name="value">The byte.</param>
    /// <returns><see langword="true"/> for 0x20, 0x09, 0x0D and 0x0A. Bytes of multi-byte sequences never match.</returns>
    internal static bool IsWhitespace(byte value)
    {
        return value == (byte)' ' || value == (byte)'\t' || value == (byte)'\r' || value == (byte)'\n';
    }

    /// <summary>Removes leading and trailing XML whitespace from UTF-16 text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>A slice of <paramref name="text"/>, empty when the text is empty or only whitespace.</returns>
    internal static ReadOnlySpan<char> Trim(ReadOnlySpan<char> text)
    {
        int start = 0;
        int end = text.Length;
        while (start < end && IsWhitespace(text[start]))
        {
            start++;
        }

        while (end > start && IsWhitespace(text[end - 1]))
        {
            end--;
        }

        return text.Slice(start, end - start);
    }

    /// <summary>Removes leading and trailing XML whitespace from UTF-8 text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>A slice of <paramref name="text"/>, empty when the text is empty or only whitespace.</returns>
    internal static ReadOnlySpan<byte> Trim(ReadOnlySpan<byte> text)
    {
        int start = 0;
        int end = text.Length;
        while (start < end && IsWhitespace(text[start]))
        {
            start++;
        }

        while (end > start && IsWhitespace(text[end - 1]))
        {
            end--;
        }

        return text.Slice(start, end - start);
    }

    /// <summary>Tells whether UTF-16 text contains XML whitespace.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when any character is XML whitespace.</returns>
    internal static bool ContainsWhitespace(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (IsWhitespace(text[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tells whether UTF-8 text contains XML whitespace.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when any byte is XML whitespace.</returns>
    internal static bool ContainsWhitespace(ReadOnlySpan<byte> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (IsWhitespace(text[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Counts the characters that <see cref="TryCollapse(ReadOnlySpan{char}, Span{char}, out int)"/> writes.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The length of the collapsed text.</returns>
    internal static int CollapsedLength(ReadOnlySpan<char> text)
    {
        int length = 0;
        bool pendingSpace = false;
        for (int i = 0; i < text.Length; i++)
        {
            if (IsWhitespace(text[i]))
            {
                pendingSpace = length > 0;
            }
            else
            {
                length += pendingSpace ? 2 : 1;
                pendingSpace = false;
            }
        }

        return length;
    }

    /// <summary>Counts the bytes that <see cref="TryCollapse(ReadOnlySpan{byte}, Span{byte}, out int)"/> writes.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The length of the collapsed text.</returns>
    internal static int CollapsedLength(ReadOnlySpan<byte> text)
    {
        int length = 0;
        bool pendingSpace = false;
        for (int i = 0; i < text.Length; i++)
        {
            if (IsWhitespace(text[i]))
            {
                pendingSpace = length > 0;
            }
            else
            {
                length += pendingSpace ? 2 : 1;
                pendingSpace = false;
            }
        }

        return length;
    }

    /// <summary>
    /// Collapses UTF-16 text as <c>whiteSpace="collapse"</c> does: every run of XML whitespace becomes one U+0020 and
    /// leading and trailing whitespace is removed.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="destination">The span that receives the result. It is not written to when it is too small. It may not overlap <paramref name="text"/>.</param>
    /// <param name="written">The number of characters written, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the whole result fit into <paramref name="destination"/>.</returns>
    internal static bool TryCollapse(ReadOnlySpan<char> text, Span<char> destination, out int written)
    {
        if (CollapsedLength(text) > destination.Length)
        {
            written = 0;
            return false;
        }

        int length = 0;
        bool pendingSpace = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (IsWhitespace(c))
            {
                pendingSpace = length > 0;
            }
            else
            {
                if (pendingSpace)
                {
                    destination[length++] = ' ';
                    pendingSpace = false;
                }

                destination[length++] = c;
            }
        }

        written = length;
        return true;
    }

    /// <summary>
    /// Collapses UTF-8 text as <c>whiteSpace="collapse"</c> does: every run of XML whitespace becomes one 0x20 and
    /// leading and trailing whitespace is removed. Multi-byte sequences are copied unchanged.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="destination">The span that receives the result. It is not written to when it is too small. It may not overlap <paramref name="text"/>.</param>
    /// <param name="written">The number of bytes written, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the whole result fit into <paramref name="destination"/>.</returns>
    internal static bool TryCollapse(ReadOnlySpan<byte> text, Span<byte> destination, out int written)
    {
        if (CollapsedLength(text) > destination.Length)
        {
            written = 0;
            return false;
        }

        int length = 0;
        bool pendingSpace = false;
        for (int i = 0; i < text.Length; i++)
        {
            byte b = text[i];
            if (IsWhitespace(b))
            {
                pendingSpace = length > 0;
            }
            else
            {
                if (pendingSpace)
                {
                    destination[length++] = (byte)' ';
                    pendingSpace = false;
                }

                destination[length++] = b;
            }
        }

        written = length;
        return true;
    }
}
