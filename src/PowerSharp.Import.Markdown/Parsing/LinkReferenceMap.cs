// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Import.Markdown.Syntax;

namespace PowerSharp.Import.Markdown.Parsing;

/// <summary>
/// The link reference definitions of a document, by normalized label. When a label is defined more than once,
/// the first definition in the document counts (CommonMark 0.31.2, section 4.7).
/// </summary>
internal sealed class LinkReferenceMap
{
    private readonly Dictionary<string, LinkReferenceDefinitionNode> _definitions = new(StringComparer.Ordinal);

    /// <summary>Gets the number of distinct labels.</summary>
    public int Count => _definitions.Count;

    /// <summary>
    /// Normalizes a link label for matching: leading and trailing whitespace removed, runs of spaces, tabs and line
    /// endings collapsed to one space, and Unicode case folded.
    /// </summary>
    /// <param name="label">The label as written, without the brackets.</param>
    /// <returns>The normalized label; empty when the label has no non-whitespace character.</returns>
    /// <remarks>
    /// Case folding is <c>ToUpperInvariant</c> followed by <c>ToLowerInvariant</c> with U+00DF and U+1E9E folded to
    /// <c>ss</c>; this is the simple folding plus the one full-folding rule the specification examples need.
    /// </remarks>
    public static string NormalizeLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        StringBuilder builder = new(label.Length);
        bool pendingSpace = false;
        foreach (char c in label)
        {
            if (c is ' ' or '\t' or '\n' or '\r')
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(c);
        }

        if (builder.Length == 0)
        {
            return string.Empty;
        }

        string folded = builder.ToString().ToUpperInvariant().ToLowerInvariant();
        return folded.Contains('ß', StringComparison.Ordinal) ? folded.Replace("ß", "ss", StringComparison.Ordinal) : folded;
    }

    /// <summary>Finds the definition for a label.</summary>
    /// <param name="label">The label as written in a reference, without the brackets; it is normalized here.</param>
    /// <param name="definition">The definition.</param>
    /// <returns><see langword="true"/> when the label is defined.</returns>
    public bool TryGetDefinition(string label, out LinkReferenceDefinitionNode definition)
    {
        string normalized = NormalizeLabel(label);
        if (normalized.Length == 0)
        {
            definition = null!;
            return false;
        }

        return _definitions.TryGetValue(normalized, out definition!);
    }

    internal bool TryAdd(string label, LinkReferenceDefinitionNode definition)
    {
        string normalized = NormalizeLabel(label);
        return normalized.Length > 0 && _definitions.TryAdd(normalized, definition);
    }
}
