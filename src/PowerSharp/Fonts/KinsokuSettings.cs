// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>The settings of a presentation that text layout reads, <see cref="Presentation.TextSettings"/> (spec 12 section 3.5).</summary>
public sealed class PresentationTextSettings
{
    private readonly Presentation _presentation;

    internal PresentationTextSettings(Presentation presentation)
    {
        _presentation = presentation;
    }

    /// <summary>
    /// Gets or sets the kinsoku characters (<c>p:kinsoku</c>), the same value as <see cref="Presentation.Kinsoku"/>; <see langword="null"/> when the presentation declares none.
    /// </summary>
    /// <exception cref="System.InvalidOperationException">The settings are owned by another presentation. Nothing changes.</exception>
    public KinsokuSettings? Kinsoku
    {
        get => _presentation.Kinsoku;
        set => _presentation.Kinsoku = value;
    }
}
