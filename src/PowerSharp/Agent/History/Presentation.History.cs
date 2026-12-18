// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.History;

namespace PowerSharp;

// The history of the presentation (spec 38 section 6.5, FR-AIX-040, T38.06.01): opt-in through CreateOptions.EnableHistory and
// LoadOptions.EnableHistory, carried by Presentation.History from then on. Recording, undo, redo and checkpoints arrive with the
// later tasks of S38.06.
public sealed partial class Presentation
{
    private PresentationHistory? _history;

    /// <summary>
    /// Gets the undo and redo history of the presentation, or <see langword="null"/> when history is off, which is the default
    /// (spec 38 section 6.5). History is on when the presentation was created with <see cref="CreateOptions.EnableHistory"/> or loaded with
    /// <see cref="LoadOptions.EnableHistory"/>; its memory bound is <see cref="HistoryOptions.MaxBytes"/> of the <c>History</c> options.
    /// </summary>
    public PresentationHistory? History => _history;

    /// <summary>Turns history on with <paramref name="options"/>. A history that is already on is replaced by an empty one.</summary>
    /// <param name="options">The settings of the history.</param>
    /// <returns>The history.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    internal PresentationHistory EnableHistory(HistoryOptions options)
    {
        var history = new PresentationHistory(this, options);
        _history = history;
        return history;
    }
}
