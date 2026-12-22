// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>Editing of the nodes of a zone as a whole: wrapping them in delimiters (spec 19 section 3.3, FR-MTH-072, FR-MTH-010).</summary>
public sealed partial class MathZone
{
    /// <summary>
    /// Wraps the nodes of the zone in a delimiter (FR-MTH-072): the zone holds that delimiter alone afterwards, and the nodes keep their
    /// identity and move into its arguments. The nodes are split into arguments at the top-level runs whose text equals
    /// <paramref name="separator"/>; those separator runs are removed, because the delimiter draws the separator itself. A zone
    /// without such a run gives one argument, and an empty zone gives one empty argument. The call records one change.
    /// </summary>
    /// <param name="separator">
    /// The separator: one code point, declared as <see cref="MathDelimiter.SeparatorCharacter"/>. A run matches when its whole text
    /// equals it (ordinal), so a run such as <c>a|b</c> is not split. The empty string declares no separator and splits nowhere.
    /// </param>
    /// <param name="open">The opening character, declared as <see cref="MathDelimiter.BeginCharacter"/>: one code point, or the empty string for none.</param>
    /// <param name="close">The closing character, declared as <see cref="MathDelimiter.EndCharacter"/>: one code point, or the empty string for none.</param>
    /// <returns>The new delimiter, which the zone owns; its properties declare the three characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="separator"/>, <paramref name="open"/> or <paramref name="close"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A character has more than one code point or is not valid XML 1.0 text. Nothing changes.</exception>
    /// <exception cref="InvalidOperationException">The wrapped equation would nest deeper than <c>MathMaxNestingDepth</c> (FR-MTH-008); nothing changes.</exception>
    public MathDelimiter Delimit(string separator = "|", string open = "(", string close = ")")
    {
        ArgumentNullException.ThrowIfNull(separator);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(close);
        MathProperties.ThrowIfInvalidCharacter(separator, nameof(separator));
        MathProperties.ThrowIfInvalidCharacter(open, nameof(open));
        MathProperties.ThrowIfInvalidCharacter(close, nameof(close));

        // The delimiter adds one level around the deepest node, so the check is made before anything moves.
        int budget = MathLimits.MaxNestingDepth - MathNesting.DepthOf(this) - 1;
        for (int i = 0; i < _nodes.Count; i++)
        {
            if (MathNesting.HeightOf(_nodes[i]) > budget)
            {
                throw new InvalidOperationException(
                    "Cannot wrap " + _nodes[i].DiagnosticName + " in a MathDelimiter: the equation would nest more than "
                    + MathLimits.MaxNestingDepth + " levels (MathMaxNestingDepth).");
            }
        }

        var groups = new List<List<MathNode>> { new() };
        foreach (MathNode node in _nodes)
        {
            if (separator.Length > 0 && node is MathRun run && string.Equals(run.Text, separator, StringComparison.Ordinal))
            {
                groups.Add([]);
            }
            else
            {
                groups[^1].Add(node);
            }
        }

        // The delimiter is one node more, and each separator run that goes is one less.
        MathNodeCount.ThrowIfTooMany(this, 2 - groups.Count);
        var delimiter = new MathDelimiter
        {
            BeginCharacter = open,
            SeparatorCharacter = separator,
            EndCharacter = close,
        };
        while (delimiter.Arguments.Count < groups.Count)
        {
            _ = delimiter.AddArgument();
        }

        TextBody.MarkLayoutDirty(this);
        using var batch = ChangeBatch.Begin(this);
        _nodes.Clear();
        for (int i = 0; i < groups.Count; i++)
        {
            MathArgument argument = delimiter.Arguments[i];
            foreach (MathNode node in groups[i])
            {
                argument.Add(node);
            }
        }

        _nodes.Add(delimiter);
        return delimiter;
    }
}
