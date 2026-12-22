// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp;

/// <summary>
/// The presentation-wide settings that <c>p:presentation</c> declares as attributes (spec 07 section 3.4, FR-DOM-003,
/// SR-DOM-001). Every setting is a nullable declared value: <see langword="null"/> means the file does not declare the
/// attribute, and the matching <c>Effective…</c> property gives the value the schema defaults to (AP3). A loaded value, also
/// one equal to the default, is kept as declared so that a save writes the file the way it was read.
/// </summary>
/// <remarks>
/// <para>
/// <c>firstSlideNum</c> is not part of this type: it is <c>Presentation.FirstSlideNumber</c> (T07.01.04). Every setter that
/// changes a value records one mutation and assigning the current value changes nothing.
/// </para>
/// <para>
/// The settings are created by the presentation, which owns them for its whole life and exposes them as
/// <see cref="Presentation.Settings"/>.
/// </para>
/// </remarks>
public sealed class PresentationSettings : ModelNode
{
    /// <summary>The largest value of <c>ST_BookmarkIdSeed</c>.</summary>
    internal const uint MaxBookmarkIdSeed = 2147483647u;

    /// <summary>The schema default of <see cref="ServerZoom"/>: 50 percent.</summary>
    private static readonly Ratio s_defaultServerZoom = Ratio.FromPercent(50);

    private Ratio? _serverZoom;
    private bool? _showSpecialPlaceholdersOnTitleSlide;
    private bool? _rightToLeft;
    private bool? _removePersonalInfoOnSave;
    private bool? _compatibilityMode;
    private bool? _strictFirstAndLastChars;
    private bool? _embedTrueTypeFonts;
    private bool? _saveSubsetFonts;
    private bool? _autoCompressPictures;
    private int? _defaultImageDpi;
    private bool? _discardImageEditData;
    private bool? _chartTrackingRefBased;
    private uint? _bookmarkIdSeed;

    /// <summary>Initializes settings that declare nothing. The presentation creates them.</summary>
    internal PresentationSettings()
    {
    }

    /// <summary>
    /// Gets or sets the declared <c>serverZoom</c>: the zoom that a server-side presentation viewer opens the deck with.
    /// <see langword="null"/> when undeclared; the schema default is 50 percent (<see cref="EffectiveServerZoom"/>). Any
    /// <c>ST_Percentage</c> value is kept as read.
    /// </summary>
    public Ratio? ServerZoom
    {
        get => _serverZoom;
        set => Set(ref _serverZoom, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>showSpecialPlsOnTitleSld</c>: whether the date, footer and slide-number placeholders
    /// are shown on a title slide. <see langword="null"/> when undeclared; the schema default is <see langword="true"/>.
    /// </summary>
    public bool? ShowSpecialPlaceholdersOnTitleSlide
    {
        get => _showSpecialPlaceholdersOnTitleSlide;
        set => Set(ref _showSpecialPlaceholdersOnTitleSlide, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>rtl</c>: whether the presentation is laid out right to left. <see langword="null"/> when
    /// undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? RightToLeft
    {
        get => _rightToLeft;
        set => Set(ref _rightToLeft, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>removePersonalInfoOnSave</c>: whether the editor removes the author and reviewer data
    /// when it saves. <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? RemovePersonalInfoOnSave
    {
        get => _removePersonalInfoOnSave;
        set => Set(ref _removePersonalInfoOnSave, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>compatMode</c>: whether the file is opened in compatibility mode.
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? CompatibilityMode
    {
        get => _compatibilityMode;
        set => Set(ref _compatibilityMode, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>strictFirstAndLastChars</c>: whether the East Asian line-breaking rules for the first and
    /// last characters of a line apply. <see langword="null"/> when undeclared; the schema default is <see langword="true"/>.
    /// </summary>
    public bool? StrictFirstAndLastChars
    {
        get => _strictFirstAndLastChars;
        set => Set(ref _strictFirstAndLastChars, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>embedTrueTypeFonts</c>: whether the file embeds the fonts it uses.
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? EmbedTrueTypeFonts
    {
        get => _embedTrueTypeFonts;
        set => Set(ref _embedTrueTypeFonts, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>saveSubsetFonts</c>: whether embedded fonts keep only the characters in use.
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? SaveSubsetFonts
    {
        get => _saveSubsetFonts;
        set => Set(ref _saveSubsetFonts, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>autoCompressPictures</c>: whether the editor compresses pictures when it saves.
    /// <see langword="null"/> when undeclared; the schema default is <see langword="true"/>.
    /// </summary>
    public bool? AutoCompressPictures
    {
        get => _autoCompressPictures;
        set => Set(ref _autoCompressPictures, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>bookmarkIdSeed</c>: the next ID the editor uses for a bookmark, 1 to 2147483647
    /// (<c>ST_BookmarkIdSeed</c>). <see langword="null"/> when undeclared; the schema default is 1.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is 0 or above 2147483647.</exception>
    public uint? BookmarkIdSeed
    {
        get => _bookmarkIdSeed;
        set
        {
            if (value is 0u or > MaxBookmarkIdSeed)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The bookmark ID seed must be between 1 and 2147483647.");
            }

            Set(ref _bookmarkIdSeed, value);
        }
    }

    /// <summary>Gets <see cref="ServerZoom"/>, or the schema default of 50 percent when it is undeclared.</summary>
    public Ratio EffectiveServerZoom => _serverZoom ?? s_defaultServerZoom;

    /// <summary>Gets <see cref="ShowSpecialPlaceholdersOnTitleSlide"/>, or <see langword="true"/> when it is undeclared.</summary>
    public bool EffectiveShowSpecialPlaceholdersOnTitleSlide => _showSpecialPlaceholdersOnTitleSlide ?? true;

    /// <summary>Gets <see cref="RightToLeft"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveRightToLeft => _rightToLeft ?? false;

    /// <summary>Gets <see cref="RemovePersonalInfoOnSave"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveRemovePersonalInfoOnSave => _removePersonalInfoOnSave ?? false;

    /// <summary>Gets <see cref="CompatibilityMode"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveCompatibilityMode => _compatibilityMode ?? false;

    /// <summary>Gets <see cref="StrictFirstAndLastChars"/>, or <see langword="true"/> when it is undeclared.</summary>
    public bool EffectiveStrictFirstAndLastChars => _strictFirstAndLastChars ?? true;

    /// <summary>Gets <see cref="EmbedTrueTypeFonts"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveEmbedTrueTypeFonts => _embedTrueTypeFonts ?? false;

    /// <summary>Gets <see cref="SaveSubsetFonts"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveSaveSubsetFonts => _saveSubsetFonts ?? false;

    /// <summary>Gets <see cref="AutoCompressPictures"/>, or <see langword="true"/> when it is undeclared.</summary>
    public bool EffectiveAutoCompressPictures => _autoCompressPictures ?? true;

    /// <summary>Gets <see cref="BookmarkIdSeed"/>, or 1 when it is undeclared.</summary>
    public uint EffectiveBookmarkIdSeed => _bookmarkIdSeed ?? 1u;

    /// <summary>Gets or sets the declared <c>p14:defaultImageDpi</c> of the presentation properties part, or <see langword="null"/>; <see cref="Presentation.ImageSettings"/> is the public view (SR-IMG-031).</summary>
    internal int? DefaultImageDpi
    {
        get => _defaultImageDpi;
        set => Set(ref _defaultImageDpi, value);
    }

    /// <summary>Gets or sets the declared <c>p14:discardImageEditData</c> of the presentation properties part, or <see langword="null"/>; <see cref="Presentation.ImageSettings"/> is the public view (SR-IMG-032).</summary>
    internal bool? DiscardImageEditData
    {
        get => _discardImageEditData;
        set => Set(ref _discardImageEditData, value);
    }

    /// <summary>Gets or sets the declared <c>p15:chartTrackingRefBased</c> of the presentation properties part, or <see langword="null"/>; <see cref="Presentation.ChartPropertiesFollowDataPoint"/> is the public view (SR-DOM-105).</summary>
    internal bool? ChartTrackingRefBased
    {
        get => _chartTrackingRefBased;
        set => Set(ref _chartTrackingRefBased, value);
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "PresentationSettings";

    private void Set<T>(ref T? field, T? value)
        where T : struct, IEquatable<T>
    {
        if (EqualityComparer<T?>.Default.Equals(field, value))
        {
            return;
        }

        ModelProperty.WillSet(this, ref field);
        field = value;
        OnChanged(ChangeKind.Property);
    }
}
