// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.Export.Pdf.Navigation;

/// <summary>The targets of URI actions (spec 27 FR-PDF-231, FR-PDF-234). Links come from untrusted decks: scripts and data URIs are never written.</summary>
internal static class UriActionWriter
{
    private const string Unreserved = "-._~";
    private const string AddressCharacters = "-._~!$'()*+,;@";

    /// <summary>Converts an IRI to a 7-bit URI by percent-encoding (RFC 3987 section 3.1).</summary>
    /// <param name="target">The target of the link.</param>
    /// <returns>The URI, or <see langword="null"/> for an empty target and for <c>javascript:</c>, <c>vbscript:</c> and <c>data:</c>.</returns>
    public static string? ToUri(string target)
    {
        string trimmed = target.Trim();
        if (trimmed.Length == 0 || HasForbiddenScheme(trimmed))
        {
            return null;
        }

        var uri = new StringBuilder(trimmed.Length);
        foreach (byte value in Encoding.UTF8.GetBytes(trimmed))
        {
            // Blanks, controls, bytes above ASCII and the delimiters that URIs exclude; an existing escape stays.
            if (value is <= 0x20 or >= 0x7F || "\"<>\\^`{|}".Contains((char)value, StringComparison.Ordinal))
            {
                Escape(uri, value);
            }
            else
            {
                uri.Append((char)value);
            }
        }

        return uri.ToString();
    }

    /// <summary>Makes a <c>mailto:</c> URI (RFC 6068).</summary>
    /// <param name="address">The address, not encoded.</param>
    /// <param name="subject">The subject, not encoded, or <see langword="null"/>.</param>
    /// <returns>The URI.</returns>
    public static string ToMailto(string address, string? subject)
    {
        var uri = new StringBuilder("mailto:");
        Encode(uri, address, AddressCharacters);
        if (!string.IsNullOrEmpty(subject))
        {
            uri.Append("?subject=");
            Encode(uri, subject, Unreserved);
        }

        return uri.ToString();
    }

    // Browsers skip blanks and controls inside a scheme, so they do not hide one.
    private static bool HasForbiddenScheme(string target)
    {
        var scheme = new StringBuilder(12);
        foreach (char character in target)
        {
            if (character <= ' ' || char.IsWhiteSpace(character) || char.IsControl(character))
            {
                continue;
            }

            if (character == ':')
            {
                string name = scheme.ToString();
                return name.Equals("javascript", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("vbscript", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("data", StringComparison.OrdinalIgnoreCase);
            }

            if (scheme.Length > 10)
            {
                return false;
            }

            scheme.Append(character);
        }

        return false;
    }

    private static void Encode(StringBuilder uri, string text, string kept)
    {
        foreach (byte value in Encoding.UTF8.GetBytes(text))
        {
            if (char.IsAsciiLetterOrDigit((char)value) || kept.Contains((char)value, StringComparison.Ordinal))
            {
                uri.Append((char)value);
            }
            else
            {
                Escape(uri, value);
            }
        }
    }

    private static void Escape(StringBuilder uri, byte value)
    {
        uri.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
    }
}
