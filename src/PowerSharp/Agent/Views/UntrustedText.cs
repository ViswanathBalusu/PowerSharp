// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// Writes text that comes from a document so that a prompt can hold it (spec 38 section 5.4): no <c>&lt;</c> stays, so no text can end or open
/// the block around it, and control and bidirectional characters show as escapes.
/// </summary>
internal static class UntrustedText
{
    internal const string Open = "<document_content>";

    internal const string Close = "</document_content>";

    /// <summary>Appends a document string inside its block.</summary>
    internal static void AppendBlock(StringBuilder builder, string text)
    {
        _ = builder.Append(Open);
        AppendEscaped(builder, text);
        _ = builder.Append(Close);
    }

    /// <summary>
    /// Appends a string with the backslash doubled and with <c>\uXXXX</c> for <c>&lt;</c>, for control characters other than tab and newline,
    /// for bidirectional formatting characters, for line and paragraph separators and for unpaired surrogates.
    /// </summary>
    internal static void AppendEscaped(StringBuilder builder, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = builder.Append(c).Append(text[++i]);
            }
            else if (c == '\\')
            {
                _ = builder.Append(@"\\");
            }
            else if (c == '<' || c is '\u2028' or '\u2029' || char.IsSurrogate(c) || DeckViewValue.IsBidiFormat(c) || (char.IsControl(c) && c is not ('\t' or '\n')))
            {
                _ = builder.Append(@"\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            }
            else
            {
                _ = builder.Append(c);
            }
        }
    }
}
