// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>
/// The constants of the <c>MathConstants</c> table (OpenType 1.9.1, "MATH — The mathematical typesetting table"), in the order of the
/// table. The first two and the last are percentages, <see cref="DelimitedSubFormulaMinHeight"/> and
/// <see cref="DisplayOperatorMinHeight"/> are plain values in font units, and the others are math value records (font units with a
/// device table).
/// </summary>
internal enum MathConstant
{
    /// <summary>Percentage of scaling down for level 1 superscripts and subscripts.</summary>
    ScriptPercentScaleDown,

    /// <summary>Percentage of scaling down for level 2 (scriptScript) superscripts and subscripts.</summary>
    ScriptScriptPercentScaleDown,

    /// <summary>Minimum height required for a delimited expression to be treated as a sub-formula.</summary>
    DelimitedSubFormulaMinHeight,

    /// <summary>Minimum height of n-ary operators (such as integral and summation) for formulas in display mode.</summary>
    DisplayOperatorMinHeight,

    /// <summary>White space to be left between math formulas to ensure proper line spacing.</summary>
    MathLeading,

    /// <summary>Axis height of the font.</summary>
    AxisHeight,

    /// <summary>Maximum (ink) height of accent base that does not require raising the accents.</summary>
    AccentBaseHeight,

    /// <summary>Maximum (ink) height of accent base that does not require flattening the accents.</summary>
    FlattenedAccentBaseHeight,

    /// <summary>The standard shift down applied to subscript elements.</summary>
    SubscriptShiftDown,

    /// <summary>Maximum allowed height of the (ink) top of subscripts that does not require moving subscripts further down.</summary>
    SubscriptTopMax,

    /// <summary>Minimum allowed drop of the baseline of subscripts relative to the (ink) bottom of the base.</summary>
    SubscriptBaselineDropMin,

    /// <summary>Standard shift up applied to superscript elements.</summary>
    SuperscriptShiftUp,

    /// <summary>Standard shift of superscripts relative to the base, in cramped style.</summary>
    SuperscriptShiftUpCramped,

    /// <summary>Minimum allowed height of the (ink) bottom of superscripts that does not require moving subscripts further up.</summary>
    SuperscriptBottomMin,

    /// <summary>Maximum allowed drop of the baseline of superscripts relative to the (ink) top of the base.</summary>
    SuperscriptBaselineDropMax,

    /// <summary>Minimum gap between the superscript and subscript ink.</summary>
    SubSuperscriptGapMin,

    /// <summary>The maximum level to which the (ink) bottom of superscript can be pushed to increase the gap between superscript and subscript.</summary>
    SuperscriptBottomMaxWithSubscript,

    /// <summary>Extra white space to be added after each subscript and superscript.</summary>
    SpaceAfterScript,

    /// <summary>Minimum gap between the (ink) bottom of the upper limit and the (ink) top of the base operator.</summary>
    UpperLimitGapMin,

    /// <summary>Minimum distance between the baseline of an upper limit and the (ink) top of the base operator.</summary>
    UpperLimitBaselineRiseMin,

    /// <summary>Minimum gap between the (ink) top of the lower limit and the (ink) bottom of the base operator.</summary>
    LowerLimitGapMin,

    /// <summary>Minimum distance between the baseline of the lower limit and the (ink) bottom of the base operator.</summary>
    LowerLimitBaselineDropMin,

    /// <summary>Standard shift up applied to the top element of a stack.</summary>
    StackTopShiftUp,

    /// <summary>Standard shift up applied to the top element of a stack in display style.</summary>
    StackTopDisplayStyleShiftUp,

    /// <summary>Standard shift down applied to the bottom element of a stack.</summary>
    StackBottomShiftDown,

    /// <summary>Standard shift down applied to the bottom element of a stack in display style.</summary>
    StackBottomDisplayStyleShiftDown,

    /// <summary>Minimum gap between the (ink) bottom of the top element of a stack and the (ink) top of the bottom element.</summary>
    StackGapMin,

    /// <summary>Minimum gap between the (ink) bottom of the top element of a stack and the (ink) top of the bottom element in display style.</summary>
    StackDisplayStyleGapMin,

    /// <summary>Standard shift up applied to the top element of the stretch stack.</summary>
    StretchStackTopShiftUp,

    /// <summary>Standard shift down applied to the bottom element of the stretch stack.</summary>
    StretchStackBottomShiftDown,

    /// <summary>Minimum gap between the ink of the stretched element and the ink bottom of the element above.</summary>
    StretchStackGapAboveMin,

    /// <summary>Minimum gap between the ink of the stretched element and the ink top of the element below.</summary>
    StretchStackGapBelowMin,

    /// <summary>Standard shift up applied to the numerator.</summary>
    FractionNumeratorShiftUp,

    /// <summary>Standard shift up applied to the numerator in display style.</summary>
    FractionNumeratorDisplayStyleShiftUp,

    /// <summary>Standard shift down applied to the denominator.</summary>
    FractionDenominatorShiftDown,

    /// <summary>Standard shift down applied to the denominator in display style.</summary>
    FractionDenominatorDisplayStyleShiftDown,

    /// <summary>Minimum tolerated gap between the (ink) bottom of the numerator and the ink of the fraction bar.</summary>
    FractionNumeratorGapMin,

    /// <summary>Minimum tolerated gap between the (ink) bottom of the numerator and the ink of the fraction bar in display style.</summary>
    FractionNumDisplayStyleGapMin,

    /// <summary>Thickness of the fraction bar.</summary>
    FractionRuleThickness,

    /// <summary>Minimum tolerated gap between the (ink) top of the denominator and the ink of the fraction bar.</summary>
    FractionDenominatorGapMin,

    /// <summary>Minimum tolerated gap between the (ink) top of the denominator and the ink of the fraction bar in display style.</summary>
    FractionDenomDisplayStyleGapMin,

    /// <summary>Horizontal distance between the top and bottom elements of a skewed fraction.</summary>
    SkewedFractionHorizontalGap,

    /// <summary>Vertical distance between the ink of the top and bottom elements of a skewed fraction.</summary>
    SkewedFractionVerticalGap,

    /// <summary>Distance between the overbar and the (ink) top of the base.</summary>
    OverbarVerticalGap,

    /// <summary>Thickness of the overbar.</summary>
    OverbarRuleThickness,

    /// <summary>Extra white space reserved above the overbar.</summary>
    OverbarExtraAscender,

    /// <summary>Distance between the underbar and the (ink) bottom of the base.</summary>
    UnderbarVerticalGap,

    /// <summary>Thickness of the underbar.</summary>
    UnderbarRuleThickness,

    /// <summary>Extra white space reserved below the underbar.</summary>
    UnderbarExtraDescender,

    /// <summary>Space between the (ink) top of the expression and the bar over it.</summary>
    RadicalVerticalGap,

    /// <summary>Space between the (ink) top of the expression and the bar over it, in display style.</summary>
    RadicalDisplayStyleVerticalGap,

    /// <summary>Thickness of the radical rule.</summary>
    RadicalRuleThickness,

    /// <summary>Extra white space reserved above the radical.</summary>
    RadicalExtraAscender,

    /// <summary>Extra horizontal kern before the degree of a radical.</summary>
    RadicalKernBeforeDegree,

    /// <summary>Negative kern after the degree of a radical.</summary>
    RadicalKernAfterDegree,

    /// <summary>Height of the bottom of the radical degree, as a percentage of the height of the radical sign.</summary>
    RadicalDegreeBottomRaisePercent,
}

/// <summary>The corners of a glyph that math kerning applies to.</summary>
internal enum MathKernCorner
{
    /// <summary>The top right corner (superscripts).</summary>
    TopRight,

    /// <summary>The top left corner (pre-superscripts).</summary>
    TopLeft,

    /// <summary>The bottom right corner (subscripts).</summary>
    BottomRight,

    /// <summary>The bottom left corner (pre-subscripts).</summary>
    BottomLeft,
}

/// <summary>A math value record: a value in font units and its device or variation-index table.</summary>
/// <param name="Value">The value in font units.</param>
/// <param name="Device">The device or variation-index table.</param>
internal readonly record struct MathValue(short Value, DeviceTable Device);

/// <summary>A size variant of a glyph: the variant and its advance in the direction of stretching.</summary>
/// <param name="Glyph">The variant glyph.</param>
/// <param name="AdvanceMeasurement">The advance in font units, in the direction of the construction.</param>
internal readonly record struct MathGlyphVariant(ushort Glyph, ushort AdvanceMeasurement);

/// <summary>A part of a glyph assembly.</summary>
/// <param name="Glyph">The glyph of the part.</param>
/// <param name="StartConnectorLength">The length of the connector at the start, in font units.</param>
/// <param name="EndConnectorLength">The length of the connector at the end, in font units.</param>
/// <param name="FullAdvance">The full advance of the part, in font units.</param>
/// <param name="Flags">The part flags; bit 0 marks an extender.</param>
internal readonly record struct MathGlyphPart(ushort Glyph, ushort StartConnectorLength, ushort EndConnectorLength, ushort FullAdvance, ushort Flags)
{
    /// <summary>Gets a value indicating whether the part may be repeated (<c>fExtender</c>).</summary>
    public bool IsExtender => (Flags & 1) != 0;
}

/// <summary>The math kerning of one corner of a glyph: kern values between correction heights.</summary>
internal readonly struct MathKern
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _position;

    /// <summary>Initializes the kern table view.</summary>
    /// <param name="data">The table data.</param>
    /// <param name="position">The position of the <c>MathKern</c> table.</param>
    /// <param name="heightCount">The number of correction heights.</param>
    public MathKern(ReadOnlyMemory<byte> data, int position, int heightCount)
    {
        _data = data;
        _position = position;
        HeightCount = heightCount;
    }

    /// <summary>Gets the number of correction heights; there is one more kern value.</summary>
    public int HeightCount { get; }

    /// <summary>Gets a correction height.</summary>
    /// <param name="index">The index, below <see cref="HeightCount"/>.</param>
    /// <returns>The height.</returns>
    public MathValue GetCorrectionHeight(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, HeightCount);
        return MathTable.ReadValue(_data, _position, _position + 2 + (index * 4L));
    }

    /// <summary>Gets a kern value.</summary>
    /// <param name="index">The index, at most <see cref="HeightCount"/>.</param>
    /// <returns>The kern value.</returns>
    public MathValue GetKernValue(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, HeightCount);
        return MathTable.ReadValue(_data, _position, _position + 2 + ((HeightCount + index) * 4L));
    }

    /// <summary>Gets the kern value that applies at a height: the value of the interval between correction heights that holds it.</summary>
    /// <param name="height">The height in font units.</param>
    /// <returns>The kern value in font units, without device adjustment.</returns>
    public int GetKernAt(int height)
    {
        int index = 0;
        while (index < HeightCount && height >= GetCorrectionHeight(index).Value)
        {
            index++;
        }

        return GetKernValue(index).Value;
    }
}

/// <summary>An assembly of parts that builds a glyph of any size, with the italics correction of the assembled glyph.</summary>
internal readonly struct MathGlyphAssembly
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _position;

    /// <summary>Initializes the assembly view.</summary>
    /// <param name="data">The table data.</param>
    /// <param name="position">The position of the <c>GlyphAssembly</c> table.</param>
    public MathGlyphAssembly(ReadOnlyMemory<byte> data, int position)
    {
        _data = data;
        _position = position;
        PartCount = LayoutData.U16(data.Span, position + 4);
    }

    /// <summary>Gets the italics correction of the assembled glyph.</summary>
    public MathValue ItalicsCorrection => MathTable.ReadValue(_data, _position, _position);

    /// <summary>Gets the number of parts.</summary>
    public int PartCount { get; }

    /// <summary>Gets a part, from bottom to top (vertical) or left to right (horizontal).</summary>
    /// <param name="index">The index.</param>
    /// <returns>The part.</returns>
    public MathGlyphPart GetPart(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, PartCount);
        ReadOnlySpan<byte> data = _data.Span;
        long part = _position + 6 + (index * 10L);
        return new MathGlyphPart(LayoutData.U16(data, part), LayoutData.U16(data, part + 2), LayoutData.U16(data, part + 4), LayoutData.U16(data, part + 6), LayoutData.U16(data, part + 8));
    }
}

/// <summary>The construction of a stretchy glyph: its size variants, smallest first, and an optional assembly.</summary>
internal readonly struct MathGlyphConstruction
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _position;

    /// <summary>Initializes the construction view.</summary>
    /// <param name="data">The table data.</param>
    /// <param name="position">The position of the <c>MathGlyphConstruction</c> table.</param>
    /// <param name="hasAssembly">Whether the construction has a valid assembly.</param>
    public MathGlyphConstruction(ReadOnlyMemory<byte> data, int position, bool hasAssembly)
    {
        _data = data;
        _position = position;
        VariantCount = LayoutData.U16(data.Span, position + 2);
        HasAssembly = hasAssembly;
    }

    /// <summary>Gets the number of size variants.</summary>
    public int VariantCount { get; }

    /// <summary>Gets a value indicating whether the construction has an assembly.</summary>
    public bool HasAssembly { get; }

    /// <summary>Gets the assembly; check <see cref="HasAssembly"/> first.</summary>
    public MathGlyphAssembly Assembly => HasAssembly ? new MathGlyphAssembly(_data, (int)LayoutData.Offset16(_data.Span, _position, _position)) : default;

    /// <summary>Gets a size variant.</summary>
    /// <param name="index">The index, from the smallest variant.</param>
    /// <returns>The variant.</returns>
    public MathGlyphVariant GetVariant(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, VariantCount);
        ReadOnlySpan<byte> data = _data.Span;
        long record = _position + 4 + (index * 4L);
        return new MathGlyphVariant(LayoutData.U16(data, record), LayoutData.U16(data, record + 2));
    }
}

/// <summary>
/// The mathematical typesetting table <c>MATH</c> (OpenType 1.9.1; chapter 12 FR-LYT-021): constants, glyph information (italics
/// correction, top-accent attachment, extended shapes, math kerning) and variants (size variants and glyph assemblies). It is
/// parsed and validated as a whole when loaded; values are read on demand. The math layout of chapter 19 consumes it.
/// </summary>
/// <remarks>
/// A fault disables only the structure that holds it, with PS1202: constants outside the table read as 0 (<see cref="HasConstants"/>
/// is false), a construction outside the table is skipped while the others stay, a faulty device table reads as none.
/// </remarks>
internal sealed class MathTable
{
    /// <summary>The tag <c>MATH</c>.</summary>
    public const uint Tag = 0x4D415448;

    /// <summary>The number of constants of the <c>MathConstants</c> table.</summary>
    public const int ConstantCount = (int)MathConstant.RadicalDegreeBottomRaisePercent + 1;

    /// <summary>The size of the <c>MathConstants</c> table: 4 <c>int16</c>/<c>UFWORD</c>, 51 math value records and 1 <c>int16</c>.</summary>
    public const int ConstantsLength = (4 * 2) + (51 * 4) + 2;

    private readonly LayoutContext _context;
    private readonly long _constants;
    private readonly CoverageTable? _italicsCoverage;
    private readonly long _italics;
    private readonly int _italicsCount;
    private readonly CoverageTable? _accentCoverage;
    private readonly long _accents;
    private readonly int _accentCount;
    private readonly CoverageTable? _kernCoverage;
    private readonly long _kerns;
    private readonly int _kernCount;
    private readonly long _variants;
    private readonly CoverageTable? _verticalCoverage;
    private readonly int[] _verticalConstructions;
    private readonly CoverageTable? _horizontalCoverage;
    private readonly int[] _horizontalConstructions;
    private readonly bool[] _verticalAssemblies;
    private readonly bool[] _horizontalAssemblies;

    private MathTable(LayoutContext context)
    {
        _context = context;
        ReadOnlySpan<byte> data = context.Span;
        MajorVersion = LayoutData.U16(data, 0);
        MinorVersion = LayoutData.U16(data, 2);
        _constants = CheckConstants(context, LayoutData.Offset16(data, 0, 4));

        long glyphInfo = LayoutData.Offset16(data, 0, 6);
        if (glyphInfo != LayoutData.None && !LayoutData.Fits(data, glyphInfo, 8))
        {
            context.Fault(glyphInfo, "MathGlyphInfo", "The glyph information lies outside the table; it is ignored.");
            glyphInfo = LayoutData.None;
        }

        if (glyphInfo != LayoutData.None)
        {
            (_italicsCoverage, _italics, _italicsCount) = ParseValueList(context, LayoutData.Offset16(data, glyphInfo, glyphInfo), "MathGlyphInfo/MathItalicsCorrectionInfo");
            (_accentCoverage, _accents, _accentCount) = ParseValueList(context, LayoutData.Offset16(data, glyphInfo, glyphInfo + 2), "MathGlyphInfo/MathTopAccentAttachment");
            long extended = LayoutData.Offset16(data, glyphInfo, glyphInfo + 4);
            ExtendedShapes = extended == LayoutData.None ? null : CoverageTable.Parse(context, extended, "MathGlyphInfo/ExtendedShapeCoverage");
            (_kernCoverage, _kerns, _kernCount) = ParseKernInfo(context, LayoutData.Offset16(data, glyphInfo, glyphInfo + 6));
        }
        else
        {
            (_italics, _accents, _kerns) = (LayoutData.None, LayoutData.None, LayoutData.None);
        }

        _variants = LayoutData.Offset16(data, 0, 8);
        _verticalConstructions = [];
        _horizontalConstructions = [];
        _verticalAssemblies = [];
        _horizontalAssemblies = [];
        if (_variants != LayoutData.None && !LayoutData.Fits(data, _variants, 10))
        {
            context.Fault(_variants, "MathVariants", "The variants lie outside the table; they are ignored.");
            _variants = LayoutData.None;
        }

        if (_variants != LayoutData.None)
        {
            MinConnectorOverlap = LayoutData.U16(data, _variants);
            int verticalCount = LayoutData.U16(data, _variants + 6);
            int horizontalCount = LayoutData.U16(data, _variants + 8);
            if (!LayoutData.Fits(data, _variants + 10, (verticalCount + (long)horizontalCount) * 2))
            {
                context.Fault(_variants, "MathVariants", "The construction offsets are truncated; the variants are ignored.");
                _variants = LayoutData.None;
            }
            else
            {
                (_verticalCoverage, _verticalConstructions, _verticalAssemblies) = ParseConstructions(context, _variants, LayoutData.Offset16(data, _variants, _variants + 2), _variants + 10, verticalCount, "MathVariants/Vertical");
                (_horizontalCoverage, _horizontalConstructions, _horizontalAssemblies) = ParseConstructions(context, _variants, LayoutData.Offset16(data, _variants, _variants + 4), _variants + 10 + (verticalCount * 2L), horizontalCount, "MathVariants/Horizontal");
            }
        }
    }

    /// <summary>Gets the major version, 1.</summary>
    public int MajorVersion { get; }

    /// <summary>Gets the minor version.</summary>
    public int MinorVersion { get; }

    /// <summary>Gets a value indicating whether the constants are present and valid.</summary>
    public bool HasConstants => _constants != LayoutData.None;

    /// <summary>Gets the glyphs that are extended shapes (for superscript placement), or <see langword="null"/> when there are none.</summary>
    public CoverageTable? ExtendedShapes { get; }

    /// <summary>Gets the minimum overlap of connecting glyphs in an assembly, in font units.</summary>
    public int MinConnectorOverlap { get; }

    /// <summary>Loads the <c>MATH</c> table of a face.</summary>
    /// <param name="directory">The table directory of the face.</param>
    /// <param name="reporter">The reporter for PS1202.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202 reported).</returns>
    public static MathTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        var context = LayoutContext.ForTable(directory, Tag, reporter);
        return context is null ? null : Parse(context);
    }

    /// <summary>Parses a <c>MATH</c> table from its bytes.</summary>
    /// <param name="data">The table.</param>
    /// <param name="reporter">The reporter for PS1202.</param>
    /// <param name="partName">The name of the font file for diagnostics.</param>
    /// <param name="tableOffset">The offset of the table in the file, for diagnostics.</param>
    /// <param name="structure">The name of the table in diagnostics.</param>
    /// <returns>The table, or <see langword="null"/> when it is unusable (PS1202 reported).</returns>
    public static MathTable? Parse(ReadOnlyMemory<byte> data, DiagnosticsReporter reporter, string? partName = null, long tableOffset = 0, string structure = "MATH")
    {
        return Parse(new LayoutContext(data, reporter, partName, tableOffset, structure));
    }

    /// <summary>Parses a <c>MATH</c> table.</summary>
    /// <param name="context">The table data and diagnostics.</param>
    /// <returns>The table, or <see langword="null"/> when it is unusable (PS1202 reported).</returns>
    public static MathTable? Parse(LayoutContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, 0, 10))
        {
            context.Fault(0, string.Empty, "The table is shorter than its header; it is ignored.");
            return null;
        }

        int major = LayoutData.U16(data, 0);
        if (major != 1)
        {
            context.Fault(0, string.Empty, "The major version " + major.ToString(CultureInfo.InvariantCulture) + " is not supported; the table is ignored.");
            return null;
        }

        return new MathTable(context);
    }

    /// <summary>Gets the value of a constant in font units (or percent).</summary>
    /// <param name="constant">The constant.</param>
    /// <returns>The value; 0 when the constants are absent.</returns>
    public int GetConstant(MathConstant constant)
    {
        if (!HasConstants || constant is < MathConstant.ScriptPercentScaleDown or > MathConstant.RadicalDegreeBottomRaisePercent)
        {
            return 0;
        }

        ReadOnlySpan<byte> data = _context.Span;
        return constant switch
        {
            MathConstant.ScriptPercentScaleDown or MathConstant.ScriptScriptPercentScaleDown => LayoutData.S16(data, _constants + ((int)constant * 2)),
            MathConstant.DelimitedSubFormulaMinHeight or MathConstant.DisplayOperatorMinHeight => LayoutData.U16(data, _constants + ((int)constant * 2)),
            MathConstant.RadicalDegreeBottomRaisePercent => LayoutData.S16(data, _constants + ConstantsLength - 2),
            _ => LayoutData.S16(data, RecordPosition(constant)),
        };
    }

    /// <summary>Gets the device or variation-index table of a constant that is a math value record.</summary>
    /// <param name="constant">The constant.</param>
    /// <returns>The table; <see cref="DeviceTableKind.None"/> for the plain constants and when absent.</returns>
    public DeviceTable GetConstantDevice(MathConstant constant)
    {
        if (!HasConstants || constant is < MathConstant.MathLeading or > MathConstant.RadicalKernAfterDegree)
        {
            return default;
        }

        return ReadValue(_context.Data, _constants, RecordPosition(constant)).Device;
    }

    /// <summary>Gets the italics correction of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="value">The correction.</param>
    /// <returns><see langword="true"/> when the glyph has one.</returns>
    public bool TryGetItalicsCorrection(ushort glyph, out MathValue value)
    {
        return TryGetListValue(_italicsCoverage, _italics, _italicsCount, glyph, out value);
    }

    /// <summary>Gets the top-accent attachment of a glyph (the horizontal position to center accents on).</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="value">The attachment.</param>
    /// <returns><see langword="true"/> when the glyph has one.</returns>
    public bool TryGetTopAccentAttachment(ushort glyph, out MathValue value)
    {
        return TryGetListValue(_accentCoverage, _accents, _accentCount, glyph, out value);
    }

    /// <summary>Tells whether a glyph is an extended shape.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool IsExtendedShape(ushort glyph)
    {
        return ExtendedShapes?.Contains(glyph) ?? false;
    }

    /// <summary>Gets the math kerning of a corner of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="corner">The corner.</param>
    /// <param name="kern">The kerning.</param>
    /// <returns><see langword="true"/> when the glyph has kerning at that corner.</returns>
    public bool TryGetKern(ushort glyph, MathKernCorner corner, out MathKern kern)
    {
        kern = default;
        int index = _kernCoverage?.IndexOf(glyph) ?? -1;
        if (index < 0 || index >= _kernCount || corner is < MathKernCorner.TopRight or > MathKernCorner.BottomLeft)
        {
            return false;
        }

        ReadOnlySpan<byte> data = _context.Span;
        long table = LayoutData.Offset16(data, _kerns, _kerns + 4 + (index * 8L) + ((int)corner * 2));
        if (table == LayoutData.None)
        {
            return false;
        }

        kern = new MathKern(_context.Data, (int)table, LayoutData.U16(data, table));
        return true;
    }

    /// <summary>Gets the vertical construction (size variants and assembly) of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="construction">The construction.</param>
    /// <returns><see langword="true"/> when the glyph has one.</returns>
    public bool TryGetVerticalConstruction(ushort glyph, out MathGlyphConstruction construction)
    {
        return TryGetConstruction(_verticalCoverage, _verticalConstructions, _verticalAssemblies, glyph, out construction);
    }

    /// <summary>Gets the horizontal construction (size variants and assembly) of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="construction">The construction.</param>
    /// <returns><see langword="true"/> when the glyph has one.</returns>
    public bool TryGetHorizontalConstruction(ushort glyph, out MathGlyphConstruction construction)
    {
        return TryGetConstruction(_horizontalCoverage, _horizontalConstructions, _horizontalAssemblies, glyph, out construction);
    }

    /// <summary>Reads a math value record.</summary>
    /// <param name="table">The table data.</param>
    /// <param name="parent">The structure the device offset counts from.</param>
    /// <param name="position">The position of the record.</param>
    /// <returns>The value.</returns>
    internal static MathValue ReadValue(ReadOnlyMemory<byte> table, long parent, long position)
    {
        ReadOnlySpan<byte> data = table.Span;
        return new MathValue(LayoutData.S16(data, position), DeviceTable.Read(table, LayoutData.Offset16(data, parent, position + 2)));
    }

    private long RecordPosition(MathConstant constant)
    {
        return _constants + 8 + (((int)constant - (int)MathConstant.MathLeading) * 4L);
    }

    private static void CheckValueDevice(LayoutContext context, long parent, long position, string path)
    {
        string? fault = DeviceTable.Validate(context.Span, LayoutData.Offset16(context.Span, parent, position + 2));
        if (fault is not null)
        {
            context.Fault(position, path, fault);
        }
    }

    private static long CheckConstants(LayoutContext context, long position)
    {
        const string Path = "MathConstants";
        if (position == LayoutData.None)
        {
            return LayoutData.None;
        }

        if (!LayoutData.Fits(context.Span, position, ConstantsLength))
        {
            context.Fault(position, Path, "The constants lie outside the table or are truncated; they read as 0.");
            return LayoutData.None;
        }

        for (int i = 0; i < 51; i++)
        {
            CheckValueDevice(context, position, position + 8 + (i * 4L), Path);
        }

        return position;
    }

    private static (CoverageTable? Coverage, long Position, int Count) ParseValueList(LayoutContext context, long position, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        if (position == LayoutData.None)
        {
            return (null, LayoutData.None, 0);
        }

        if (!LayoutData.Fits(data, position, 4) || !LayoutData.Fits(data, position + 4, LayoutData.U16(data, position + 2) * 4L))
        {
            context.Fault(position, path, "The value list lies outside the table or is truncated; it is ignored.");
            return (null, LayoutData.None, 0);
        }

        int count = LayoutData.U16(data, position + 2);
        var coverage = CoverageTable.Parse(context, LayoutData.Offset16(data, position, position), path);
        if (coverage is null || !context.Charge(count, position, path))
        {
            return (null, LayoutData.None, 0);
        }

        for (int i = 0; i < count; i++)
        {
            CheckValueDevice(context, position, position + 4 + (i * 4L), path);
        }

        return (coverage, position, count);
    }

    private static (CoverageTable? Coverage, long Position, int Count) ParseKernInfo(LayoutContext context, long position)
    {
        const string Path = "MathGlyphInfo/MathKernInfo";
        ReadOnlySpan<byte> data = context.Span;
        if (position == LayoutData.None)
        {
            return (null, LayoutData.None, 0);
        }

        if (!LayoutData.Fits(data, position, 4) || !LayoutData.Fits(data, position + 4, LayoutData.U16(data, position + 2) * 8L))
        {
            context.Fault(position, Path, "The math kerning lies outside the table or is truncated; it is ignored.");
            return (null, LayoutData.None, 0);
        }

        int count = LayoutData.U16(data, position + 2);
        var coverage = CoverageTable.Parse(context, LayoutData.Offset16(data, position, position), Path);
        if (coverage is null || !context.Charge(count * 4L, position, Path))
        {
            return (null, LayoutData.None, 0);
        }

        for (int i = 0; i < count * 4; i++)
        {
            long kern = LayoutData.Offset16(data, position, position + 4 + (i * 2L));
            if (kern == LayoutData.None)
            {
                continue;
            }

            string kernPath = Path + "/" + LayoutData.Indexed("MathKern", i);
            if (!LayoutData.Fits(data, kern, 2) || !LayoutData.Fits(data, kern + 2, ((LayoutData.U16(data, kern) * 2L) + 1) * 4))
            {
                context.Fault(kern, kernPath, "A math kern table lies outside the table or is truncated; the math kerning is ignored.");
                return (null, LayoutData.None, 0);
            }

            int values = (LayoutData.U16(data, kern) * 2) + 1;
            if (!context.Charge(values, kern, kernPath))
            {
                return (null, LayoutData.None, 0);
            }

            for (int k = 0; k < values; k++)
            {
                CheckValueDevice(context, kern, kern + 2 + (k * 4L), kernPath);
            }
        }

        return (coverage, position, count);
    }

    private static (CoverageTable? Coverage, int[] Constructions, bool[] Assemblies) ParseConstructions(LayoutContext context, long variants, long coveragePosition, long offsets, int count, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        if (count == 0)
        {
            return (null, [], []);
        }

        var coverage = CoverageTable.Parse(context, coveragePosition, path);
        if (coverage is null || !context.Charge(count, offsets, path))
        {
            return (null, [], []);
        }

        int[] constructions = new int[count];
        bool[] assemblies = new bool[count];
        for (int i = 0; i < count; i++)
        {
            string constructionPath = path + "/" + LayoutData.Indexed("Construction", i);
            long construction = LayoutData.Offset16(data, variants, offsets + (i * 2L));
            int variantCount = LayoutData.U16(data, construction + 2);
            if (construction == LayoutData.None || !LayoutData.Fits(data, construction, 4) || !LayoutData.Fits(data, construction + 4, variantCount * 4L))
            {
                context.Fault(construction, constructionPath, "The glyph construction is missing, lies outside the table or is truncated; the glyph has no variants.");
                constructions[i] = (int)LayoutData.None;
                continue;
            }

            if (!context.Charge(variantCount, construction, constructionPath))
            {
                constructions[i] = (int)LayoutData.None;
                continue;
            }

            constructions[i] = (int)construction;
            assemblies[i] = CheckAssembly(context, LayoutData.Offset16(data, construction, construction), constructionPath);
        }

        return (coverage, constructions, assemblies);
    }

    private static bool CheckAssembly(LayoutContext context, long position, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        if (position == LayoutData.None)
        {
            return false;
        }

        string where = path + "/GlyphAssembly";
        if (!LayoutData.Fits(data, position, 6) || !LayoutData.Fits(data, position + 6, LayoutData.U16(data, position + 4) * 10L))
        {
            context.Fault(position, where, "The glyph assembly lies outside the table or is truncated; it is ignored.");
            return false;
        }

        CheckValueDevice(context, position, position, where);
        return context.Charge(LayoutData.U16(data, position + 4), position, where);
    }

    private bool TryGetListValue(CoverageTable? coverage, long list, int count, ushort glyph, out MathValue value)
    {
        int index = coverage?.IndexOf(glyph) ?? -1;
        if (index < 0 || index >= count)
        {
            value = default;
            return false;
        }

        value = ReadValue(_context.Data, list, list + 4 + (index * 4L));
        return true;
    }

    private bool TryGetConstruction(CoverageTable? coverage, int[] constructions, bool[] assemblies, ushort glyph, out MathGlyphConstruction construction)
    {
        int index = coverage?.IndexOf(glyph) ?? -1;
        if (index < 0 || index >= constructions.Length || constructions[index] < 0)
        {
            construction = default;
            return false;
        }

        construction = new MathGlyphConstruction(_context.Data, constructions[index], assemblies[index]);
        return true;
    }
}
