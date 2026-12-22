// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp;

/// <summary>Which characters an embedded font keeps (<c>p:presentation@saveSubsetFonts</c>, spec 12 FR-LYT-394 and SR-LYT-009).</summary>
public enum FontEmbeddingScope
{
    /// <summary>Only the characters that the presentation uses.</summary>
    UsedCharacters = 0,

    /// <summary>Every character of the font.</summary>
    AllCharacters = 1,
}

/// <summary>
/// The fonts of a presentation, <see cref="Presentation.Fonts"/> (spec 12 section 3.5): the embedded fonts and the embedding settings of the document. It holds data only; no
/// font file is parsed beyond the header that tells its container format.
/// </summary>
public sealed partial class PresentationFonts
{
    private readonly Presentation _presentation;
    private readonly List<EmbeddedFont> _embedded = [];

    internal PresentationFonts(Presentation presentation)
    {
        _presentation = presentation;
        EmbeddedFonts = _embedded.AsReadOnly();
    }

    /// <summary>Gets the embedded fonts (<c>p:embeddedFontLst</c>) in document order (FR-LYT-391).</summary>
    public IReadOnlyList<EmbeddedFont> EmbeddedFonts { get; }

    /// <summary>
    /// Gets or sets whether the file embeds the fonts it uses: <see cref="PresentationSettings.EmbedTrueTypeFonts"/>, <see langword="false"/> when undeclared.
    /// </summary>
    public bool EmbedTrueTypeFonts
    {
        get => _presentation.Settings.EffectiveEmbedTrueTypeFonts;
        set => _presentation.Settings.EmbedTrueTypeFonts = value;
    }

    /// <summary>
    /// Gets or sets which characters embedded fonts keep: <see cref="PresentationSettings.SaveSubsetFonts"/>, <see cref="FontEmbeddingScope.AllCharacters"/> when undeclared.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of the enumeration.</exception>
    public FontEmbeddingScope EmbedScope
    {
        get => _presentation.Settings.EffectiveSaveSubsetFonts ? FontEmbeddingScope.UsedCharacters : FontEmbeddingScope.AllCharacters;
        set
        {
            ModelProperty.ThrowIfUndefined(value, nameof(value));
            _presentation.Settings.SaveSubsetFonts = value == FontEmbeddingScope.UsedCharacters;
        }
    }

    /// <summary>Gets whether the embedded fonts are those that were read, so that a save writes the list of the source as it is.</summary>
    internal bool IsAsRead { get; private set; } = true;

    // The reader of the embedded font list adds the entries in document order while it builds the model.
    internal void LoadEmbeddedFont(EmbeddedFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        _embedded.Add(font);
    }

    // Adds an entry that the source does not have; the list is then written from the model.
    internal void AttachEmbeddedFont(EmbeddedFont font)
    {
        LoadEmbeddedFont(font);
        IsAsRead = false;
    }
}

/// <content>The fonts and text settings of the presentation.</content>
public sealed partial class Presentation
{
    private PresentationFonts? _fonts;
    private PresentationTextSettings? _textSettings;

    /// <summary>Gets the fonts of the presentation: its embedded fonts and the embedding settings (FR-LYT-391).</summary>
    public PresentationFonts Fonts => Volatile.Read(ref _fonts) ?? Interlocked.CompareExchange(ref _fonts, new PresentationFonts(this), null) ?? _fonts!;

    /// <summary>Gets the settings of the presentation that text layout reads (spec 12 section 3.5).</summary>
    public PresentationTextSettings TextSettings =>
        Volatile.Read(ref _textSettings) ?? Interlocked.CompareExchange(ref _textSettings, new PresentationTextSettings(this), null) ?? _textSettings!;
}
