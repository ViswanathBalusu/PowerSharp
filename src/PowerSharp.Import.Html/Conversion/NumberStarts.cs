// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Import.Html;

/// <summary>
/// The start values of the numbered lists in one text body. Paragraphs that count on have the same start value, and a list that goes on in another text body starts there with the number that is next.
/// </summary>
internal sealed class NumberStarts
{
    private readonly Dictionary<object, int> _starts = [];

    /// <summary>Gets the start value for the next paragraph of the text body.</summary>
    /// <param name="marker">The marker of the paragraph, or <see langword="null"/>.</param>
    /// <returns>The start value, or <see langword="null"/> for a paragraph without a number.</returns>
    internal int? StartOf(ListMarker? marker)
    {
        if (marker?.Sequence is not { } sequence)
        {
            return null;
        }

        if (!_starts.TryGetValue(sequence, out int start))
        {
            start = marker.Number;
            _starts.Add(sequence, start);
        }

        return start;
    }
}
