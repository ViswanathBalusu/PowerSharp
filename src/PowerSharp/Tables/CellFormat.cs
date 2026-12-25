// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Tables;

/// <summary>
/// The declared formatting of a table cell (<c>a:tcPr</c>, <c>CT_TableCellProperties</c> of ECMA-376 Part 1 §21.1.3.17; spec 13 section 3.3, FR-TBL-040 to
/// FR-TBL-046, SR-TBL-020 to SR-TBL-022): the margins, the anchor, the text direction, the horizontal overflow, the six borders, the fill and the cell 3D format.
/// </summary>
/// <remarks>
/// <para>
/// A cell owns exactly one <see cref="CellFormat"/> for its whole life, reached through <see cref="TableCell.Format"/>. Every member is a declared value:
/// <see langword="null"/> means that the cell declares nothing and the value comes from the table style or, for the members that no style defines (margins, anchor,
/// text direction, overflow), from the built-in default (FR-TBL-084). The effective values are resolved by chapter 13 section 6, not by this class.
/// </para>
/// <para>
/// The built-in defaults are the defaults of the schema attributes of <c>a:tcPr</c> (ECMA-376-1:2016 §21.1.3.17) and are published as the <c>Default…</c> members of
/// this class: the left and right margins are <see cref="DefaultHorizontalMargin"/> (<c>marL</c>, <c>marR</c>), the top and bottom margins are
/// <see cref="DefaultVerticalMargin"/> (<c>marT</c>, <c>marB</c>), <see cref="DefaultAnchor"/> (<c>anchor</c>), <see cref="DefaultAnchorCenter"/> (<c>anchorCtr</c>),
/// <see cref="DefaultVertical"/> (<c>vert</c>) and <see cref="DefaultHorizontalOverflow"/> (<c>horzOverflow</c>). They differ from the defaults of a text body
/// (<c>a:bodyPr</c>) in the overflow only: a cell clips, a shape overflows.
/// </para>
/// <para>
/// A border is a <see cref="LineProperties"/> or <see langword="null"/> to inherit from the table style (FR-TBL-044). A line that declares no fill (a
/// <see langword="null"/> <see cref="LineProperties.Fill"/>) or <see cref="Fill.None"/> means "explicitly no border"; it is not the same as <see langword="null"/>.
/// The fill accepts every kind of fill except the group fill (FR-TBL-045): a cell has no group to take a fill from.
/// </para>
/// <para>
/// The anchor, the text direction and the overflow reuse the text types of chapter 11 (<see cref="TextAnchor"/>, <see cref="VerticalTextKind"/> and
/// <see cref="TextHorizontalOverflow"/>, the schema types <c>ST_TextAnchoringType</c>, <c>ST_TextVerticalType</c> and <c>ST_TextHorzOverflowType</c>), and a
/// token of a file that the schema does not list is kept with its raw token like in <see cref="TextBodyProperties"/> (SR-TXT-167). A setter validates its value
/// and throws; the loader of a file may bring values that the API rejects (a negative margin) and keeps them as declared.
/// </para>
/// <para>
/// Content of <c>a:tcPr</c> that the model does not understand, including the extension list of <c>a:cell3D</c>, is kept in <see cref="ModelNode.Preserved"/>.
/// Each setter that changes a value records one mutation; assigning the value a property already holds changes nothing.
/// </para>
/// </remarks>
public sealed partial class CellFormat : ModelNode
{
    /// <summary>The effective left and right margin of a cell that declares none: 91,440 EMU, 0.1 inch (<c>a:tcPr@marL</c> and <c>@marR</c>, ECMA-376-1:2016 §21.1.3.17, FR-TBL-040).</summary>
    public static readonly Length DefaultHorizontalMargin = new(91_440);

    /// <summary>The effective top and bottom margin of a cell that declares none: 45,720 EMU, 0.05 inch (<c>a:tcPr@marT</c> and <c>@marB</c>, ECMA-376-1:2016 §21.1.3.17, FR-TBL-040).</summary>
    public static readonly Length DefaultVerticalMargin = new(45_720);

    /// <summary>The effective anchor of a cell that declares none: top (<c>a:tcPr@anchor</c>, ECMA-376-1:2016 §21.1.3.17, FR-TBL-041).</summary>
    public const TextAnchor DefaultAnchor = TextAnchor.Top;

    /// <summary>The effective anchor centring of a cell that declares none: off (<c>a:tcPr@anchorCtr</c>, ECMA-376-1:2016 §21.1.3.17, FR-TBL-041).</summary>
    public const bool DefaultAnchorCenter = false;

    /// <summary>The effective text direction of a cell that declares none: horizontal (<c>a:tcPr@vert</c>, ECMA-376-1:2016 §21.1.3.17, FR-TBL-042).</summary>
    public const VerticalTextKind DefaultVertical = VerticalTextKind.Horizontal;

    /// <summary>The effective horizontal overflow of a cell that declares none: clip (<c>a:tcPr@horzOverflow</c>, ECMA-376-1:2016 §21.1.3.17, FR-TBL-043).</summary>
    public const TextHorizontalOverflow DefaultHorizontalOverflow = TextHorizontalOverflow.Clip;

    /// <summary>The effective material of a cell 3D format that declares none: plastic (<c>a:cell3D@prstMaterial</c>, ECMA-376-1:2016 §21.1.3.4, FR-TBL-046).</summary>
    public const PresetMaterial DefaultMaterial = PresetMaterial.Plastic;

    // The largest ST_Coordinate32 value, in EMU.
    private const long MaxCoordinate32Emu = int.MaxValue;

    private Length? _marginLeft;
    private Length? _marginRight;
    private Length? _marginTop;
    private Length? _marginBottom;
    private TextEnumSlot<TextAnchor>? _anchor;
    private bool? _anchorCenter;
    private TextEnumSlot<VerticalTextKind>? _vertical;
    private TextEnumSlot<TextHorizontalOverflow>? _horizontalOverflow;
    private LineProperties? _borderLeft;
    private LineProperties? _borderRight;
    private LineProperties? _borderTop;
    private LineProperties? _borderBottom;
    private LineProperties? _borderDiagonalDown;
    private LineProperties? _borderDiagonalUp;
    private Fill? _fill;
    private Cell3D? _cell3D;

    /// <summary>Initializes formatting that declares nothing, which is <c>&lt;a:tcPr/&gt;</c>. The cell that owns it creates it.</summary>
    internal CellFormat()
    {
    }

    /// <summary>
    /// Gets or sets the declared left margin of the text in the cell (<c>marL</c>). <see langword="null"/> when undeclared; the effective default is
    /// <see cref="DefaultHorizontalMargin"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or does not fit in a signed 32-bit EMU value; nothing changes.</exception>
    public Length? MarginLeft
    {
        get => _marginLeft;
        set => ModelProperty.Set(this, ref _marginLeft, CheckMargin(value, nameof(value)));
    }

    /// <summary>
    /// Gets or sets the declared right margin of the text in the cell (<c>marR</c>). <see langword="null"/> when undeclared; the effective default is
    /// <see cref="DefaultHorizontalMargin"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or does not fit in a signed 32-bit EMU value; nothing changes.</exception>
    public Length? MarginRight
    {
        get => _marginRight;
        set => ModelProperty.Set(this, ref _marginRight, CheckMargin(value, nameof(value)));
    }

    /// <summary>
    /// Gets or sets the declared top margin of the text in the cell (<c>marT</c>). <see langword="null"/> when undeclared; the effective default is
    /// <see cref="DefaultVerticalMargin"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or does not fit in a signed 32-bit EMU value; nothing changes.</exception>
    public Length? MarginTop
    {
        get => _marginTop;
        set => ModelProperty.Set(this, ref _marginTop, CheckMargin(value, nameof(value)));
    }

    /// <summary>
    /// Gets or sets the declared bottom margin of the text in the cell (<c>marB</c>). <see langword="null"/> when undeclared; the effective default is
    /// <see cref="DefaultVerticalMargin"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or does not fit in a signed 32-bit EMU value; nothing changes.</exception>
    public Length? MarginBottom
    {
        get => _marginBottom;
        set => ModelProperty.Set(this, ref _marginBottom, CheckMargin(value, nameof(value)));
    }

    /// <summary>
    /// Gets or sets the declared vertical anchor of the text in the cell (<c>anchor</c>): top, center, bottom, justified or distributed (FR-TBL-041).
    /// <see langword="null"/> when undeclared; the effective default is <see cref="DefaultAnchor"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TextAnchor"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TextAnchor.Unknown"/>, which only a file token sets.</exception>
    public TextAnchor? Anchor
    {
        get => _anchor?.Value;
        set => ModelProperty.Set(this, ref _anchor, TextEnumSlot<TextAnchor>.FromValue(TextTokens.Anchor, value, nameof(value)));
    }

    /// <summary>Gets the token of an <see cref="Anchor"/> that is <see cref="TextAnchor.Unknown"/>, or <see langword="null"/>.</summary>
    public string? AnchorRawToken => _anchor?.RawToken;

    /// <summary>
    /// Gets or sets the declared anchor centring (<c>anchorCtr</c>): whether the text block is centred across the other axis (FR-TBL-041).
    /// <see langword="null"/> when undeclared; the effective default is <see cref="DefaultAnchorCenter"/>.
    /// </summary>
    public bool? AnchorCenter
    {
        get => _anchorCenter;
        set => ModelProperty.Set(this, ref _anchorCenter, value);
    }

    /// <summary>
    /// Gets or sets the declared text direction (<c>vert</c>), every member of <c>ST_TextVerticalType</c> (FR-TBL-042). <see langword="null"/> when
    /// undeclared; the effective default is <see cref="DefaultVertical"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="VerticalTextKind"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="VerticalTextKind.Unknown"/>, which only a file token sets.</exception>
    public VerticalTextKind? Vertical
    {
        get => _vertical?.Value;
        set => ModelProperty.Set(this, ref _vertical, TextEnumSlot<VerticalTextKind>.FromValue(TextTokens.VerticalText, value, nameof(value)));
    }

    /// <summary>Gets the token of a <see cref="Vertical"/> that is <see cref="VerticalTextKind.Unknown"/>, or <see langword="null"/>.</summary>
    public string? VerticalRawToken => _vertical?.RawToken;

    /// <summary>
    /// Gets or sets the declared horizontal overflow (<c>horzOverflow</c>): <see cref="TextHorizontalOverflow.Clip"/> or <see cref="TextHorizontalOverflow.Overflow"/>
    /// (FR-TBL-043). <see langword="null"/> when undeclared; the effective default is <see cref="DefaultHorizontalOverflow"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TextHorizontalOverflow"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TextHorizontalOverflow.Unknown"/>, which only a file token sets.</exception>
    public TextHorizontalOverflow? HorizontalOverflow
    {
        get => _horizontalOverflow?.Value;
        set => ModelProperty.Set(this, ref _horizontalOverflow, TextEnumSlot<TextHorizontalOverflow>.FromValue(TextTokens.HorizontalOverflow, value, nameof(value)));
    }

    /// <summary>Gets the token of a <see cref="HorizontalOverflow"/> that is <see cref="TextHorizontalOverflow.Unknown"/>, or <see langword="null"/>.</summary>
    public string? HorizontalOverflowRawToken => _horizontalOverflow?.RawToken;

    /// <summary>
    /// Gets or sets the declared left border (<c>a:lnL</c>), or <see langword="null"/> to inherit it from the table style. A line without a fill means
    /// "explicitly no border" (FR-TBL-044).
    /// </summary>
    /// <remarks>
    /// Setting one of the four side borders of a cell in a table writes both sides of the shared edge, as PowerPoint does, because only the border of the
    /// upper or left cell is drawn. On the origin of a merged area it sets the whole side of the area. Reading a file never changes its borders.
    /// </remarks>
    public LineProperties? BorderLeft
    {
        get => _borderLeft;
        set => SetSharedBorder(Effective.CellEdge.Left, value);
    }

    /// <summary>Gets or sets the declared right border (<c>a:lnR</c>); see <see cref="BorderLeft"/>.</summary>
    public LineProperties? BorderRight
    {
        get => _borderRight;
        set => SetSharedBorder(Effective.CellEdge.Right, value);
    }

    /// <summary>Gets or sets the declared top border (<c>a:lnT</c>); see <see cref="BorderLeft"/>.</summary>
    public LineProperties? BorderTop
    {
        get => _borderTop;
        set => SetSharedBorder(Effective.CellEdge.Top, value);
    }

    /// <summary>Gets or sets the declared bottom border (<c>a:lnB</c>); see <see cref="BorderLeft"/>.</summary>
    public LineProperties? BorderBottom
    {
        get => _borderBottom;
        set => SetSharedBorder(Effective.CellEdge.Bottom, value);
    }

    /// <summary>Gets or sets the declared diagonal border from the top-left to the bottom-right corner (<c>a:lnTlToBr</c>); see <see cref="BorderLeft"/>.</summary>
    public LineProperties? BorderDiagonalDown
    {
        get => _borderDiagonalDown;
        set => ModelProperty.Set(this, ref _borderDiagonalDown, value);
    }

    /// <summary>Gets or sets the declared diagonal border from the bottom-left to the top-right corner (<c>a:lnBlToTr</c>); see <see cref="BorderLeft"/>.</summary>
    public LineProperties? BorderDiagonalUp
    {
        get => _borderDiagonalUp;
        set => ModelProperty.Set(this, ref _borderDiagonalUp, value);
    }

    /// <summary>
    /// Gets or sets the declared fill of the cell (the fill choice of <c>a:tcPr</c>), or <see langword="null"/> when the cell declares none and the fill
    /// comes from the table style. <see cref="Fill.None"/> is a declared <c>a:noFill</c> and is distinct from <see langword="null"/>. Every kind of fill is
    /// accepted except the group fill (FR-TBL-045).
    /// </summary>
    /// <exception cref="ArgumentException">The value is a <see cref="GroupFill"/>; nothing changes.</exception>
    public Fill? Fill
    {
        get => _fill;
        set => ModelProperty.Set(this, ref _fill, CheckFill(value, nameof(value)));
    }

    /// <summary>Gets or sets the declared 3D format of the cell (<c>a:cell3D</c>, FR-TBL-046), or <see langword="null"/> when the cell declares none.</summary>
    public Cell3D? Cell3D
    {
        get => _cell3D;
        set => ModelProperty.Set(this, ref _cell3D, value);
    }

    /// <summary>Exchanges what belongs to the left and the right side: margins, borders and the two diagonals. The neighbours are not changed, since the caller mirrors the whole table.</summary>
    internal void MirrorSides()
    {
        (Length? marginLeft, Length? marginRight) = (_marginLeft, _marginRight);
        (LineProperties? borderLeft, LineProperties? borderRight) = (_borderLeft, _borderRight);
        (LineProperties? down, LineProperties? up) = (_borderDiagonalDown, _borderDiagonalUp);
        _ = ModelProperty.Set(this, ref _marginLeft, marginRight);
        _ = ModelProperty.Set(this, ref _marginRight, marginLeft);
        SetOwnSides(borderRight, borderLeft);
        _ = ModelProperty.Set(this, ref _borderDiagonalDown, up);
        _ = ModelProperty.Set(this, ref _borderDiagonalUp, down);
    }

    /// <summary>Sets the borders at the sides of this cell alone.</summary>
    internal void SetOwnSides(LineProperties? left, LineProperties? right)
    {
        _ = ModelProperty.Set(this, ref _borderLeft, left);
        _ = ModelProperty.Set(this, ref _borderRight, right);
    }

    /// <summary>Gets a value indicating whether the format declares nothing and keeps no preserved content, so a writer can omit <c>a:tcPr</c> unless the file had it.</summary>
    internal bool IsEmpty =>
        _marginLeft is null && _marginRight is null && _marginTop is null && _marginBottom is null
        && _anchor is null && _anchorCenter is null && _vertical is null && _horizontalOverflow is null
        && _borderLeft is null && _borderRight is null && _borderTop is null && _borderBottom is null && _borderDiagonalDown is null && _borderDiagonalUp is null
        && _fill is null && _cell3D is null && !HasPreserved;

    /// <inheritdoc/>
    internal override string DiagnosticName => Parent is { } owner ? "the format of " + owner.DiagnosticName : nameof(CellFormat);

    /// <summary>
    /// Returns the format of <paramref name="owner"/> held in <paramref name="slot"/>, creating and attaching it the first time. The first read from several
    /// threads at once yields one instance.
    /// </summary>
    /// <param name="owner">The cell that owns the format.</param>
    /// <param name="slot">The field of <paramref name="owner"/> that holds it, <see langword="null"/> until it is first needed.</param>
    /// <returns>The format, never <see langword="null"/>.</returns>
    internal static CellFormat GetOrCreate(TableCell owner, ref CellFormat? slot)
    {
        CellFormat? existing = Volatile.Read(ref slot);
        if (existing is not null)
        {
            return existing;
        }

        // Attaching a node that the cell holds for its whole life is not a mutation and is not versioned (ModelNode.Adopt).
        var created = new CellFormat();
        created.AttachTo(owner);
        return Interlocked.CompareExchange(ref slot, created, null) ?? created;
    }

    /// <summary>Sets <see cref="Anchor"/> from a token of a file: a schema token sets its member, any other sets <see cref="TextAnchor.Unknown"/> and keeps the token.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetAnchorToken(string token)
    {
        _ = ModelProperty.Set(this, ref _anchor, TextEnumSlot<TextAnchor>.FromToken(TextTokens.Anchor, token, nameof(token)));
    }

    /// <summary>Sets <see cref="Vertical"/> from a token of a file; see <see cref="SetAnchorToken"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetVerticalToken(string token)
    {
        _ = ModelProperty.Set(this, ref _vertical, TextEnumSlot<VerticalTextKind>.FromToken(TextTokens.VerticalText, token, nameof(token)));
    }

    /// <summary>Sets <see cref="HorizontalOverflow"/> from a token of a file; see <see cref="SetAnchorToken"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetHorizontalOverflowToken(string token)
    {
        _ = ModelProperty.Set(this, ref _horizontalOverflow, TextEnumSlot<TextHorizontalOverflow>.FromToken(TextTokens.HorizontalOverflow, token, nameof(token)));
    }

    /// <summary>
    /// Sets the four margins as a file declares them, as one mutation. A file may hold a negative margin (<c>ST_Coordinate32</c> is signed), which the loader
    /// keeps and passes to layout unchanged; the public setters reject it, like those of <see cref="TextBodyProperties"/> (FR-TXT-021).
    /// </summary>
    /// <param name="left"><c>marL</c>, or <see langword="null"/> when undeclared.</param>
    /// <param name="top"><c>marT</c>, or <see langword="null"/> when undeclared.</param>
    /// <param name="right"><c>marR</c>, or <see langword="null"/> when undeclared.</param>
    /// <param name="bottom"><c>marB</c>, or <see langword="null"/> when undeclared.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value does not fit in a signed 32-bit EMU value; nothing changes.</exception>
    internal void LoadMargins(Length? left, Length? top, Length? right, Length? bottom)
    {
        CheckCoordinate32(left, nameof(left));
        CheckCoordinate32(top, nameof(top));
        CheckCoordinate32(right, nameof(right));
        CheckCoordinate32(bottom, nameof(bottom));
        if (_marginLeft == left && _marginTop == top && _marginRight == right && _marginBottom == bottom)
        {
            return;
        }

        using var batch = ChangeBatch.Begin(this);
        _ = ModelProperty.Set(this, ref _marginLeft, left);
        _ = ModelProperty.Set(this, ref _marginTop, top);
        _ = ModelProperty.Set(this, ref _marginRight, right);
        _ = ModelProperty.Set(this, ref _marginBottom, bottom);
    }

    /// <summary>
    /// Copies every declared member of <paramref name="source"/> into this format as one mutation, for the structural edits that copy the formatting of a
    /// neighbouring cell (spec 13 section 6.8). The records are immutable and shared, so no member is cloned. Preserved content is not copied, and a
    /// token of a file that the schema does not list is copied with its raw token.
    /// </summary>
    /// <param name="source">The format to copy; it may be this format.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    internal void CopyDeclaredFrom(CellFormat source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(source, this))
        {
            return;
        }

        using var batch = ChangeBatch.Begin(this);
        _ = ModelProperty.Set(this, ref _marginLeft, source._marginLeft);
        _ = ModelProperty.Set(this, ref _marginRight, source._marginRight);
        _ = ModelProperty.Set(this, ref _marginTop, source._marginTop);
        _ = ModelProperty.Set(this, ref _marginBottom, source._marginBottom);
        _ = ModelProperty.Set(this, ref _anchor, source._anchor);
        _ = ModelProperty.Set(this, ref _anchorCenter, source._anchorCenter);
        _ = ModelProperty.Set(this, ref _vertical, source._vertical);
        _ = ModelProperty.Set(this, ref _horizontalOverflow, source._horizontalOverflow);
        _ = ModelProperty.Set(this, ref _borderLeft, source._borderLeft);
        _ = ModelProperty.Set(this, ref _borderRight, source._borderRight);
        _ = ModelProperty.Set(this, ref _borderTop, source._borderTop);
        _ = ModelProperty.Set(this, ref _borderBottom, source._borderBottom);
        _ = ModelProperty.Set(this, ref _borderDiagonalDown, source._borderDiagonalDown);
        _ = ModelProperty.Set(this, ref _borderDiagonalUp, source._borderDiagonalUp);
        _ = ModelProperty.Set(this, ref _fill, source._fill);
        _ = ModelProperty.Set(this, ref _cell3D, source._cell3D);
    }

    /// <summary>Gives the detached copy of a formatting the images of another presentation; see <see cref="ShapeFormat.MapImages"/>.</summary>
    /// <param name="mapFill">Gives the fill with the images of the other presentation.</param>
    internal void MapImages(Func<Fill, Fill> mapFill)
    {
        _fill = _fill is null ? null : mapFill(_fill);
    }

    /// <summary>Removes every declared member as one mutation, the direct formatting that <c>ClearDirectFormatting</c> removes (FR-TBL-111). Preserved content stays.</summary>
    internal void ClearDeclared()
    {
        using var batch = ChangeBatch.Begin(this);
        _ = ModelProperty.Set(this, ref _marginLeft, null);
        _ = ModelProperty.Set(this, ref _marginRight, null);
        _ = ModelProperty.Set(this, ref _marginTop, null);
        _ = ModelProperty.Set(this, ref _marginBottom, null);
        _ = ModelProperty.Set(this, ref _anchor, null);
        _ = ModelProperty.Set(this, ref _anchorCenter, null);
        _ = ModelProperty.Set(this, ref _vertical, null);
        _ = ModelProperty.Set(this, ref _horizontalOverflow, null);
        _ = ModelProperty.Set(this, ref _borderLeft, null);
        _ = ModelProperty.Set(this, ref _borderRight, null);
        _ = ModelProperty.Set(this, ref _borderTop, null);
        _ = ModelProperty.Set(this, ref _borderBottom, null);
        _ = ModelProperty.Set(this, ref _borderDiagonalDown, null);
        _ = ModelProperty.Set(this, ref _borderDiagonalUp, null);
        _ = ModelProperty.Set(this, ref _fill, null);
        _ = ModelProperty.Set(this, ref _cell3D, null);
    }

    private static Length? CheckMargin(Length? value, string paramName)
    {
        if (value is { } margin && (margin.Emu < 0 || margin.Emu > MaxCoordinate32Emu))
        {
            throw new ArgumentOutOfRangeException(paramName, margin, "A margin must be zero or more and fit in a signed 32-bit EMU value.");
        }

        return value;
    }

    private static void CheckCoordinate32(Length? value, string paramName)
    {
        if (value is { } length && !length.IsCoordinate32)
        {
            throw new ArgumentOutOfRangeException(paramName, length, "A margin must fit in a signed 32-bit EMU value.");
        }
    }

    private static Fill? CheckFill(Fill? value, string paramName)
    {
        if (value is GroupFill)
        {
            throw new ArgumentException("A table cell cannot take a group fill (a:grpFill): it has no group shape to take the fill from. Use null to inherit the fill of the table style.", paramName);
        }

        return value;
    }
}
