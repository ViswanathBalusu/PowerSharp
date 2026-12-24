// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diffing;

namespace PowerSharp;

// The three-way merge of decks (spec 40 section 3, FR-ENH-006).
public sealed partial class Presentation
{
    /// <summary>
    /// Merges two decks that started from the same one: the merged deck has the changes of both sides, down to a property of a shape or a paragraph of its text (spec 40 FR-ENH-006). What the sides
    /// changed in different ways is a conflict, which <see cref="MergeOptions.Policy"/> settles.
    /// </summary>
    /// <param name="baseDeck">The deck that both sides started from.</param>
    /// <param name="ours">One side. Its elements keep their refs in the merged deck.</param>
    /// <param name="theirs">The other side. Its new elements keep their IDs when ours does not use them (<see cref="MergeResult.Remapped"/>).</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="MergeOptions.Default"/>.</param>
    /// <returns>The merged deck with what came from each side and the conflicts. A change that the merge cannot carry over is a conflict too, so none is lost silently.</returns>
    /// <remarks>
    /// The decks are not changed (FR-ENH-008), and the same decks with the same options always give the same result. Text is merged by paragraphs and tables by cells. What the application keeps
    /// for itself, such as the last view, the thumbnail and the statistics, is that of ours.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="baseDeck"/>, <paramref name="ours"/> or <paramref name="theirs"/> is <see langword="null"/>.</exception>
    /// <example>
    /// <code>using MergeResult result = Presentation.Merge(start, mine, yours, new MergeOptions { Policy = MergePolicy.KeepBoth });
    /// result.Merged!.Save("merged.pptx");</code>
    /// </example>
    public static MergeResult Merge(Presentation baseDeck, Presentation ours, Presentation theirs, MergeOptions? options = null)
    {
        return DeckMerger.Merge(baseDeck, ours, theirs, options ?? MergeOptions.Default);
    }
}
