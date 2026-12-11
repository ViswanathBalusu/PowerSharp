// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Primitives.Values;

// The attribute codecs of the DrawingML complex types CT_Point2D, CT_PositiveSize2D, CT_RelativeRect and CT_Ratio
// (FR-CORE-287, SR-CORE-043 to SR-CORE-045). Each parser takes the text of every attribute of the type, an empty span for
// an attribute that is not present, and combines the results of the simple-type codecs: the status is the most severe
// one (spec 04 section 6.3, rule 4), and the diagnostic code is the one of the component that decided it.
//
// Each formatter writes the text of every attribute into its own destination, all or nothing, so that a writer can
// pass the pieces to an XML writer without building a string.
public static partial class OoxmlValues
{
    private const int ComplexAttributeBufferLength = UnitText.MaxLength;

    /// <summary>
    /// Parses a <c>CT_Point2D</c>: the attributes <c>x</c> and <c>y</c>, both required, each an <c>ST_Coordinate</c>
    /// (FR-CORE-287). The full range of <c>ST_Coordinate</c> is accepted and an out-of-range value is clamped (SR-CORE-045).
    /// </summary>
    /// <param name="x">The text of the <c>x</c> attribute, empty when it is missing.</param>
    /// <param name="y">The text of the <c>y</c> attribute, empty when it is missing.</param>
    /// <param name="strictness">Passed to <see cref="ParseCoordinate"/> for both attributes.</param>
    /// <returns>
    /// The point with the most severe status of the two attributes and its diagnostic code. <see cref="ValueParseStatus.Empty"/>
    /// when both attributes are empty (the caller reports PS0410 for the missing required attributes);
    /// <see cref="ValueParseStatus.Invalid"/> when one attribute is invalid or only one is empty (PS0410 or the code of the
    /// invalid attribute), with a <c>default</c> value.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="strictness"/> is not a defined member.</exception>
    public static ValueParseResult<Point2D> ParsePoint2D(ReadOnlySpan<char> x, ReadOnlySpan<char> y, ParseStrictness strictness)
    {
        ValueParseResult<Length> first = ParseCoordinate(x, CoordinateType.Coordinate, strictness);
        ValueParseResult<Length> second = ParseCoordinate(y, CoordinateType.Coordinate, strictness);
        var status = default(AttributeStatus);
        status.Add(first.Status, first.DiagnosticCode);
        status.Add(second.Status, second.DiagnosticCode);
        return status.ResolveRequired(new Point2D(first.Value, second.Value));
    }

    /// <summary>
    /// Parses a <c>CT_PositiveSize2D</c>: the attributes <c>cx</c> and <c>cy</c>, both required, each an
    /// <c>ST_PositiveCoordinate</c> (FR-CORE-287). A negative extent is clamped to zero with <see cref="ValueParseStatus.Clamped"/>
    /// and PS0411 (SR-CORE-045).
    /// </summary>
    /// <param name="cx">The text of the <c>cx</c> attribute, empty when it is missing.</param>
    /// <param name="cy">The text of the <c>cy</c> attribute, empty when it is missing.</param>
    /// <param name="strictness">Passed to <see cref="ParseCoordinate"/> for both attributes.</param>
    /// <returns>The size, combined as described for <see cref="ParsePoint2D"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="strictness"/> is not a defined member.</exception>
    public static ValueParseResult<Size2D> ParsePositiveSize2D(ReadOnlySpan<char> cx, ReadOnlySpan<char> cy, ParseStrictness strictness)
    {
        ValueParseResult<Length> first = ParseCoordinate(cx, CoordinateType.PositiveCoordinate, strictness);
        ValueParseResult<Length> second = ParseCoordinate(cy, CoordinateType.PositiveCoordinate, strictness);
        var status = default(AttributeStatus);
        status.Add(first.Status, first.DiagnosticCode);
        status.Add(second.Status, second.DiagnosticCode);
        return status.ResolveRequired(new Size2D(first.Value, second.Value));
    }

    /// <summary>
    /// Parses a <c>CT_RelativeRect</c>: the optional attributes <c>l</c>, <c>t</c>, <c>r</c> and <c>b</c>, each an
    /// <c>ST_Percentage</c> that defaults to 0 (FR-CORE-287).
    /// </summary>
    /// <param name="l">The text of the <c>l</c> attribute, empty when it is missing.</param>
    /// <param name="t">The text of the <c>t</c> attribute, empty when it is missing.</param>
    /// <param name="r">The text of the <c>r</c> attribute, empty when it is missing.</param>
    /// <param name="b">The text of the <c>b</c> attribute, empty when it is missing.</param>
    /// <param name="syntax">Passed to <see cref="ParsePercentage"/> for the four attributes (SR-CORE-041).</param>
    /// <returns>
    /// The rectangle, in which a missing or empty attribute is 0 without any diagnostic, so that an element without
    /// attributes is <see cref="RelativeRect.None"/> with <see cref="ValueParseStatus.Ok"/>. The status is the most severe
    /// one of the attributes that are present; <see cref="ValueParseStatus.Invalid"/> (with a <c>default</c> value) when one of them is invalid.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="syntax"/> is not a defined member.</exception>
    public static ValueParseResult<RelativeRect> ParseRelativeRect(ReadOnlySpan<char> l, ReadOnlySpan<char> t, ReadOnlySpan<char> r, ReadOnlySpan<char> b, OoxmlValueSyntax syntax)
    {
        ValueParseResult<Ratio> left = ParsePercentage(l, PercentageType.Percentage, syntax);
        ValueParseResult<Ratio> top = ParsePercentage(t, PercentageType.Percentage, syntax);
        ValueParseResult<Ratio> right = ParsePercentage(r, PercentageType.Percentage, syntax);
        ValueParseResult<Ratio> bottom = ParsePercentage(b, PercentageType.Percentage, syntax);
        var status = default(AttributeStatus);
        status.Add(left.Status, left.DiagnosticCode);
        status.Add(top.Status, top.DiagnosticCode);
        status.Add(right.Status, right.DiagnosticCode);
        status.Add(bottom.Status, bottom.DiagnosticCode);
        return status.ResolveOptional(new RelativeRect(
            left.HasValue ? left.Value : Ratio.Zero,
            top.HasValue ? top.Value : Ratio.Zero,
            right.HasValue ? right.Value : Ratio.Zero,
            bottom.HasValue ? bottom.Value : Ratio.Zero));
    }

    /// <summary>
    /// Parses a <c>CT_Ratio</c>: the attributes <c>n</c> and <c>d</c>, both required <c>xsd:long</c> (FR-CORE-287).
    /// The pair is kept exactly as written (SR-CORE-044): "100/100" stays 100/100, and a zero denominator is kept
    /// (the reader reports it once per part with PS0430; FR-CORE-066).
    /// </summary>
    /// <param name="n">The text of the <c>n</c> attribute, empty when it is missing.</param>
    /// <param name="d">The text of the <c>d</c> attribute, empty when it is missing.</param>
    /// <param name="strictness">Passed to <see cref="ParseInteger"/> for both attributes.</param>
    /// <returns>The pair, combined as described for <see cref="ParsePoint2D"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="strictness"/> is not a defined member.</exception>
    public static ValueParseResult<Rational> ParseRational(ReadOnlySpan<char> n, ReadOnlySpan<char> d, ParseStrictness strictness)
    {
        if (strictness != ParseStrictness.Lenient && strictness != ParseStrictness.Strict)
        {
            throw new ArgumentOutOfRangeException(nameof(strictness), strictness, "The value is not a ParseStrictness member.");
        }

        ValueParseResult<long> numerator = ParseInteger(n, long.MinValue, long.MaxValue, strictness);
        ValueParseResult<long> denominator = ParseInteger(d, long.MinValue, long.MaxValue, strictness);
        var status = default(AttributeStatus);
        status.Add(numerator.Status, numerator.DiagnosticCode);
        status.Add(denominator.Status, denominator.DiagnosticCode);
        return status.ResolveRequired(new Rational(numerator.Value, denominator.Value));
    }

    /// <summary>
    /// Formats the attributes <c>x</c> and <c>y</c> of a <c>CT_Point2D</c> as UTF-16 text: unqualified integers, clamped
    /// to the range of <c>ST_Coordinate</c> (FR-CORE-254, FR-CORE-287).
    /// </summary>
    /// <param name="value">The point.</param>
    /// <param name="xDestination">The span that receives the text of <c>x</c>.</param>
    /// <param name="xWritten">The characters written to <paramref name="xDestination"/>, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="yDestination">The span that receives the text of <c>y</c>.</param>
    /// <param name="yWritten">The characters written to <paramref name="yDestination"/>, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="clamped"><see langword="true"/> when a coordinate was outside the range and was clamped; the writer reports PS0420.</param>
    /// <returns><see langword="true"/> when both texts fit; otherwise nothing is written.</returns>
    public static bool TryFormatPoint2D(Point2D value, Span<char> xDestination, out int xWritten, Span<char> yDestination, out int yWritten, out bool clamped)
    {
        Span<byte> x = stackalloc byte[ComplexAttributeBufferLength];
        Span<byte> y = stackalloc byte[ComplexAttributeBufferLength];
        int xLength = FormatClampedLong(value.X.Emu, Length.MinCoordinate.Emu, Length.MaxCoordinate.Emu, x, out bool xClamped);
        int yLength = FormatClampedLong(value.Y.Emu, Length.MinCoordinate.Emu, Length.MaxCoordinate.Emu, y, out bool yClamped);
        clamped = xClamped || yClamped;
        return TryCopyPair(x.Slice(0, xLength), xDestination, out xWritten, y.Slice(0, yLength), yDestination, out yWritten);
    }

    /// <summary>Formats the attributes <c>x</c> and <c>y</c> of a <c>CT_Point2D</c> as UTF-8 text; see <see cref="TryFormatPoint2D(Point2D, Span{char}, out int, Span{char}, out int, out bool)"/>.</summary>
    /// <param name="value">The point.</param>
    /// <param name="xDestination">The span that receives the text of <c>x</c>.</param>
    /// <param name="xWritten">The bytes written to <paramref name="xDestination"/>, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="yDestination">The span that receives the text of <c>y</c>.</param>
    /// <param name="yWritten">The bytes written to <paramref name="yDestination"/>, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="clamped"><see langword="true"/> when a coordinate was outside the range and was clamped; the writer reports PS0420.</param>
    /// <returns><see langword="true"/> when both texts fit; otherwise nothing is written.</returns>
    public static bool TryFormatPoint2D(Point2D value, Span<byte> xDestination, out int xWritten, Span<byte> yDestination, out int yWritten, out bool clamped)
    {
        Span<byte> x = stackalloc byte[ComplexAttributeBufferLength];
        Span<byte> y = stackalloc byte[ComplexAttributeBufferLength];
        int xLength = FormatClampedLong(value.X.Emu, Length.MinCoordinate.Emu, Length.MaxCoordinate.Emu, x, out bool xClamped);
        int yLength = FormatClampedLong(value.Y.Emu, Length.MinCoordinate.Emu, Length.MaxCoordinate.Emu, y, out bool yClamped);
        clamped = xClamped || yClamped;
        return TryCopyPair(x.Slice(0, xLength), xDestination, out xWritten, y.Slice(0, yLength), yDestination, out yWritten);
    }

    /// <summary>
    /// Formats the attributes <c>cx</c> and <c>cy</c> of a <c>CT_PositiveSize2D</c> as UTF-16 text: unqualified integers,
    /// clamped to the range of <c>ST_PositiveCoordinate</c>, so that a negative extent is written as 0 (FR-CORE-254, FR-CORE-287).
    /// </summary>
    /// <param name="value">The size.</param>
    /// <param name="cxDestination">The span that receives the text of <c>cx</c>.</param>
    /// <param name="cxWritten">The characters written to <paramref name="cxDestination"/>, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="cyDestination">The span that receives the text of <c>cy</c>.</param>
    /// <param name="cyWritten">The characters written to <paramref name="cyDestination"/>, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="clamped"><see langword="true"/> when an extent was outside the range and was clamped; the writer reports PS0420.</param>
    /// <returns><see langword="true"/> when both texts fit; otherwise nothing is written.</returns>
    public static bool TryFormatPositiveSize2D(Size2D value, Span<char> cxDestination, out int cxWritten, Span<char> cyDestination, out int cyWritten, out bool clamped)
    {
        Span<byte> cx = stackalloc byte[ComplexAttributeBufferLength];
        Span<byte> cy = stackalloc byte[ComplexAttributeBufferLength];
        int cxLength = FormatClampedLong(value.Width.Emu, 0, Length.MaxCoordinate.Emu, cx, out bool cxClamped);
        int cyLength = FormatClampedLong(value.Height.Emu, 0, Length.MaxCoordinate.Emu, cy, out bool cyClamped);
        clamped = cxClamped || cyClamped;
        return TryCopyPair(cx.Slice(0, cxLength), cxDestination, out cxWritten, cy.Slice(0, cyLength), cyDestination, out cyWritten);
    }

    /// <summary>Formats the attributes <c>cx</c> and <c>cy</c> of a <c>CT_PositiveSize2D</c> as UTF-8 text; see <see cref="TryFormatPositiveSize2D(Size2D, Span{char}, out int, Span{char}, out int, out bool)"/>.</summary>
    /// <param name="value">The size.</param>
    /// <param name="cxDestination">The span that receives the text of <c>cx</c>.</param>
    /// <param name="cxWritten">The bytes written to <paramref name="cxDestination"/>, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="cyDestination">The span that receives the text of <c>cy</c>.</param>
    /// <param name="cyWritten">The bytes written to <paramref name="cyDestination"/>, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="clamped"><see langword="true"/> when an extent was outside the range and was clamped; the writer reports PS0420.</param>
    /// <returns><see langword="true"/> when both texts fit; otherwise nothing is written.</returns>
    public static bool TryFormatPositiveSize2D(Size2D value, Span<byte> cxDestination, out int cxWritten, Span<byte> cyDestination, out int cyWritten, out bool clamped)
    {
        Span<byte> cx = stackalloc byte[ComplexAttributeBufferLength];
        Span<byte> cy = stackalloc byte[ComplexAttributeBufferLength];
        int cxLength = FormatClampedLong(value.Width.Emu, 0, Length.MaxCoordinate.Emu, cx, out bool cxClamped);
        int cyLength = FormatClampedLong(value.Height.Emu, 0, Length.MaxCoordinate.Emu, cy, out bool cyClamped);
        clamped = cxClamped || cyClamped;
        return TryCopyPair(cx.Slice(0, cxLength), cxDestination, out cxWritten, cy.Slice(0, cyLength), cyDestination, out cyWritten);
    }

    /// <summary>
    /// Formats the attributes <c>n</c> and <c>d</c> of a <c>CT_Ratio</c> as UTF-16 text, exactly as stored: "100/100" is
    /// not reduced and a zero denominator is written as 0 (SR-CORE-044, FR-CORE-287).
    /// </summary>
    /// <param name="value">The pair.</param>
    /// <param name="nDestination">The span that receives the text of <c>n</c>.</param>
    /// <param name="nWritten">The characters written to <paramref name="nDestination"/>, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="dDestination">The span that receives the text of <c>d</c>.</param>
    /// <param name="dWritten">The characters written to <paramref name="dDestination"/>, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when both texts fit; otherwise nothing is written.</returns>
    public static bool TryFormatRational(Rational value, Span<char> nDestination, out int nWritten, Span<char> dDestination, out int dWritten)
    {
        Span<byte> n = stackalloc byte[ComplexAttributeBufferLength];
        Span<byte> d = stackalloc byte[ComplexAttributeBufferLength];
        int nLength = InvariantFormat.FormatInt64(value.Numerator, n);
        int dLength = InvariantFormat.FormatInt64(value.Denominator, d);
        return TryCopyPair(n.Slice(0, nLength), nDestination, out nWritten, d.Slice(0, dLength), dDestination, out dWritten);
    }

    /// <summary>Formats the attributes <c>n</c> and <c>d</c> of a <c>CT_Ratio</c> as UTF-8 text; see <see cref="TryFormatRational(Rational, Span{char}, out int, Span{char}, out int)"/>.</summary>
    /// <param name="value">The pair.</param>
    /// <param name="nDestination">The span that receives the text of <c>n</c>.</param>
    /// <param name="nWritten">The bytes written to <paramref name="nDestination"/>, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="dDestination">The span that receives the text of <c>d</c>.</param>
    /// <param name="dWritten">The bytes written to <paramref name="dDestination"/>, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when both texts fit; otherwise nothing is written.</returns>
    public static bool TryFormatRational(Rational value, Span<byte> nDestination, out int nWritten, Span<byte> dDestination, out int dWritten)
    {
        Span<byte> n = stackalloc byte[ComplexAttributeBufferLength];
        Span<byte> d = stackalloc byte[ComplexAttributeBufferLength];
        int nLength = InvariantFormat.FormatInt64(value.Numerator, n);
        int dLength = InvariantFormat.FormatInt64(value.Denominator, d);
        return TryCopyPair(n.Slice(0, nLength), nDestination, out nWritten, d.Slice(0, dLength), dDestination, out dWritten);
    }

    /// <summary>
    /// Formats the attributes <c>l</c>, <c>t</c>, <c>r</c> and <c>b</c> of a <c>CT_RelativeRect</c> as UTF-16 text, each
    /// as an <c>ST_Percentage</c> of the given syntax: an integer of 1/100,000 units for Transitional, a percent string
    /// with up to three decimals and no trailing zeros for Strict (FR-CORE-274, FR-CORE-287).
    /// </summary>
    /// <remarks>An attribute whose value is 0, the schema default, is omitted: its destination is not written to and its count is zero (SR-CORE-043).</remarks>
    /// <param name="value">The rectangle.</param>
    /// <param name="syntax">The syntax of the package.</param>
    /// <param name="lDestination">The span that receives the text of <c>l</c>.</param>
    /// <param name="lWritten">The characters written to <paramref name="lDestination"/>; zero when the attribute is omitted or the method returns <see langword="false"/>.</param>
    /// <param name="tDestination">The span that receives the text of <c>t</c>.</param>
    /// <param name="tWritten">The characters written to <paramref name="tDestination"/>; zero when the attribute is omitted or the method returns <see langword="false"/>.</param>
    /// <param name="rDestination">The span that receives the text of <c>r</c>.</param>
    /// <param name="rWritten">The characters written to <paramref name="rDestination"/>; zero when the attribute is omitted or the method returns <see langword="false"/>.</param>
    /// <param name="bDestination">The span that receives the text of <c>b</c>.</param>
    /// <param name="bWritten">The characters written to <paramref name="bDestination"/>; zero when the attribute is omitted or the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when every text that is written fit; otherwise nothing is written.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="syntax"/> is not a defined member.</exception>
    public static bool TryFormatRelativeRect(
        RelativeRect value,
        OoxmlValueSyntax syntax,
        Span<char> lDestination,
        out int lWritten,
        Span<char> tDestination,
        out int tWritten,
        Span<char> rDestination,
        out int rWritten,
        Span<char> bDestination,
        out int bWritten)
    {
        Span<byte> l = stackalloc byte[ComplexAttributeBufferLength];
        Span<byte> t = stackalloc byte[ComplexAttributeBufferLength];
        Span<byte> r = stackalloc byte[ComplexAttributeBufferLength];
        Span<byte> b = stackalloc byte[ComplexAttributeBufferLength];
        int lLength = FormatRelativeEdge(value.Left, syntax, l);
        int tLength = FormatRelativeEdge(value.Top, syntax, t);
        int rLength = FormatRelativeEdge(value.Right, syntax, r);
        int bLength = FormatRelativeEdge(value.Bottom, syntax, b);
        if (lLength > lDestination.Length || tLength > tDestination.Length || rLength > rDestination.Length || bLength > bDestination.Length)
        {
            lWritten = 0;
            tWritten = 0;
            rWritten = 0;
            bWritten = 0;
            return false;
        }

        InvariantFormat.TryCopyAscii(l.Slice(0, lLength), lDestination, out lWritten);
        InvariantFormat.TryCopyAscii(t.Slice(0, tLength), tDestination, out tWritten);
        InvariantFormat.TryCopyAscii(r.Slice(0, rLength), rDestination, out rWritten);
        InvariantFormat.TryCopyAscii(b.Slice(0, bLength), bDestination, out bWritten);
        return true;
    }

    /// <summary>Formats the attributes of a <c>CT_RelativeRect</c> as UTF-8 text; see <see cref="TryFormatRelativeRect(RelativeRect, OoxmlValueSyntax, Span{char}, out int, Span{char}, out int, Span{char}, out int, Span{char}, out int)"/>.</summary>
    /// <remarks>An attribute whose value is 0, the schema default, is omitted: its destination is not written to and its count is zero (SR-CORE-043).</remarks>
    /// <param name="value">The rectangle.</param>
    /// <param name="syntax">The syntax of the package.</param>
    /// <param name="lDestination">The span that receives the text of <c>l</c>.</param>
    /// <param name="lWritten">The bytes written to <paramref name="lDestination"/>; zero when the attribute is omitted or the method returns <see langword="false"/>.</param>
    /// <param name="tDestination">The span that receives the text of <c>t</c>.</param>
    /// <param name="tWritten">The bytes written to <paramref name="tDestination"/>; zero when the attribute is omitted or the method returns <see langword="false"/>.</param>
    /// <param name="rDestination">The span that receives the text of <c>r</c>.</param>
    /// <param name="rWritten">The bytes written to <paramref name="rDestination"/>; zero when the attribute is omitted or the method returns <see langword="false"/>.</param>
    /// <param name="bDestination">The span that receives the text of <c>b</c>.</param>
    /// <param name="bWritten">The bytes written to <paramref name="bDestination"/>; zero when the attribute is omitted or the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when every text that is written fit; otherwise nothing is written.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="syntax"/> is not a defined member.</exception>
    public static bool TryFormatRelativeRect(
        RelativeRect value,
        OoxmlValueSyntax syntax,
        Span<byte> lDestination,
        out int lWritten,
        Span<byte> tDestination,
        out int tWritten,
        Span<byte> rDestination,
        out int rWritten,
        Span<byte> bDestination,
        out int bWritten)
    {
        Span<byte> l = stackalloc byte[ComplexAttributeBufferLength];
        Span<byte> t = stackalloc byte[ComplexAttributeBufferLength];
        Span<byte> r = stackalloc byte[ComplexAttributeBufferLength];
        Span<byte> b = stackalloc byte[ComplexAttributeBufferLength];
        int lLength = FormatRelativeEdge(value.Left, syntax, l);
        int tLength = FormatRelativeEdge(value.Top, syntax, t);
        int rLength = FormatRelativeEdge(value.Right, syntax, r);
        int bLength = FormatRelativeEdge(value.Bottom, syntax, b);
        if (lLength > lDestination.Length || tLength > tDestination.Length || rLength > rDestination.Length || bLength > bDestination.Length)
        {
            lWritten = 0;
            tWritten = 0;
            rWritten = 0;
            bWritten = 0;
            return false;
        }

        InvariantFormat.TryCopyAscii(l.Slice(0, lLength), lDestination, out lWritten);
        InvariantFormat.TryCopyAscii(t.Slice(0, tLength), tDestination, out tWritten);
        InvariantFormat.TryCopyAscii(r.Slice(0, rLength), rDestination, out rWritten);
        InvariantFormat.TryCopyAscii(b.Slice(0, bLength), bDestination, out bWritten);
        return true;
    }

    private static int FormatClampedLong(long value, long min, long max, Span<byte> buffer, out bool clamped)
    {
        clamped = value < min || value > max;
        return InvariantFormat.FormatInt64(value < min ? min : value > max ? max : value, buffer);
    }

    // The text of one edge, or 0 characters for the default value 0 that writers omit (SR-CORE-043).
    private static int FormatRelativeEdge(Ratio edge, OoxmlValueSyntax syntax, Span<byte> buffer)
    {
        if (syntax != OoxmlValueSyntax.Transitional && syntax != OoxmlValueSyntax.Strict)
        {
            throw new ArgumentOutOfRangeException(nameof(syntax), syntax, "The value is not an OoxmlValueSyntax member.");
        }

        if (edge.Units == 0)
        {
            return 0;
        }

        return syntax == OoxmlValueSyntax.Strict
            ? UnitText.WriteQuotient(buffer, edge.Units, UnitsPerPercentSign, 3, "%"u8)
            : InvariantFormat.FormatInt64(edge.Units, buffer);
    }

    private static bool TryCopyPair(ReadOnlySpan<byte> first, Span<char> firstDestination, out int firstWritten, ReadOnlySpan<byte> second, Span<char> secondDestination, out int secondWritten)
    {
        if (first.Length > firstDestination.Length || second.Length > secondDestination.Length)
        {
            firstWritten = 0;
            secondWritten = 0;
            return false;
        }

        InvariantFormat.TryCopyAscii(first, firstDestination, out firstWritten);
        InvariantFormat.TryCopyAscii(second, secondDestination, out secondWritten);
        return true;
    }

    private static bool TryCopyPair(ReadOnlySpan<byte> first, Span<byte> firstDestination, out int firstWritten, ReadOnlySpan<byte> second, Span<byte> secondDestination, out int secondWritten)
    {
        if (first.Length > firstDestination.Length || second.Length > secondDestination.Length)
        {
            firstWritten = 0;
            secondWritten = 0;
            return false;
        }

        InvariantFormat.TryCopyAscii(first, firstDestination, out firstWritten);
        InvariantFormat.TryCopyAscii(second, secondDestination, out secondWritten);
        return true;
    }

    // Combines the statuses of the attributes of one complex type (spec 04 section 6.3, rule 4).
    private struct AttributeStatus
    {
        private int _count;
        private int _emptyCount;
        private ValueParseStatus _status;
        private string? _code;

        internal void Add(ValueParseStatus status, string? code)
        {
            _count++;
            if (status == ValueParseStatus.Empty)
            {
                _emptyCount++;
            }
            else if (status.GetSeverity() > _status.GetSeverity())
            {
                _status = status;
                _code = code;
            }
        }

        // Every attribute is required: Empty when none is present, Invalid when one is missing or invalid.
        internal readonly ValueParseResult<T> ResolveRequired<T>(T value)
        {
            if (_emptyCount == _count)
            {
                return ValueParseResult<T>.Empty();
            }

            if (_status == ValueParseStatus.Invalid)
            {
                return ValueParseResult<T>.Invalid(_code ?? ValueDiagnosticCodes.InvalidValue);
            }

            if (_emptyCount > 0)
            {
                return ValueParseResult<T>.Invalid(ValueDiagnosticCodes.InvalidValue);
            }

            return new ValueParseResult<T>(value, _status, _code);
        }

        // Every attribute is optional: a missing one has the default value and no diagnostic.
        internal readonly ValueParseResult<T> ResolveOptional<T>(T value)
        {
            if (_status == ValueParseStatus.Invalid)
            {
                return ValueParseResult<T>.Invalid(_code ?? ValueDiagnosticCodes.InvalidValue);
            }

            return new ValueParseResult<T>(value, _status, _code);
        }
    }
}
