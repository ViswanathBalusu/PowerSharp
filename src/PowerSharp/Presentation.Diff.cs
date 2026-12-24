// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diffing;

namespace PowerSharp;

// The comparison of two decks (spec 40 section 3, FR-ENH-001).
public sealed partial class Presentation
{
    /// <summary>
    /// Compares two presentations and lists what was added, removed, moved and changed: slides, masters, layouts, shapes, text, tables, charts, media, notes, comments,
    /// sections, themes and properties, each with the refs of the element in the decks that have it (spec 40 FR-ENH-001).
    /// </summary>
    /// <param name="before">The presentation before the changes.</param>
    /// <param name="after">The presentation after the changes.</param>
    /// <param name="options">What is compared and how, or <see langword="null"/> for <see cref="DiffOptions.Default"/>.</param>
    /// <returns>
    /// The changes in the document order of <paramref name="after"/>, followed by the removed elements in the document order of <paramref name="before"/>. The same decks and
    /// options always give the same list.
    /// </returns>
    /// <remarks>
    /// Neither presentation is changed (FR-ENH-008). When the decks exceed one of the diff limits of <see cref="DiffOptions.Limits"/>, slides and shapes are matched by their
    /// IDs only, and the warning <c>PS4001</c> names the limit in <see cref="DiffOptions.Diagnostics"/> (FR-ENH-405).
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="before"/> or <paramref name="after"/> is <see langword="null"/>.</exception>
    public static DeckDiff Diff(Presentation before, Presentation after, DiffOptions? options = null)
    {
        return DiffEngine.Compare(before, after, options ?? DiffOptions.Default);
    }
}
