// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;
using PowerSharp.SmartArt;

namespace PowerSharp.RichText;

/// <summary>
/// The character formatting that a run, a line break, a field, an end-of-paragraph mark or a paragraph level declares:
/// <c>a:rPr</c>, <c>a:defRPr</c> and <c>a:endParaRPr</c> (<c>CT_TextCharacterProperties</c>; spec 11 section 3.3, FR-TXT-080).
/// One type serves all three elements.
/// </summary>
/// <remarks>
/// <para>
/// Every member is a declared value: <see langword="null"/> means the properties do not declare it and the value is inherited
/// (spec 11 section 6.1). Assigning <see langword="null"/> removes a declared value; <see cref="ClearAll"/> removes all of them.
/// Assigning the value a member already holds changes nothing and records no mutation. Every other assignment records exactly
/// one mutation of the presentation (FR-ARC-031).
/// </para>
/// <para>
/// Lengths are kept in whole 1/100 pt, which is exact in EMU. A setter rounds a finer value half away from zero to 0.01 pt and
/// then checks the range (FR-TXT-081, FR-TXT-083). <see cref="Baseline"/> is the exception: a reader keeps any
/// <c>ST_Percentage</c> that a file holds (FR-TXT-084), so the property can hold a value that its setter would refuse.
/// </para>
/// <para>
/// <see cref="Underline"/>, <see cref="Strike"/> and <see cref="Caps"/> can hold the <c>Unknown</c> member of their enumeration
/// when a file has a token the schema does not list. The raw token is then in <see cref="UnderlineRawToken"/>,
/// <see cref="StrikeRawToken"/> or <see cref="CapsRawToken"/> and is written back unchanged (SR-TXT-167). Only a reader sets such a value;
/// the public setters accept the schema members and <see langword="null"/>.
/// </para>
/// <para>
/// The attributes <see cref="Dirty"/>, <see cref="SpellingError"/>, <see cref="SmartTagClean"/> and <see cref="SmartTagId"/> have schema
/// defaults that differ from <see langword="null"/>; <see cref="EffectiveDirty"/>, <see cref="EffectiveSpellingError"/>,
/// <see cref="EffectiveSmartTagClean"/> and <see cref="EffectiveSmartTagId"/> report the declared value or the default (FR-TXT-091).
/// </para>
/// <para>
/// <see cref="Fill"/>, <see cref="Outline"/>, <see cref="Effects"/>, <see cref="UnderlineLine"/> and <see cref="UnderlineFill"/> use the shared types of
/// spec 10 (FR-TXT-086, FR-TXT-088). Content of the element that the model does not understand is kept in <see cref="ModelNode.Preserved"/>; no operation
/// of this class touches it (FR-TXT-092), except that setting one of these five members replaces the element that a reader without access to its images kept there.
/// </para>
/// </remarks>
public sealed partial class RunProperties : ModelNode
{
    /// <summary>The schema default of <c>dirty</c>: <see langword="true"/>.</summary>
    internal const bool DirtyDefault = true;

    /// <summary>The schema default of <c>err</c>: <see langword="false"/>.</summary>
    internal const bool SpellingErrorDefault = false;

    /// <summary>The schema default of <c>smtClean</c>: <see langword="true"/>.</summary>
    internal const bool SmartTagCleanDefault = true;

    /// <summary>The schema default of <c>smtId</c>: 0.</summary>
    internal const uint SmartTagIdDefault = 0;

    private const long MinSizeCentipoints = 100;
    private const long MaxSizeCentipoints = 400_000;
    private const long MaxSpacingMagnitudeCentipoints = 400_000;
    private const int MaxBaselineSetterUnits = Ratio.UnitsPerWhole;

    // Every declared value (NFR-TXT-003).
    private PropertyBag _bag;

    /// <summary>Initializes character properties that declare nothing.</summary>
    public RunProperties()
    {
    }

    /// <summary>
    /// Gets or sets the declared font size (<c>sz</c>), from 1 pt to 4000 pt in 0.01 pt steps (FR-TXT-081). A finer value is rounded
    /// half away from zero to 0.01 pt first, and the rounded value must be in range.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The rounded size is outside 1 pt to 4000 pt.</exception>
    public Length? Size
    {
        get => _bag.Size;
        set
        {
            Length? size = RoundPoints(value, MinSizeCentipoints, MaxSizeCentipoints, nameof(Size), "A font size must be from 1 pt to 4000 pt.");
            if (size is null || size == _bag.Size || FindAncestor<SmartArtPoint>() is not { } point)
            {
                Store(_bag.WithSize(size));
                return;
            }

            // The layout of a diagram fits the font size to its shapes, unless the diagram says that this one is the user's.
            using var batch = ChangeBatch.Begin(point);
            Store(_bag.WithSize(size));
            point.OnFontSizeDeclared();
        }
    }

    /// <summary>Gets or sets the declared bold flag (<c>b</c>).</summary>
    public bool? Bold
    {
        get => _bag.Bold;
        set => Store(_bag.WithBold(value));
    }

    /// <summary>Gets or sets the declared italic flag (<c>i</c>).</summary>
    public bool? Italic
    {
        get => _bag.Italic;
        set => Store(_bag.WithItalic(value));
    }

    /// <summary>
    /// Gets or sets the declared underline style (<c>u</c>), one of the 18 schema styles (FR-TXT-082). A style that a file holds
    /// and the schema does not list reads as <see cref="TextUnderline.Unknown"/> with its token in <see cref="UnderlineRawToken"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is <see cref="TextUnderline.Unknown"/> or not a member of the enumeration.</exception>
    public TextUnderline? Underline
    {
        get => _bag.Underline;
        set => Store(_bag.WithUnderline(value is { } member ? CheckKnown(member, TextTokens.Underline, nameof(Underline)) : null).WithUnderlineRawToken(null));
    }

    /// <summary>Gets the token of an <see cref="TextUnderline.Unknown"/> underline style, or <see langword="null"/> for a schema style or none.</summary>
    public string? UnderlineRawToken => _bag.UnderlineRawToken;

    /// <summary>
    /// Gets or sets the declared strikethrough (<c>strike</c>): none, single or double (FR-TXT-082). A token that the schema does not
    /// list reads as <see cref="TextStrike.Unknown"/> with its token in <see cref="StrikeRawToken"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is <see cref="TextStrike.Unknown"/> or not a member of the enumeration.</exception>
    public TextStrike? Strike
    {
        get => _bag.Strike;
        set => Store(_bag.WithStrike(value is { } member ? CheckKnown(member, TextTokens.Strike, nameof(Strike)) : null).WithStrikeRawToken(null));
    }

    /// <summary>Gets the token of an <see cref="TextStrike.Unknown"/> strikethrough, or <see langword="null"/> for a schema value or none.</summary>
    public string? StrikeRawToken => _bag.StrikeRawToken;

    /// <summary>
    /// Gets or sets the declared capitalization (<c>cap</c>): none, small or all (FR-TXT-082). A token that the schema does not list
    /// reads as <see cref="TextCaps.Unknown"/> with its token in <see cref="CapsRawToken"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is <see cref="TextCaps.Unknown"/> or not a member of the enumeration.</exception>
    public TextCaps? Caps
    {
        get => _bag.Caps;
        set => Store(_bag.WithCaps(value is { } member ? CheckKnown(member, TextTokens.Caps, nameof(Caps)) : null).WithCapsRawToken(null));
    }

    /// <summary>Gets the token of an <see cref="TextCaps.Unknown"/> capitalization, or <see langword="null"/> for a schema value or none.</summary>
    public string? CapsRawToken => _bag.CapsRawToken;

    /// <summary>
    /// Gets or sets the declared extra space between characters (<c>spc</c>), from -4000 pt to 4000 pt in 0.01 pt steps (FR-TXT-083).
    /// A finer value is rounded half away from zero to 0.01 pt first.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The rounded value is outside -4000 pt to 4000 pt.</exception>
    public Length? Spacing
    {
        get => _bag.Spacing;
        set => Store(_bag.WithSpacing(RoundPoints(value, -MaxSpacingMagnitudeCentipoints, MaxSpacingMagnitudeCentipoints, nameof(Spacing), "A character spacing must be from -4000 pt to 4000 pt.")));
    }

    /// <summary>
    /// Gets or sets the declared smallest font size that is kerned (<c>kern</c>), from 0 pt to 4000 pt in 0.01 pt steps (FR-TXT-083).
    /// Zero switches kerning off (spec 11 section 6.9). A finer value is rounded half away from zero to 0.01 pt first.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The rounded value is outside 0 pt to 4000 pt.</exception>
    public Length? KerningMinSize
    {
        get => _bag.KerningMinSize;
        set => Store(_bag.WithKerningMinSize(RoundPoints(value, 0, MaxSpacingMagnitudeCentipoints, nameof(KerningMinSize), "A kerning minimum size must be from 0 pt to 4000 pt.")));
    }

    /// <summary>
    /// Gets or sets the declared baseline shift (<c>baseline</c>) as a percentage of the font size: positive is superscript,
    /// negative is subscript. The setter accepts -100 % to 100 % (FR-TXT-084); a value read from a file is kept whatever it is, so
    /// the getter can return a value outside that range.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside -100 % to 100 %.</exception>
    public Ratio? Baseline
    {
        get => _bag.Baseline;
        set
        {
            if (value is { } shift)
            {
                TextValueChecks.CheckRatio(shift, -MaxBaselineSetterUnits, MaxBaselineSetterUnits, nameof(Baseline), "A baseline shift must be from -100 % to 100 %.");
            }

            Store(_bag.WithBaseline(value));
        }
    }

    /// <summary>
    /// Gets or sets the declared language tag (<c>lang</c>), kept exactly as given, without case normalization (SR-TXT-081). The setter
    /// accepts only a well-formed BCP 47 tag (RFC 5646; <see cref="LanguageTag.IsWellFormed"/>) or <see langword="null"/>; a reader keeps
    /// any string that a file holds (FR-TXT-210).
    /// </summary>
    /// <exception cref="ArgumentException">The value is not a well-formed language tag, for example "en_US", "0409" or the empty string.</exception>
    public string? Language
    {
        get => _bag.Language;
        set
        {
            ThrowIfNotLanguageTag(value, nameof(Language));
            Store(_bag.WithLanguage(value));
        }
    }

    /// <summary>
    /// Gets or sets the declared alternate language tag (<c>altLang</c>), kept exactly as given (SR-TXT-081). The same rule as
    /// <see cref="Language"/> applies (FR-TXT-210).
    /// </summary>
    /// <exception cref="ArgumentException">The value is not a well-formed language tag.</exception>
    public string? AlternateLanguage
    {
        get => _bag.AlternateLanguage;
        set
        {
            ThrowIfNotLanguageTag(value, nameof(AlternateLanguage));
            Store(_bag.WithAlternateLanguage(value));
        }
    }

    /// <summary>Gets or sets the declared kumimoji flag (<c>kumimoji</c>), which marks vertical-text East Asian character handling.</summary>
    public bool? Kumimoji
    {
        get => _bag.Kumimoji;
        set => Store(_bag.WithKumimoji(value));
    }

    /// <summary>Gets or sets the declared height normalization flag (<c>normalizeH</c>).</summary>
    public bool? NormalizeHeight
    {
        get => _bag.NormalizeHeight;
        set => Store(_bag.WithNormalizeHeight(value));
    }

    /// <summary>Gets or sets the declared flag that excludes the text from proofing (<c>noProof</c>).</summary>
    public bool? NoProof
    {
        get => _bag.NoProof;
        set => Store(_bag.WithNoProof(value));
    }

    /// <summary>Gets or sets the declared <c>dirty</c> flag: the proofing results are out of date. The schema default is <see langword="true"/> (see <see cref="EffectiveDirty"/>).</summary>
    public bool? Dirty
    {
        get => _bag.Dirty;
        set => Store(_bag.WithDirty(value));
    }

    /// <summary>Gets or sets the declared <c>err</c> flag: the text has a spelling or grammar error. The schema default is <see langword="false"/> (see <see cref="EffectiveSpellingError"/>).</summary>
    public bool? SpellingError
    {
        get => _bag.SpellingError;
        set => Store(_bag.WithSpellingError(value));
    }

    /// <summary>Gets or sets the declared <c>smtClean</c> flag: the smart tags of the text are up to date. The schema default is <see langword="true"/> (see <see cref="EffectiveSmartTagClean"/>).</summary>
    public bool? SmartTagClean
    {
        get => _bag.SmartTagClean;
        set => Store(_bag.WithSmartTagClean(value));
    }

    /// <summary>Gets or sets the declared smart tag identifier (<c>smtId</c>). The schema default is 0 (see <see cref="EffectiveSmartTagId"/>).</summary>
    public uint? SmartTagId
    {
        get => _bag.SmartTagId;
        set => Store(_bag.WithSmartTagId(value));
    }

    /// <summary>Gets or sets the declared bookmark name (<c>bmk</c>), kept exactly as given.</summary>
    public string? Bookmark
    {
        get => _bag.Bookmark;
        set => Store(_bag.WithBookmark(value));
    }

    /// <summary>Gets or sets the declared Latin font (<c>a:latin</c>). A typeface such as <c>+mn-lt</c> names a theme font (FR-TXT-085).</summary>
    public TextFont? Latin
    {
        get => _bag.Latin;
        set => Store(_bag.WithLatin(value));
    }

    /// <summary>Gets or sets the declared East Asian font (<c>a:ea</c>).</summary>
    public TextFont? EastAsian
    {
        get => _bag.EastAsian;
        set => Store(_bag.WithEastAsian(value));
    }

    /// <summary>Gets or sets the declared complex-script font (<c>a:cs</c>).</summary>
    public TextFont? ComplexScript
    {
        get => _bag.ComplexScript;
        set => Store(_bag.WithComplexScript(value));
    }

    /// <summary>Gets or sets the declared symbol font (<c>a:sym</c>).</summary>
    public TextFont? Symbol
    {
        get => _bag.Symbol;
        set => Store(_bag.WithSymbol(value));
    }

    /// <summary>Gets or sets the declared highlight color (<c>a:highlight</c>), with its color transforms (FR-TXT-087).</summary>
    public ColorSpec? Highlight
    {
        get => _bag.Highlight;
        set => Store(_bag.WithHighlight(value));
    }

    /// <summary>
    /// Gets or sets the hyperlink that a click on the text follows (<c>a:hlinkClick</c>; FR-TXT-089). Whether a slide target belongs to
    /// the presentation is not checked here.
    /// </summary>
    public Hyperlink? ClickHyperlink
    {
        get => _bag.ClickHyperlink;
        set => Store(_bag.WithClickHyperlink(value));
    }

    /// <summary>Gets or sets the hyperlink that hovering over the text follows (<c>a:hlinkMouseOver</c>; FR-TXT-089).</summary>
    public Hyperlink? HoverHyperlink
    {
        get => _bag.HoverHyperlink;
        set => Store(_bag.WithHoverHyperlink(value));
    }

    /// <summary>Gets or sets the declared right-to-left flag (<c>a:rtl</c>), which feeds bidirectional processing (FR-TXT-090).</summary>
    public bool? RightToLeft
    {
        get => _bag.RightToLeft;
        set => Store(_bag.WithRightToLeft(value));
    }

    /// <summary>Gets <see cref="Dirty"/> when declared, otherwise the schema default <see langword="true"/> (FR-TXT-091).</summary>
    public bool EffectiveDirty => _bag.Dirty ?? DirtyDefault;

    /// <summary>Gets <see cref="SpellingError"/> when declared, otherwise the schema default <see langword="false"/> (FR-TXT-091).</summary>
    public bool EffectiveSpellingError => _bag.SpellingError ?? SpellingErrorDefault;

    /// <summary>Gets <see cref="SmartTagClean"/> when declared, otherwise the schema default <see langword="true"/> (FR-TXT-091).</summary>
    public bool EffectiveSmartTagClean => _bag.SmartTagClean ?? SmartTagCleanDefault;

    /// <summary>Gets <see cref="SmartTagId"/> when declared, otherwise the schema default 0 (FR-TXT-091).</summary>
    public uint EffectiveSmartTagId => _bag.SmartTagId ?? SmartTagIdDefault;

    /// <inheritdoc/>
    internal override string DiagnosticName => "RunProperties";

    /// <inheritdoc/>
    internal override void BeforeChangeRecorded()
    {
        TextBody.MarkLayoutDirty(this);
    }

    /// <summary>
    /// Removes every declared value, so that the properties inherit again (FR-TXT-092). The content that the model does not understand
    /// (<see cref="ModelNode.Preserved"/>) stays. A call that removes nothing records no mutation; otherwise it records one.
    /// </summary>
    public void ClearAll()
    {
        Store(default);
    }

    /// <summary>Sets an underline style that the schema does not list, with the token to write back (SR-TXT-167). For readers.</summary>
    /// <param name="rawToken">The attribute value, which must not be a schema token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rawToken"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="rawToken"/> is empty or is a schema token.</exception>
    internal void SetUnknownUnderline(string rawToken)
    {
        Store(_bag.WithUnderline(CheckUnknown(rawToken, TextTokens.Underline, nameof(rawToken))).WithUnderlineRawToken(rawToken));
    }

    /// <summary>Sets a strikethrough token that the schema does not list, with the token to write back (SR-TXT-167). For readers.</summary>
    /// <param name="rawToken">The attribute value, which must not be a schema token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rawToken"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="rawToken"/> is empty or is a schema token.</exception>
    internal void SetUnknownStrike(string rawToken)
    {
        Store(_bag.WithStrike(CheckUnknown(rawToken, TextTokens.Strike, nameof(rawToken))).WithStrikeRawToken(rawToken));
    }

    /// <summary>Sets a capitalization token that the schema does not list, with the token to write back (SR-TXT-167). For readers.</summary>
    /// <param name="rawToken">The attribute value, which must not be a schema token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rawToken"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="rawToken"/> is empty or is a schema token.</exception>
    internal void SetUnknownCaps(string rawToken)
    {
        Store(_bag.WithCaps(CheckUnknown(rawToken, TextTokens.Caps, nameof(rawToken))).WithCapsRawToken(rawToken));
    }

    /// <summary>
    /// Sets the baseline shift of a file without the range of the public setter, because readers keep any <c>ST_Percentage</c>
    /// (FR-TXT-084). For readers.
    /// </summary>
    /// <param name="baseline">The value as read, or <see langword="null"/> for none.</param>
    internal void SetBaselineFromFile(Ratio? baseline)
    {
        Store(_bag.WithBaseline(baseline));
    }

    /// <summary>
    /// Sets the language tag of a file without the syntax check of the public setter, because a file's <c>lang</c> round-trips verbatim
    /// whatever it holds (FR-TXT-210). For readers.
    /// </summary>
    /// <param name="language">The attribute value as read, or <see langword="null"/> for none.</param>
    internal void SetLanguageFromFile(string? language)
    {
        Store(_bag.WithLanguage(language));
    }

    /// <summary>
    /// Sets the alternate language tag of a file without the syntax check of the public setter, because a file's <c>altLang</c>
    /// round-trips verbatim whatever it holds (FR-TXT-210). For readers.
    /// </summary>
    /// <param name="alternateLanguage">The attribute value as read, or <see langword="null"/> for none.</param>
    internal void SetAlternateLanguageFromFile(string? alternateLanguage)
    {
        Store(_bag.WithAlternateLanguage(alternateLanguage));
    }

    /// <summary>Creates a detached copy that declares the same values and holds the same preserved payloads (spec 11 section 6.6).</summary>
    /// <returns>The copy, which has no owner.</returns>
    internal RunProperties Clone()
    {
        var copy = new RunProperties { _bag = _bag };

        PreservedContent? preserved = PreservedOrNull;
        if (preserved is { Count: > 0 })
        {
            foreach (PreservedPayload payload in preserved)
            {
                copy.Preserved.Add(payload);
            }
        }

        return copy;
    }

    private static void ThrowIfNotLanguageTag(string? value, string paramName)
    {
        if (value is not null && !LanguageTag.IsWellFormed(value))
        {
            throw new ArgumentException("The value is not a well-formed BCP 47 language tag (RFC 5646), for example \"en-US\" or \"zh-Hans-CN\".", paramName);
        }
    }

    private static Length? RoundPoints(Length? value, long minCentipoints, long maxCentipoints, string paramName, string message)
    {
        if (value is not { } length)
        {
            return null;
        }

        long centipoints = length.ToCentipoints();
        if (centipoints < minCentipoints || centipoints > maxCentipoints)
        {
            throw new ArgumentOutOfRangeException(paramName, length, message);
        }

        return Length.FromCentipoints(centipoints);
    }

    // Puts the new values in place; values equal to the present ones change and record nothing.
    private void Store(PropertyBag next)
    {
        if (next.Equals(_bag))
        {
            return;
        }

        ModelProperty.WillSet(this, ref _bag);
        _bag = next;
        OnChanged(ChangeKind.Property);
    }

    private static TEnum CheckKnown<TEnum>(TEnum member, TextEnumTokens<TEnum> table, string paramName)
        where TEnum : unmanaged, Enum
    {
        return table.IsKnown(member)
            ? member
            : throw new ArgumentOutOfRangeException(paramName, member, "The value must be a schema member of " + typeof(TEnum).Name + "; an unrecognized token is kept by the reader.");
    }

    private static TEnum CheckUnknown<TEnum>(string token, TextEnumTokens<TEnum> table, string paramName)
        where TEnum : unmanaged, Enum
    {
        ArgumentNullException.ThrowIfNull(token, paramName);
        if (token.Length == 0)
        {
            throw new ArgumentException("An unknown value keeps a non-empty raw token.", paramName);
        }

        if (table.IsKnown(table.Parse(token)))
        {
            throw new ArgumentException("The token is a schema token; set the enumeration member instead.", paramName);
        }

        return table.Unknown;
    }
}
