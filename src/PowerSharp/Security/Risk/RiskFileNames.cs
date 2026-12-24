// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.Security.Risk;

/// <summary>What the extension of a file name says about the file (FR-SEC-210). The names are untrusted data of the document (FR-SEC-211).</summary>
internal static class RiskFileNames
{
    private static readonly FrozenDictionary<string, OleRiskFlags> s_extensions = new Dictionary<string, OleRiskFlags>(StringComparer.OrdinalIgnoreCase)
    {
        ["exe"] = OleRiskFlags.Executable,
        ["js"] = OleRiskFlags.Script,
        ["jse"] = OleRiskFlags.Script,
        ["vbs"] = OleRiskFlags.Script,
        ["vbe"] = OleRiskFlags.Script,
        ["wsf"] = OleRiskFlags.Script,
        ["wsh"] = OleRiskFlags.Script,
        ["ps1"] = OleRiskFlags.Script,
        ["psm1"] = OleRiskFlags.Script,
        ["bat"] = OleRiskFlags.Script,
        ["cmd"] = OleRiskFlags.Script,
        ["hta"] = OleRiskFlags.Script,
        ["scr"] = OleRiskFlags.Script,
        ["com"] = OleRiskFlags.Script,
        ["cpl"] = OleRiskFlags.Script,
        ["msi"] = OleRiskFlags.Script,
        ["msp"] = OleRiskFlags.Script,
        ["jar"] = OleRiskFlags.Script,
        ["reg"] = OleRiskFlags.Script,
        ["lnk"] = OleRiskFlags.Shortcut,
        ["url"] = OleRiskFlags.Shortcut,
        ["scf"] = OleRiskFlags.Shortcut,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Classifies a file name or path.</summary>
    /// <param name="path">The name, with or without folders of either separator, or <see langword="null"/>.</param>
    /// <returns>The flags of its extension.</returns>
    /// <remarks>
    /// Windows drops spaces and dots at the end of a name and opens the file of <c>name.js:stream</c>, and control or format characters can hide the
    /// real end of a name, so they are left out before the extension is read.
    /// </remarks>
    internal static OleRiskFlags Classify(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return OleRiskFlags.None;
        }

        ReadOnlySpan<char> name = path.AsSpan();
        name = name[(name.LastIndexOfAny('/', '\\') + 1)..];
        OleRiskFlags flags = OleRiskFlags.None;
        while (true)
        {
            flags |= ClassifyExtension(name);
            int colon = name.LastIndexOf(':');
            if (colon < 0)
            {
                return flags;
            }

            name = name[..colon];
        }
    }

    private static OleRiskFlags ClassifyExtension(ReadOnlySpan<char> name)
    {
        // The longest extension has four characters; from the end, what does not count is skipped.
        Span<char> reversed = stackalloc char[4];
        int length = 0;
        for (int i = name.Length - 1; i >= 0; i--)
        {
            char value = name[i];
            bool isNothing = char.GetUnicodeCategory(value) is UnicodeCategory.Control or UnicodeCategory.Format;
            if (isNothing || (length == 0 && (value == '.' || char.IsWhiteSpace(value))))
            {
                continue;
            }

            if (value == '.')
            {
                Span<char> extension = reversed[..length];
                extension.Reverse();
                return s_extensions.GetValueOrDefault(extension.ToString());
            }

            if (length == reversed.Length)
            {
                return OleRiskFlags.None;
            }

            reversed[length++] = value;
        }

        return OleRiskFlags.None;
    }
}
