// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

// Owed to later tasks (the spec 11 section 3.3 members that this class cannot have yet):
//   - Warp (TextWarp: preset plus the adjustment guides of a:prstTxWarp/a:avLst) waits for GeometryGuide of chapter 9; until
//     then WarpPreset and WarpPresetRawToken hold the preset, and TextWarp replaces them when the guide model exists.
//   - Scene3D and Text3D are added by T11.28.04 once the 3D models of chapter 10 exist.

/// <summary>
/// The body properties of a text body (<c>a:bodyPr</c>, <c>CT_TextBodyProperties</c>; spec 11 section 3.3, FR-TXT-020 to
/// FR-TXT-028, FR-TXT-030, SR-TXT-001 to SR-TXT-028). Every member is a nullable declared value: <see langword="null"/> means
/// that the body declares nothing and inherits the value (AP3); the effective values come from the inheritance chain
/// (spec 11 section 6.1.4), not from this class.
/// </summary>
/// <remarks>
/// <para>
/// A setter validates its value and throws; the loader of a file may bring values that the API rejects (a negative inset,
/// FR-TXT-021) and keeps them as declared. An enumeration property holds a schema member or <see langword="null"/>; a token
/// of a file that is not in the schema is kept with its raw token (SR-TXT-167), readable through the <c>…RawToken</c>
/// property while the property reads the <c>Unknown</c> member.
/// </para>
/// <para>
/// Each setter that changes a value records one mutation of the presentation (FR-ARC-031); assigning the value a property
/// already holds changes nothing.
/// </para>
/// </remarks>
public sealed class TextBodyProperties : ModelNode
{
    // The largest ST_Coordinate32 / ST_PositiveCoordinate32 value, in EMU.
    private const long MaxCoordinate32Emu = int.MaxValue;

    private Angle? _rotation;
    private bool? _spaceFirstLastParagraph;
    private TextEnumSlot<TextVerticalOverflow>? _verticalOverflow;
    private TextEnumSlot<TextHorizontalOverflow>? _horizontalOverflow;
    private TextEnumSlot<VerticalTextKind>? _verticalType;
    private TextEnumSlot<TextWrapping>? _wrap;
    private Length? _insetLeft;
    private Length? _insetTop;
    private Length? _insetRight;
    private Length? _insetBottom;
    private int? _columnCount;
    private Length? _columnSpacing;
    private bool? _rightToLeftColumns;
    private bool? _fromWordArt;
    private TextEnumSlot<TextAnchor>? _anchor;
    private bool? _anchorCenter;
    private bool? _forceAntialias;
    private bool? _upright;
    private bool? _compatibleLineSpacing;
    private TextEnumSlot<TextWarpPreset>? _warpPreset;
    private Autofit? _autofit;

    /// <summary>Initializes body properties that declare nothing, which is <c>&lt;a:bodyPr/&gt;</c> (SR-TXT-001).</summary>
    public TextBodyProperties()
    {
    }

    /// <summary>
    /// Gets or sets the declared additional rotation of the text inside its shape (<c>rot</c>), kept as given and not
    /// normalized (FR-TXT-028). <see langword="null"/> when undeclared; the schema default is 0.
    /// </summary>
    public Angle? Rotation
    {
        get => _rotation;
        set => ModelProperty.Set(this, ref _rotation, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>spcFirstLastPara</c>: whether the spacing before the first paragraph and after the last
    /// one counts (FR-TXT-030). <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? SpaceFirstLastParagraph
    {
        get => _spaceFirstLastParagraph;
        set => ModelProperty.Set(this, ref _spaceFirstLastParagraph, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>vertOverflow</c>: what happens to text that is taller than the body.
    /// <see langword="null"/> when undeclared; the schema default is <see cref="TextVerticalOverflow.Overflow"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TextVerticalOverflow"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TextVerticalOverflow.Unknown"/>, which only a file token sets.</exception>
    public TextVerticalOverflow? VerticalOverflow
    {
        get => _verticalOverflow?.Value;
        set => ModelProperty.Set(this, ref _verticalOverflow, TextEnumSlot<TextVerticalOverflow>.FromValue(TextTokens.VerticalOverflow, value, nameof(value)));
    }

    /// <summary>Gets the token of a <see cref="VerticalOverflow"/> that is <see cref="TextVerticalOverflow.Unknown"/>, or <see langword="null"/>.</summary>
    public string? VerticalOverflowRawToken => _verticalOverflow?.RawToken;

    /// <summary>
    /// Gets or sets the declared <c>horzOverflow</c>: what happens to text that is wider than the body.
    /// <see langword="null"/> when undeclared; the schema default is <see cref="TextHorizontalOverflow.Overflow"/>.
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
    /// Gets or sets the declared <c>vert</c>: the direction of the text (FR-TXT-023). <see langword="null"/> when undeclared;
    /// the schema default is <see cref="VerticalTextKind.Horizontal"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="VerticalTextKind"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="VerticalTextKind.Unknown"/>, which only a file token sets.</exception>
    public VerticalTextKind? VerticalType
    {
        get => _verticalType?.Value;
        set => ModelProperty.Set(this, ref _verticalType, TextEnumSlot<VerticalTextKind>.FromValue(TextTokens.VerticalText, value, nameof(value)));
    }

    /// <summary>Gets the token of a <see cref="VerticalType"/> that is <see cref="VerticalTextKind.Unknown"/>, or <see langword="null"/>.</summary>
    public string? VerticalTypeRawToken => _verticalType?.RawToken;

    /// <summary>
    /// Gets or sets the declared <c>wrap</c>: whether lines break at the right edge. <see langword="null"/> when undeclared;
    /// the schema default is <see cref="TextWrapping.Square"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TextWrapping"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TextWrapping.Unknown"/>, which only a file token sets.</exception>
    public TextWrapping? Wrap
    {
        get => _wrap?.Value;
        set => ModelProperty.Set(this, ref _wrap, TextEnumSlot<TextWrapping>.FromValue(TextTokens.Wrapping, value, nameof(value)));
    }

    /// <summary>Gets the token of a <see cref="Wrap"/> that is <see cref="TextWrapping.Unknown"/>, or <see langword="null"/>.</summary>
    public string? WrapRawToken => _wrap?.RawToken;

    /// <summary>
    /// Gets or sets the declared left inset (<c>lIns</c>). <see langword="null"/> when undeclared; the schema default is
    /// 91440 EMU (0.1 inch).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or larger than a 32-bit EMU value (FR-TXT-021).</exception>
    public Length? InsetLeft
    {
        get => _insetLeft;
        set => ModelProperty.Set(this, ref _insetLeft, CheckInset(value, nameof(value)));
    }

    /// <summary>
    /// Gets or sets the declared top inset (<c>tIns</c>). <see langword="null"/> when undeclared; the schema default is
    /// 45720 EMU (0.05 inch).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or larger than a 32-bit EMU value (FR-TXT-021).</exception>
    public Length? InsetTop
    {
        get => _insetTop;
        set => ModelProperty.Set(this, ref _insetTop, CheckInset(value, nameof(value)));
    }

    /// <summary>
    /// Gets or sets the declared right inset (<c>rIns</c>). <see langword="null"/> when undeclared; the schema default is
    /// 91440 EMU (0.1 inch).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or larger than a 32-bit EMU value (FR-TXT-021).</exception>
    public Length? InsetRight
    {
        get => _insetRight;
        set => ModelProperty.Set(this, ref _insetRight, CheckInset(value, nameof(value)));
    }

    /// <summary>
    /// Gets or sets the declared bottom inset (<c>bIns</c>). <see langword="null"/> when undeclared; the schema default is
    /// 45720 EMU (0.05 inch).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or larger than a 32-bit EMU value (FR-TXT-021).</exception>
    public Length? InsetBottom
    {
        get => _insetBottom;
        set => ModelProperty.Set(this, ref _insetBottom, CheckInset(value, nameof(value)));
    }

    /// <summary>
    /// Gets or sets the declared <c>numCol</c>: the number of text columns, from 1 to 16 (FR-TXT-022).
    /// <see langword="null"/> when undeclared; the schema default is 1.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 1 to 16.</exception>
    public int? ColumnCount
    {
        get => _columnCount;
        set
        {
            if (value is { } count && (count < 1 || count > 16))
            {
                throw new ArgumentOutOfRangeException(nameof(value), count, "The number of text columns must be from 1 to 16.");
            }

            ModelProperty.Set(this, ref _columnCount, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>spcCol</c>: the space between columns, zero or more (FR-TXT-022).
    /// <see langword="null"/> when undeclared; the schema default is 0.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or larger than a 32-bit EMU value.</exception>
    public Length? ColumnSpacing
    {
        get => _columnSpacing;
        set
        {
            if (value is { } spacing && (spacing.Emu < 0 || spacing.Emu > MaxCoordinate32Emu))
            {
                throw new ArgumentOutOfRangeException(nameof(value), spacing, "The space between columns must be zero or more and fit in a signed 32-bit EMU value.");
            }

            ModelProperty.Set(this, ref _columnSpacing, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>rtlCol</c>: whether columns run from right to left. <see langword="null"/> when
    /// undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? RightToLeftColumns
    {
        get => _rightToLeftColumns;
        set => ModelProperty.Set(this, ref _rightToLeftColumns, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>fromWordArt</c>: whether the text came from a WordArt object (FR-TXT-030).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? FromWordArt
    {
        get => _fromWordArt;
        set => ModelProperty.Set(this, ref _fromWordArt, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>anchor</c>: the vertical position of the text in the body (FR-TXT-024).
    /// <see langword="null"/> when undeclared; the schema default is <see cref="TextAnchor.Top"/>. It is independent of
    /// <see cref="AnchorCenter"/>.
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
    /// Gets or sets the declared <c>anchorCtr</c>: whether the text block is centred horizontally (FR-TXT-024).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? AnchorCenter
    {
        get => _anchorCenter;
        set => ModelProperty.Set(this, ref _anchorCenter, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>forceAA</c>: whether text is antialiased regardless of its size (FR-TXT-030).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? ForceAntialias
    {
        get => _forceAntialias;
        set => ModelProperty.Set(this, ref _forceAntialias, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>upright</c>: whether the text ignores the rotation of its shape (FR-TXT-028).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? Upright
    {
        get => _upright;
        set => ModelProperty.Set(this, ref _upright, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>compatLnSpc</c>: whether lines are spaced as in older PowerPoint versions (FR-TXT-030).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? CompatibleLineSpacing
    {
        get => _compatibleLineSpacing;
        set => ModelProperty.Set(this, ref _compatibleLineSpacing, value);
    }

    /// <summary>
    /// Gets or sets the preset of the declared text warp (<c>a:prstTxWarp@prst</c>, FR-TXT-027). <see langword="null"/> means
    /// that no warp is declared; <see cref="TextWarpPreset.NoShape"/> (<c>textNoShape</c>) is a declared warp and differs from
    /// <see langword="null"/>.
    /// </summary>
    /// <remarks>
    /// This property and <see cref="WarpPresetRawToken"/> stand in for the <c>Warp</c> member of spec 11 section 3.3 until the
    /// guide model of chapter 9 exists; the warp's adjustment guides cannot be held yet.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TextWarpPreset"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TextWarpPreset.Unknown"/>, which only a file token sets.</exception>
    public TextWarpPreset? WarpPreset
    {
        get => _warpPreset?.Value;
        set => ModelProperty.Set(this, ref _warpPreset, TextEnumSlot<TextWarpPreset>.FromValue(TextTokens.WarpPreset, value, nameof(value)));
    }

    /// <summary>Gets the token of a <see cref="WarpPreset"/> that is <see cref="TextWarpPreset.Unknown"/>, or <see langword="null"/>.</summary>
    public string? WarpPresetRawToken => _warpPreset?.RawToken;

    /// <summary>
    /// Gets or sets the declared autofit choice (<c>a:noAutofit</c>, <c>a:normAutofit</c> or <c>a:spAutoFit</c>;
    /// FR-TXT-025). <see langword="null"/> means that the body declares none of the three and inherits the choice as a whole.
    /// </summary>
    public Autofit? Autofit
    {
        get => _autofit;
        set => ModelProperty.Set(this, ref _autofit, value);
    }

    /// <summary>Sets <see cref="VerticalOverflow"/> from a token of a file: a schema token sets its member, any other sets <see cref="TextVerticalOverflow.Unknown"/> and keeps the token.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetVerticalOverflowToken(string token)
    {
        ModelProperty.Set(this, ref _verticalOverflow, TextEnumSlot<TextVerticalOverflow>.FromToken(TextTokens.VerticalOverflow, token, nameof(token)));
    }

    /// <summary>Sets <see cref="HorizontalOverflow"/> from a token of a file; see <see cref="SetVerticalOverflowToken"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetHorizontalOverflowToken(string token)
    {
        ModelProperty.Set(this, ref _horizontalOverflow, TextEnumSlot<TextHorizontalOverflow>.FromToken(TextTokens.HorizontalOverflow, token, nameof(token)));
    }

    /// <summary>Sets <see cref="VerticalType"/> from a token of a file; see <see cref="SetVerticalOverflowToken"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetVerticalTypeToken(string token)
    {
        ModelProperty.Set(this, ref _verticalType, TextEnumSlot<VerticalTextKind>.FromToken(TextTokens.VerticalText, token, nameof(token)));
    }

    /// <summary>Sets <see cref="Wrap"/> from a token of a file; see <see cref="SetVerticalOverflowToken"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetWrapToken(string token)
    {
        ModelProperty.Set(this, ref _wrap, TextEnumSlot<TextWrapping>.FromToken(TextTokens.Wrapping, token, nameof(token)));
    }

    /// <summary>Sets <see cref="Anchor"/> from a token of a file; see <see cref="SetVerticalOverflowToken"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetAnchorToken(string token)
    {
        ModelProperty.Set(this, ref _anchor, TextEnumSlot<TextAnchor>.FromToken(TextTokens.Anchor, token, nameof(token)));
    }

    /// <summary>Sets <see cref="WarpPreset"/> from a token of a file; see <see cref="SetVerticalOverflowToken"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetWarpPresetToken(string token)
    {
        ModelProperty.Set(this, ref _warpPreset, TextEnumSlot<TextWarpPreset>.FromToken(TextTokens.WarpPreset, token, nameof(token)));
    }

    /// <summary>
    /// Sets the four insets as a file declares them, as one mutation. A file may hold a negative inset, which the loader keeps
    /// and passes to layout unchanged (FR-TXT-021); the public setters reject it.
    /// </summary>
    /// <param name="left"><c>lIns</c>, or <see langword="null"/> when undeclared.</param>
    /// <param name="top"><c>tIns</c>, or <see langword="null"/> when undeclared.</param>
    /// <param name="right"><c>rIns</c>, or <see langword="null"/> when undeclared.</param>
    /// <param name="bottom"><c>bIns</c>, or <see langword="null"/> when undeclared.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value does not fit in a signed 32-bit EMU value.</exception>
    internal void LoadInsets(Length? left, Length? top, Length? right, Length? bottom)
    {
        CheckCoordinate32(left, nameof(left));
        CheckCoordinate32(top, nameof(top));
        CheckCoordinate32(right, nameof(right));
        CheckCoordinate32(bottom, nameof(bottom));
        if (_insetLeft == left && _insetTop == top && _insetRight == right && _insetBottom == bottom)
        {
            return;
        }

        _insetLeft = left;
        _insetTop = top;
        _insetRight = right;
        _insetBottom = bottom;
        OnChanged(ChangeKind.Property);
    }

    /// <inheritdoc/>
    internal override void BeforeChangeRecorded()
    {
        TextBody.MarkLayoutDirty(this);
    }

    private static Length? CheckInset(Length? value, string paramName)
    {
        if (value is { } inset && (inset.Emu < 0 || inset.Emu > MaxCoordinate32Emu))
        {
            throw new ArgumentOutOfRangeException(paramName, inset, "An inset must be zero or more and fit in a signed 32-bit EMU value.");
        }

        return value;
    }

    private static void CheckCoordinate32(Length? value, string paramName)
    {
        if (value is { } length && !length.IsCoordinate32)
        {
            throw new ArgumentOutOfRangeException(paramName, length, "An inset must fit in a signed 32-bit EMU value.");
        }
    }
}
