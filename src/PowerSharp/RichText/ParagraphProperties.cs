// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>
/// The properties of a paragraph (<c>a:pPr</c>), of the default of a list style (<c>a:defPPr</c>) or of one of its nine levels
/// (<c>a:lvl1pPr</c> to <c>a:lvl9pPr</c>); <c>CT_TextParagraphProperties</c>, spec 11 section 3.3, FR-TXT-040 to FR-TXT-049,
/// FR-TXT-060 to FR-TXT-064, SR-TXT-040 to SR-TXT-064. Every member is a nullable declared value: <see langword="null"/>
/// means that the paragraph declares nothing and inherits the value (AP3); the effective values come from the inheritance
/// chain (spec 11 section 6.1.3), not from this class.
/// </summary>
/// <remarks>
/// <para>
/// A setter validates its value and throws. An enumeration property holds a schema member or <see langword="null"/>; a token
/// of a file that is not in the schema is kept with its raw token (SR-TXT-167), readable through the <c>…RawToken</c>
/// property while the property reads the <c>Unknown</c> member.
/// </para>
/// <para>
/// The bullet has four independent groups: <see cref="BulletColor"/>, <see cref="BulletSize"/>, <see cref="BulletFont"/> and
/// <see cref="Bullet"/> (FR-TXT-060). Each setter that changes a value records one mutation of the presentation
/// (FR-ARC-031); assigning the value a property already holds changes nothing.
/// </para>
/// </remarks>
public sealed class ParagraphProperties : ModelNode
{
    // ST_TextMargin and ST_TextIndent: 0..51206400 EMU, and -51206400..51206400 EMU.
    private const long MaxMarginEmu = 51_206_400;
    private const long MaxCoordinate32Emu = int.MaxValue;

    private int? _level;
    private Length? _marginLeft;
    private Length? _marginRight;
    private Length? _indent;
    private TextEnumSlot<TextAlignment>? _alignment;
    private Length? _defaultTabSize;
    private bool? _rightToLeft;
    private bool? _eastAsianLineBreak;
    private bool? _latinLineBreak;
    private bool? _hangingPunctuation;
    private TextEnumSlot<FontAlignment>? _fontAlignment;
    private TextSpacing? _lineSpacing;
    private TextSpacing? _spaceBefore;
    private TextSpacing? _spaceAfter;
    private BulletColor? _bulletColor;
    private BulletSize? _bulletSize;
    private BulletTypeface? _bulletFont;
    private Bullet? _bullet;
    private TabStopList? _tabStops;
    private RunProperties? _defaultRunProperties;

    /// <summary>Initializes paragraph properties that declare nothing, which is <c>&lt;a:pPr/&gt;</c>.</summary>
    public ParagraphProperties()
    {
    }

    /// <summary>
    /// Gets or sets the declared <c>lvl</c>: the outline level of the paragraph, from 0 to 8 (FR-TXT-041). It has no effect
    /// inside a list style, which fixes the level by its element. <see langword="null"/> when undeclared, which is level 0.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 0 to 8.</exception>
    public int? Level
    {
        get => _level;
        set
        {
            if (value is { } level && (level < 0 || level > 8))
            {
                throw new ArgumentOutOfRangeException(nameof(value), level, "A paragraph level must be from 0 to 8.");
            }

            if ((value ?? 0) != (_level ?? 0) && Parent is Paragraph { Body: { } body } paragraph)
            {
                body.ChangeLevel(paragraph, () => ModelProperty.Set(this, ref _level, value));
                return;
            }

            ModelProperty.Set(this, ref _level, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>marL</c>: the left margin, from 0 to 51206400 EMU (FR-TXT-042). <see langword="null"/>
    /// when undeclared; the schema default is 0.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 0 to 51206400 EMU.</exception>
    public Length? MarginLeft
    {
        get => _marginLeft;
        set => ModelProperty.Set(this, ref _marginLeft, CheckMargin(value, nameof(value)));
    }

    /// <summary>
    /// Gets or sets the declared <c>marR</c>: the right margin, from 0 to 51206400 EMU (FR-TXT-042). <see langword="null"/>
    /// when undeclared; the schema default is 0.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 0 to 51206400 EMU.</exception>
    public Length? MarginRight
    {
        get => _marginRight;
        set => ModelProperty.Set(this, ref _marginRight, CheckMargin(value, nameof(value)));
    }

    /// <summary>
    /// Gets or sets the declared <c>indent</c>: the indent of the first line relative to <see cref="MarginLeft"/>, from
    /// -51206400 to 51206400 EMU (FR-TXT-042). <see langword="null"/> when undeclared; the schema default is 0.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside -51206400 to 51206400 EMU.</exception>
    public Length? Indent
    {
        get => _indent;
        set
        {
            if (value is { } indent && (indent.Emu < -MaxMarginEmu || indent.Emu > MaxMarginEmu))
            {
                throw new ArgumentOutOfRangeException(nameof(value), indent, "An indent must be from -51206400 to 51206400 EMU.");
            }

            ModelProperty.Set(this, ref _indent, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>algn</c>: the horizontal alignment (FR-TXT-043). <see langword="null"/> when undeclared;
    /// the schema default is <see cref="TextAlignment.Left"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TextAlignment"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TextAlignment.Unknown"/>, which only a file token sets.</exception>
    public TextAlignment? Alignment
    {
        get => _alignment?.Value;
        set => ModelProperty.Set(this, ref _alignment, TextEnumSlot<TextAlignment>.FromValue(TextTokens.Alignment, value, nameof(value)));
    }

    /// <summary>Gets the token of an <see cref="Alignment"/> that is <see cref="TextAlignment.Unknown"/>, or <see langword="null"/>.</summary>
    public string? AlignmentRawToken => _alignment?.RawToken;

    /// <summary>
    /// Gets or sets the declared <c>defTabSz</c>: the distance of the default tab stops (FR-TXT-047). <see langword="null"/>
    /// when undeclared; the schema default is 914400 EMU (1 inch).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or larger than a 32-bit EMU value.</exception>
    public Length? DefaultTabSize
    {
        get => _defaultTabSize;
        set
        {
            if (value is { } size && (size.Emu < 0 || size.Emu > MaxCoordinate32Emu))
            {
                throw new ArgumentOutOfRangeException(nameof(value), size, "The default tab size must be zero or more and fit in a signed 32-bit EMU value.");
            }

            ModelProperty.Set(this, ref _defaultTabSize, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>rtl</c>: whether the paragraph runs from right to left (FR-TXT-048).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? RightToLeft
    {
        get => _rightToLeft;
        set => ModelProperty.Set(this, ref _rightToLeft, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>eaLnBrk</c>: whether East Asian line breaking rules apply (FR-TXT-048).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="true"/>.
    /// </summary>
    public bool? EastAsianLineBreak
    {
        get => _eastAsianLineBreak;
        set => ModelProperty.Set(this, ref _eastAsianLineBreak, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>latinLnBrk</c>: whether a Latin word may break across lines (FR-TXT-048).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? LatinLineBreak
    {
        get => _latinLineBreak;
        set => ModelProperty.Set(this, ref _latinLineBreak, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>hangingPunct</c>: whether punctuation may hang past the margin (FR-TXT-048).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? HangingPunctuation
    {
        get => _hangingPunctuation;
        set => ModelProperty.Set(this, ref _hangingPunctuation, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>fontAlgn</c>: the vertical alignment of fonts of different sizes on a line (FR-TXT-048).
    /// <see langword="null"/> when undeclared; the schema default is <see cref="RichText.FontAlignment.Auto"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="RichText.FontAlignment"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="RichText.FontAlignment.Unknown"/>, which only a file token sets.</exception>
    public FontAlignment? FontAlignment
    {
        get => _fontAlignment?.Value;
        set => ModelProperty.Set(this, ref _fontAlignment, TextEnumSlot<FontAlignment>.FromValue(TextTokens.FontAlign, value, nameof(value)));
    }

    /// <summary>Gets the token of a <see cref="FontAlignment"/> that is <see cref="RichText.FontAlignment.Unknown"/>, or <see langword="null"/>.</summary>
    public string? FontAlignmentRawToken => _fontAlignment?.RawToken;

    /// <summary>
    /// Gets or sets the declared <c>a:lnSpc</c>: the line spacing as a percentage or a distance in points, the declared form
    /// kept (FR-TXT-044). <see langword="null"/> when undeclared; the schema default is 100 %.
    /// </summary>
    public TextSpacing? LineSpacing
    {
        get => _lineSpacing;
        set => ModelProperty.Set(this, ref _lineSpacing, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>a:spcBef</c>: the space before the paragraph (FR-TXT-044). <see langword="null"/> when
    /// undeclared; the schema default is 0 pt.
    /// </summary>
    public TextSpacing? SpaceBefore
    {
        get => _spaceBefore;
        set => ModelProperty.Set(this, ref _spaceBefore, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>a:spcAft</c>: the space after the paragraph (FR-TXT-044). <see langword="null"/> when
    /// undeclared; the schema default is 0 pt.
    /// </summary>
    public TextSpacing? SpaceAfter
    {
        get => _spaceAfter;
        set => ModelProperty.Set(this, ref _spaceAfter, value);
    }

    /// <summary>
    /// Gets or sets the declared bullet colour group (<c>a:buClrTx</c> or <c>a:buClr</c>), which inherits independently of the
    /// other bullet groups (FR-TXT-060). <see langword="null"/> when undeclared.
    /// </summary>
    public BulletColor? BulletColor
    {
        get => _bulletColor;
        set => ModelProperty.Set(this, ref _bulletColor, value);
    }

    /// <summary>
    /// Gets or sets the declared bullet size group (<c>a:buSzTx</c>, <c>a:buSzPct</c> or <c>a:buSzPts</c>), which inherits
    /// independently of the other bullet groups (FR-TXT-060). <see langword="null"/> when undeclared.
    /// </summary>
    public BulletSize? BulletSize
    {
        get => _bulletSize;
        set => ModelProperty.Set(this, ref _bulletSize, value);
    }

    /// <summary>
    /// Gets or sets the declared bullet typeface group (<c>a:buFontTx</c> or <c>a:buFont</c>), which inherits independently
    /// of the other bullet groups (FR-TXT-060). <see langword="null"/> when undeclared.
    /// </summary>
    public BulletTypeface? BulletFont
    {
        get => _bulletFont;
        set => ModelProperty.Set(this, ref _bulletFont, value);
    }

    /// <summary>
    /// Gets or sets the declared bullet kind group (<c>a:buNone</c>, <c>a:buAutoNum</c>, <c>a:buChar</c> or <c>a:buBlip</c>),
    /// which inherits independently of the other bullet groups (FR-TXT-060). <see langword="null"/> when undeclared.
    /// </summary>
    public Bullet? Bullet
    {
        get => _bullet;
        set => ModelProperty.Set(this, ref _bullet, value);
    }

    /// <summary>
    /// Gets the declared tab stops (<c>a:tabLst</c>). <see langword="null"/> means that no list is declared and the paragraph
    /// inherits it; an empty list is a declared empty <c>&lt;a:tabLst/&gt;</c> (FR-TXT-046). The list is a snapshot that does
    /// not change; read the property again after a change. Change the tab stops with <see cref="SetTabStops"/>,
    /// <see cref="AddTabStop"/> and <see cref="RemoveTabStop"/>.
    /// </summary>
    public IReadOnlyList<TabStop>? TabStops => _tabStops;

    /// <summary>
    /// Gets the default run properties of the paragraph (<c>a:defRPr</c>), which exist on every property set and take part in
    /// run inheritance (FR-TXT-049). They declare nothing until a value is set.
    /// </summary>
    /// <remarks>They are allocated the first time they are read, because most paragraphs declare none. It is safe to read them from several threads, also the first time.</remarks>
    public RunProperties DefaultRunProperties
    {
        get
        {
            RunProperties? existing = Volatile.Read(ref _defaultRunProperties);
            if (existing is not null)
            {
                return existing;
            }

            RunProperties created = Adopt(new RunProperties());
            return Interlocked.CompareExchange(ref _defaultRunProperties, created, null) ?? created;
        }
    }

    /// <summary>Gets <see cref="DefaultRunProperties"/> when they were read or declared before, or <see langword="null"/>, which means that they declare nothing. Does not allocate.</summary>
    internal RunProperties? DefaultRunPropertiesOrNull => Volatile.Read(ref _defaultRunProperties);

    /// <summary>
    /// Replaces the declared tab stops. The list is sorted by position; of several tab stops at one position the last one
    /// stays (FR-TXT-045).
    /// </summary>
    /// <param name="tabStops">The tab stops in any order, or <see langword="null"/> to declare no list. An empty sequence declares an empty list.</param>
    /// <exception cref="ArgumentException">More than 32 distinct positions are given.</exception>
    public void SetTabStops(IEnumerable<TabStop>? tabStops)
    {
        ReplaceTabStops(tabStops is null ? null : TabStopList.Normalize(tabStops, nameof(tabStops)));
    }

    /// <summary>
    /// Adds a tab stop to the declared list, which is declared by this call when it was not: the list stays sorted, and a tab
    /// stop already at the position is replaced (FR-TXT-045).
    /// </summary>
    /// <param name="tabStop">The tab stop.</param>
    /// <exception cref="ArgumentException">The list already holds 32 tab stops at other positions.</exception>
    public void AddTabStop(TabStop tabStop)
    {
        ReplaceTabStops((_tabStops ?? TabStopList.Empty).With(tabStop));
    }

    /// <summary>
    /// Removes the tab stop at a position. The list stays declared, also when it becomes empty; use <see cref="SetTabStops"/>
    /// with <see langword="null"/> to declare no list.
    /// </summary>
    /// <param name="position">The position of the tab stop.</param>
    /// <returns><see langword="true"/> when a tab stop was removed.</returns>
    public bool RemoveTabStop(Length position)
    {
        if (_tabStops is null)
        {
            return false;
        }

        TabStopList without = _tabStops.Without(position);
        if (ReferenceEquals(without, _tabStops))
        {
            return false;
        }

        ReplaceTabStops(without);
        return true;
    }

    /// <summary>Sets <see cref="Alignment"/> from a token of a file: a schema token sets its member, any other sets <see cref="TextAlignment.Unknown"/> and keeps the token.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetAlignmentToken(string token)
    {
        ModelProperty.Set(this, ref _alignment, TextEnumSlot<TextAlignment>.FromToken(TextTokens.Alignment, token, nameof(token)));
    }

    /// <summary>Sets <see cref="FontAlignment"/> from a token of a file; see <see cref="SetAlignmentToken"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetFontAlignmentToken(string token)
    {
        ModelProperty.Set(this, ref _fontAlignment, TextEnumSlot<FontAlignment>.FromToken(TextTokens.FontAlign, token, nameof(token)));
    }

    /// <summary>
    /// Sets <see cref="DefaultTabSize"/> as a file declares it. A file may hold a negative value, which the loader keeps
    /// (FR-TXT-047); the public setter rejects it.
    /// </summary>
    /// <param name="value">The value, or <see langword="null"/> when undeclared.</param>
    /// <exception cref="ArgumentOutOfRangeException">The value does not fit in a signed 32-bit EMU value.</exception>
    internal void LoadDefaultTabSize(Length? value)
    {
        if (value is { } size && !size.IsCoordinate32)
        {
            throw new ArgumentOutOfRangeException(nameof(value), size, "The default tab size must fit in a signed 32-bit EMU value.");
        }

        ModelProperty.Set(this, ref _defaultTabSize, value);
    }

    /// <summary>
    /// Sets the tab stops as a file declares them: the declared order and count are kept, with duplicates and more than 32
    /// stops (FR-TXT-045, SR-TXT-054). The next call of <see cref="SetTabStops"/> or <see cref="AddTabStop"/> normalizes them.
    /// </summary>
    /// <param name="tabStops">The tab stops as declared, or <see langword="null"/> when no list is declared.</param>
    internal void LoadTabStops(IEnumerable<TabStop>? tabStops)
    {
        ReplaceTabStops(tabStops is null ? null : TabStopList.FromFile(tabStops, nameof(tabStops)));
    }

    /// <inheritdoc/>
    internal override void BeforeChangeRecorded()
    {
        TextBody.MarkLayoutDirty(this);
    }

    /// <summary>
    /// Creates a detached copy that declares the same values, holds a copy of <see cref="DefaultRunProperties"/> and the same
    /// preserved payloads (spec 11 section 6.6). The declared values are immutable, and the tab stop list is an immutable
    /// snapshot, so the copy shares them; it shares no node with this instance.
    /// </summary>
    /// <returns>The copy, which has no owner.</returns>
    internal ParagraphProperties Clone()
    {
        var copy = new ParagraphProperties
        {
            _level = _level,
            _marginLeft = _marginLeft,
            _marginRight = _marginRight,
            _indent = _indent,
            _alignment = _alignment,
            _defaultTabSize = _defaultTabSize,
            _rightToLeft = _rightToLeft,
            _eastAsianLineBreak = _eastAsianLineBreak,
            _latinLineBreak = _latinLineBreak,
            _hangingPunctuation = _hangingPunctuation,
            _fontAlignment = _fontAlignment,
            _lineSpacing = _lineSpacing,
            _spaceBefore = _spaceBefore,
            _spaceAfter = _spaceAfter,
            _bulletColor = _bulletColor,
            _bulletSize = _bulletSize,
            _bulletFont = _bulletFont,
            _bullet = _bullet,
            _tabStops = _tabStops,
        };
        if (DefaultRunPropertiesOrNull is { } defaultRunProperties)
        {
            copy._defaultRunProperties = copy.Adopt(defaultRunProperties.Clone());

            // That an a:defRPr which declares nothing was in the file goes with every copy.
            ListStyleMapper.CopyReadState(defaultRunProperties, copy._defaultRunProperties);
        }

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

    private static Length? CheckMargin(Length? value, string paramName)
    {
        if (value is { } margin && (margin.Emu < 0 || margin.Emu > MaxMarginEmu))
        {
            throw new ArgumentOutOfRangeException(paramName, margin, "A margin must be from 0 to 51206400 EMU.");
        }

        return value;
    }

    private void ReplaceTabStops(TabStopList? next)
    {
        if (_tabStops is null ? next is null : next is not null && _tabStops.HasSameItems(next))
        {
            return;
        }

        ModelProperty.Set(this, ref _tabStops, next);
    }
}
