// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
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
    private readonly List<EmbeddedFont> _read = [];
    private bool _attached;

    internal PresentationFonts(Presentation presentation)
    {
        _presentation = presentation;
    }

    /// <summary>Gets the presentation that the fonts belong to.</summary>
    internal Presentation Presentation => _presentation;

    /// <summary>Gets the embedded fonts (<c>p:embeddedFontLst</c>) in document order (FR-LYT-391).</summary>
    public IReadOnlyList<EmbeddedFont> EmbeddedFonts => _presentation.EmbeddedFontList;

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
    internal bool IsAsRead => !_attached && _presentation.EmbeddedFontList.SequenceEqual(_read);

    /// <summary>Gets the relationship IDs that only removed entries used; a save drops these relationships, and with them the font parts.</summary>
    internal HashSet<string> RemovedRelationshipIds
    {
        get
        {
            var removed = _read.Except(_presentation.EmbeddedFontList).SelectMany(static font => font.RelationshipIds).OfType<string>().ToHashSet(StringComparer.Ordinal);
            removed.ExceptWith(_presentation.EmbeddedFontList.SelectMany(static font => font.RelationshipIds).OfType<string>());
            return removed;
        }
    }

    /// <summary>
    /// Removes the embedded fonts of a typeface (FR-LYT-392). The next save writes neither their entries nor their parts; the list element goes
    /// with the last entry. Text that names the typeface is not changed.
    /// </summary>
    /// <param name="typeface">The typeface of the entries, compared without regard to case.</param>
    /// <returns><see langword="true"/> when an entry was removed.</returns>
    /// <exception cref="ArgumentException">The typeface is <see langword="null"/> or empty.</exception>
    public bool RemoveEmbeddedFont(string typeface)
    {
        ArgumentException.ThrowIfNullOrEmpty(typeface);
        bool Matches(EmbeddedFont font)
        {
            return string.Equals(font.Typeface, typeface, StringComparison.OrdinalIgnoreCase);
        }

        ImmutableList<EmbeddedFont> current = _presentation.EmbeddedFontList;
        ImmutableList<EmbeddedFont> kept = current.RemoveAll(Matches);
        if (kept.Count == current.Count)
        {
            return false;
        }

        _presentation.ChangeFontList(kept);
        return true;
    }

    // The reader of the embedded font list adds the entries in document order while it builds the model.
    internal void LoadEmbeddedFont(EmbeddedFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        _presentation.LoadFontList(_presentation.EmbeddedFontList.Add(font));
        _read.Add(font);
    }

    // Adds the font that slides of another presentation brought along, as a recorded change; the list is then written from the model.
    internal void ImportEmbeddedFont(EmbeddedFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        _presentation.ChangeFontList(_presentation.EmbeddedFontList.Add(font));
    }

    // Adds the entry of a typeface or puts it in the place of the one that is there, as a recorded change.
    internal void SetEmbeddedFont(EmbeddedFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        ImmutableList<EmbeddedFont> current = _presentation.EmbeddedFontList;
        int index = current.FindIndex(known => string.Equals(known.Typeface, font.Typeface, StringComparison.OrdinalIgnoreCase));
        _presentation.ChangeFontList(index < 0 ? current.Add(font) : current.SetItem(index, font));
    }

    // Adds an entry that the source does not have; the list is then written from the model.
    internal void AttachEmbeddedFont(EmbeddedFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        _presentation.LoadFontList(_presentation.EmbeddedFontList.Add(font));
        _attached = true;
    }
}

/// <content>The fonts and text settings of the presentation.</content>
public sealed partial class Presentation
{
    private PresentationFonts? _fonts;
    private PresentationTextSettings? _textSettings;

    /// <summary>Gets the fonts of the presentation: its embedded fonts and the embedding settings (FR-LYT-391).</summary>
    public PresentationFonts Fonts => Volatile.Read(ref _fonts) ?? Interlocked.CompareExchange(ref _fonts, new PresentationFonts(this), null) ?? _fonts!;

    // For readers (lint rules, validation): a detached view tells the same, and reading must not attach one to the deck.
    internal PresentationFonts FontsForReading => Volatile.Read(ref _fonts) ?? new PresentationFonts(this);

    /// <summary>Gets the settings of the presentation that text layout reads (spec 12 section 3.5).</summary>
    public PresentationTextSettings TextSettings =>
        Volatile.Read(ref _textSettings) ?? Interlocked.CompareExchange(ref _textSettings, new PresentationTextSettings(this), null) ?? _textSettings!;

    private ImmutableList<EmbeddedFont> _embeddedFontList = ImmutableList<EmbeddedFont>.Empty;

    internal ImmutableList<EmbeddedFont> EmbeddedFontList => Volatile.Read(ref _embeddedFontList);

    // Fills the list while the presentation is built; that is no change of the document.
    internal void LoadFontList(ImmutableList<EmbeddedFont> fonts)
    {
        Volatile.Write(ref _embeddedFontList, fonts);
    }

    // Changes the list of embedded fonts as one recorded change that a transaction can undo.
    internal void ChangeFontList(ImmutableList<EmbeddedFont> fonts)
    {
        using var mutation = MutationScope.Begin(_versionStamp);
        if (_versionStamp.Journal is { } journal)
        {
            journal.OnFieldChanging(this, ref _embeddedFontList);
            _versionStamp.MarkJournaled();
        }

        Volatile.Write(ref _embeddedFontList, fonts);
        _versionStamp.Record(ChangeKind.Property, this, null);
    }
}
