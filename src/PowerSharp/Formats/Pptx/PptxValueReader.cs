// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PackagingDetector = PowerSharp.Packaging.Namespaces.ConformanceDetector;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The helpers through which the PPTX mappers read the attribute and element values of a part (spec 21 section 4.2, FR-PPTX-027): every value goes through
/// the chapter 04 codecs of <see cref="OoxmlValues"/>, with the <see cref="OoxmlValueSyntax"/> of the package's conformance class, and the outcome of the codec
/// is reported at the place where the reader is (FR-PPTX-031).
/// </summary>
/// <remarks>
/// <para>
/// <b>Two forms.</b> <c>TryRead…(attribute, out value, required)</c> reads an attribute of the element that the <see cref="PptxPartReader"/> is on, without moving
/// it. <c>TryParse…(text, name, out value, required, isAttribute)</c> decodes text that the mapper already has, such as the content of an element; <c>name</c>
/// then names the element or attribute in the diagnostic, and <c>isAttribute</c> adds it to the location as <c>/@name</c>.
/// </para>
/// <para>
/// <b>Result.</b> A method returns <see langword="true"/> when it produced a value and <see langword="false"/> when the attribute is missing or empty, or its text
/// is not a value of the type; <c>value</c> is then <see langword="default"/> and the mapper applies the default of the attribute (FR-CORE-240). A value outside
/// the range of its type is returned clamped (or normalized, for <see cref="AngleType.PositiveFixedAngle"/>), as <see cref="OoxmlValues"/> gives it.
/// </para>
/// <para>
/// <b>Reporting.</b> A missing or empty value is reported with PS0410 only when <c>required</c> is <see langword="true"/>. An invalid value is reported with the code
/// of the codec (PS0410, PS0414, PS0415, PS0416, PS0417 or PS0418), a clamped value with PS0411, and a value that is accepted in another than the canonical form of
/// the syntax with PS0412 or, when it was rounded, PS0413. Each is reported once per part and attribute name (FR-DIA-042).
/// </para>
/// <para>
/// <b>Both lexical forms.</b> Where the 2016 schemas define a union, the helpers accept both forms whatever the syntax: a coordinate as an integer EMU count or as a
/// universal measure (<c>1in</c>, <c>2.54cm</c>), a percentage as an integer count of 1/1,000 percent or with a percent sign (<c>75000</c>, <c>75%</c>), and
/// <c>ST_OnOff</c> as <c>true</c>, <c>false</c>, <c>1</c>, <c>0</c> and, in Transitional, <c>on</c> and <c>off</c>. The syntax only decides what is canonical, and so what is
/// reported with PS0412: the integer form of a percentage and <c>on</c> or <c>off</c> in Strict. The codecs that take no syntax are called with
/// <see cref="ParseStrictness.Lenient"/>. The percentage types with a range of their own (<see cref="PercentageRange"/>) and <c>ST_TextPoint</c>, an integer in 1/100 point or a universal
/// measure, follow the same rule (FR-PPTX-027, T21.06.03).
/// </para>
/// <para>
/// The reader of a part and its value reader belong to one thread.
/// </para>
/// </remarks>
internal sealed class PptxValueReader
{
    private static readonly DiagnosticDescriptor s_invalidValue = Describe(
        "PS0410", "InvalidValue", DiagnosticSeverity.Warning, DiagnosticCategory.SourceCorruption,
        "A value could not be parsed for its type, or a required value is missing; the default is used.", "ps0410");

    private static readonly DiagnosticDescriptor s_valueClamped = Describe(
        "PS0411", "ValueClamped", DiagnosticSeverity.Info, DiagnosticCategory.MinorFormattingLoss,
        "The value {value} of {attribute} is outside the range of {type} and was clamped to {clamped}.", "ps0411");

    private static readonly DiagnosticDescriptor s_nonCanonicalValue = Describe(
        "PS0412", "NonCanonicalValue", DiagnosticSeverity.Info, DiagnosticCategory.Compatibility,
        "A value was accepted leniently (Transitional form in Strict, decimal in an integer field, on/off, unbraced GUID).", "ps0412");

    private static readonly DiagnosticDescriptor s_precisionReduced = Describe(
        "PS0413", "PrecisionReduced", DiagnosticSeverity.Info, DiagnosticCategory.MinorFormattingLoss,
        "A value was rounded to model precision.", "ps0413");

    private static readonly DiagnosticDescriptor s_invalidBoolean = Describe(
        "PS0414", "InvalidBoolean", DiagnosticSeverity.Warning, DiagnosticCategory.SourceCorruption,
        "Not an xsd:boolean or ST_OnOff value.", "ps0414");

    private static readonly DiagnosticDescriptor s_invalidGuid = Describe(
        "PS0415", "InvalidGuid", DiagnosticSeverity.Warning, DiagnosticCategory.SourceCorruption,
        "Not an ST_Guid value.", "ps0415");

    private static readonly DiagnosticDescriptor s_invalidDateTime = Describe(
        "PS0416", "InvalidDateTime", DiagnosticSeverity.Warning, DiagnosticCategory.SourceCorruption,
        "Not a W3CDTF date-time.", "ps0416");

    private static readonly DiagnosticDescriptor s_invalidHexColor = Describe(
        "PS0417", "InvalidHexColor", DiagnosticSeverity.Warning, DiagnosticCategory.SourceCorruption,
        "Not six hex digits.", "ps0417");

    private static readonly DiagnosticDescriptor s_invalidUniversalMeasure = Describe(
        "PS0418", "InvalidUniversalMeasure", DiagnosticSeverity.Warning, DiagnosticCategory.SourceCorruption,
        "Not a universal measure.", "ps0418");

    private const long EmuPerHundredthOfPoint = 127;

    // The range of ST_TextPoint in 1/100 point (ECMA-376 Part 1, 20.1.10.77).
    private const long TextPointMin = -400_000;
    private const long TextPointMax = 400_000;

    private readonly PptxReadContext _context;
    private readonly PptxPartReader _reader;

    /// <summary>Initializes the value reader of a part reader, with the value syntax of the context's conformance class.</summary>
    /// <param name="context">The context of the load, which gives the diagnostics and the conformance class.</param>
    /// <param name="reader">The reader of the part, whose current element the attribute helpers read and whose position the diagnostics name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    public PptxValueReader(PptxReadContext context, PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        _context = context;
        _reader = reader;
        Syntax = context.ValueSyntax;
    }

    /// <summary>
    /// Gets the value syntax of the package, <see cref="PptxReadContext.ValueSyntax"/> of the context: the one the codecs of chapter 04 take, and the one that decides which
    /// forms are canonical (SR-CORE-041).
    /// </summary>
    public OoxmlValueSyntax Syntax { get; }

    /// <summary>Gives the value syntax of a conformance class: Strict for Strict, Transitional otherwise (including the first edition of ECMA-376; SR-CORE-070).</summary>
    /// <param name="conformance">The conformance class of the package.</param>
    /// <returns>The syntax.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is not a member of <see cref="ConformanceClass"/>.</exception>
    public static OoxmlValueSyntax SyntaxFor(ConformanceClass conformance)
    {
        return PackagingDetector.GetValueSyntax(conformance);
    }

    // ---- booleans ----------------------------------------------------------------------------------------------------------------------

    /// <summary>Reads an <c>xsd:boolean</c> attribute: <c>true</c>, <c>false</c>, <c>1</c> or <c>0</c> (FR-CORE-232).</summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="value">The value, or <see langword="false"/> when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing or empty.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public bool TryReadBoolean(string attribute, out bool value, bool required = false)
    {
        return TryParseBoolean(Attribute(attribute), attribute, out value, required, isAttribute: true);
    }

    /// <summary>Decodes the text of an <c>xsd:boolean</c> (FR-CORE-232).</summary>
    /// <param name="text">The text, or <see langword="null"/> when the value is missing.</param>
    /// <param name="name">The name of the attribute or element, for the diagnostic.</param>
    /// <param name="value">The value, or <see langword="false"/> when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the text is missing or empty.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="name"/> is an attribute of the current element.</param>
    /// <returns><see langword="true"/> when the text is a value.</returns>
    public bool TryParseBoolean(string? text, string name, out bool value, bool required = false, bool isAttribute = false)
    {
        ValueParseResult<bool> result = OoxmlValues.ParseBoolean(text);
        value = result.Value;
        return Complete(result.Status, result.DiagnosticCode, text, name, isAttribute ? name : null, "xsd:boolean", required, 0, null);
    }

    /// <summary>Reads an <c>ST_OnOff</c> attribute with the syntax of the package (FR-CORE-233).</summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="value">The value, or <see langword="false"/> when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing or empty.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public bool TryReadOnOff(string attribute, out bool value, bool required = false)
    {
        return TryParseOnOff(Attribute(attribute), attribute, out value, required, isAttribute: true);
    }

    /// <summary>Decodes the text of an <c>ST_OnOff</c> with the syntax of the package (FR-CORE-233).</summary>
    /// <param name="text">The text, or <see langword="null"/> when the value is missing.</param>
    /// <param name="name">The name of the attribute or element, for the diagnostic.</param>
    /// <param name="value">The value, or <see langword="false"/> when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the text is missing or empty.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="name"/> is an attribute of the current element.</param>
    /// <returns><see langword="true"/> when the text is a value.</returns>
    public bool TryParseOnOff(string? text, string name, out bool value, bool required = false, bool isAttribute = false)
    {
        ValueParseResult<bool> result = OoxmlValues.ParseOnOff(text, Syntax);
        value = result.Value;
        return Complete(result.Status, result.DiagnosticCode, text, name, isAttribute ? name : null, "ST_OnOff", required, 0, null);
    }

    // ---- numbers -----------------------------------------------------------------------------------------------------------------------

    /// <summary>Reads an integer attribute inside a range; a value outside it is clamped (FR-CORE-235, FR-CORE-236).</summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="min">The smallest value of the type.</param>
    /// <param name="max">The largest value of the type.</param>
    /// <param name="value">The value, or 0 when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing or empty.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public bool TryReadInteger(string attribute, long min, long max, out long value, bool required = false)
    {
        return TryParseInteger(Attribute(attribute), attribute, min, max, out value, required, isAttribute: true);
    }

    /// <summary>Decodes the text of an integer inside a range; a value outside it is clamped (FR-CORE-235, FR-CORE-236).</summary>
    /// <param name="text">The text, or <see langword="null"/> when the value is missing.</param>
    /// <param name="name">The name of the attribute or element, for the diagnostic.</param>
    /// <param name="min">The smallest value of the type.</param>
    /// <param name="max">The largest value of the type.</param>
    /// <param name="value">The value, or 0 when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the text is missing or empty.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="name"/> is an attribute of the current element.</param>
    /// <returns><see langword="true"/> when the text is a value.</returns>
    public bool TryParseInteger(string? text, string name, long min, long max, out long value, bool required = false, bool isAttribute = false)
    {
        ValueParseResult<long> result = OoxmlValues.ParseInteger(text, min, max, ParseStrictness.Lenient);
        value = result.Value;
        return Complete(result.Status, result.DiagnosticCode, text, name, isAttribute ? name : null, "integer", required, result.Value, null);
    }

    /// <summary>Reads an <c>xsd:double</c> attribute (FR-CORE-237).</summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="value">The value, or 0 when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing or empty.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public bool TryReadDouble(string attribute, out double value, bool required = false)
    {
        return TryParseDouble(Attribute(attribute), attribute, out value, required, isAttribute: true);
    }

    /// <summary>Decodes the text of an <c>xsd:double</c> (FR-CORE-237).</summary>
    /// <param name="text">The text, or <see langword="null"/> when the value is missing.</param>
    /// <param name="name">The name of the attribute or element, for the diagnostic.</param>
    /// <param name="value">The value, or 0 when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the text is missing or empty.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="name"/> is an attribute of the current element.</param>
    /// <returns><see langword="true"/> when the text is a value.</returns>
    public bool TryParseDouble(string? text, string name, out double value, bool required = false, bool isAttribute = false)
    {
        ValueParseResult<double> result = OoxmlValues.ParseDouble(text);
        value = result.Value;
        return Complete(result.Status, result.DiagnosticCode, text, name, isAttribute ? name : null, "xsd:double", required, 0, null);
    }

    // ---- lengths and angles -----------------------------------------------------------------------------------------------------------

    /// <summary>Reads a coordinate attribute (<c>ST_Coordinate</c> and its relatives) in EMU, as an integer or a universal measure (FR-CORE-250 to FR-CORE-253).</summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="value">The value, or the zero length when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing or empty.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public bool TryReadCoordinate(string attribute, CoordinateType type, out Length value, bool required = false)
    {
        return TryParseCoordinate(Attribute(attribute), attribute, type, out value, required, isAttribute: true);
    }

    /// <summary>Decodes the text of a coordinate in EMU, as an integer or a universal measure (FR-CORE-250 to FR-CORE-253).</summary>
    /// <param name="text">The text, or <see langword="null"/> when the value is missing.</param>
    /// <param name="name">The name of the attribute or element, for the diagnostic.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="value">The value, or the zero length when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the text is missing or empty.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="name"/> is an attribute of the current element.</param>
    /// <returns><see langword="true"/> when the text is a value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined member.</exception>
    public bool TryParseCoordinate(string? text, string name, CoordinateType type, out Length value, bool required = false, bool isAttribute = false)
    {
        ValueParseResult<Length> result = OoxmlValues.ParseCoordinate(text, type, ParseStrictness.Lenient);
        value = result.Value;
        return Complete(result.Status, result.DiagnosticCode, text, name, isAttribute ? name : null, CoordinateTypeName(type), required, result.Value.Emu, null);
    }

    /// <summary>Reads a universal measure attribute (<c>ST_UniversalMeasure</c>, <c>ST_PositiveUniversalMeasure</c>) in EMU (FR-CORE-251).</summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="positiveOnly"><see langword="true"/> for the positive variant, which rejects a minus sign.</param>
    /// <param name="value">The value, or the zero length when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing or empty.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public bool TryReadUniversalMeasure(string attribute, bool positiveOnly, out Length value, bool required = false)
    {
        return TryParseUniversalMeasure(Attribute(attribute), attribute, positiveOnly, out value, required, isAttribute: true);
    }

    /// <summary>Decodes the text of a universal measure in EMU (FR-CORE-251).</summary>
    /// <param name="text">The text, or <see langword="null"/> when the value is missing.</param>
    /// <param name="name">The name of the attribute or element, for the diagnostic.</param>
    /// <param name="positiveOnly"><see langword="true"/> for the positive variant, which rejects a minus sign.</param>
    /// <param name="value">The value, or the zero length when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the text is missing or empty.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="name"/> is an attribute of the current element.</param>
    /// <returns><see langword="true"/> when the text is a value.</returns>
    public bool TryParseUniversalMeasure(string? text, string name, bool positiveOnly, out Length value, bool required = false, bool isAttribute = false)
    {
        ValueParseResult<Length> result = OoxmlValues.ParseUniversalMeasure(text, positiveOnly);
        value = result.Value;
        string typeName = positiveOnly ? "ST_PositiveUniversalMeasure" : "ST_UniversalMeasure";
        return Complete(result.Status, result.DiagnosticCode, text, name, isAttribute ? name : null, typeName, required, result.Value.Emu, null);
    }

    /// <summary>Reads an angle attribute in 1/60,000 degree (FR-CORE-260, FR-CORE-261).</summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="value">The value, or the zero angle when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing or empty.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public bool TryReadAngle(string attribute, AngleType type, out Angle value, bool required = false)
    {
        return TryParseAngle(Attribute(attribute), attribute, type, out value, required, isAttribute: true);
    }

    /// <summary>Decodes the text of an angle in 1/60,000 degree (FR-CORE-260, FR-CORE-261).</summary>
    /// <param name="text">The text, or <see langword="null"/> when the value is missing.</param>
    /// <param name="name">The name of the attribute or element, for the diagnostic.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="value">The value, or the zero angle when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the text is missing or empty.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="name"/> is an attribute of the current element.</param>
    /// <returns><see langword="true"/> when the text is a value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined member.</exception>
    public bool TryParseAngle(string? text, string name, AngleType type, out Angle value, bool required = false, bool isAttribute = false)
    {
        ValueParseResult<Angle> result = OoxmlValues.ParseAngle(text, type);
        value = result.Value;
        return Complete(result.Status, result.DiagnosticCode, text, name, isAttribute ? name : null, AngleTypeName(type), required, result.Value.Units, null);
    }

    /// <summary>Reads a percentage attribute in 1/100,000 units, as an integer or with a percent sign, with the syntax of the package (FR-CORE-270 to FR-CORE-273).</summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="value">The value, or the zero ratio when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing or empty.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public bool TryReadPercentage(string attribute, PercentageType type, out Ratio value, bool required = false)
    {
        return TryParsePercentage(Attribute(attribute), attribute, type, out value, required, isAttribute: true);
    }

    /// <summary>Decodes the text of a percentage in 1/100,000 units, as an integer or with a percent sign, with the syntax of the package (FR-CORE-270 to FR-CORE-273).</summary>
    /// <param name="text">The text, or <see langword="null"/> when the value is missing.</param>
    /// <param name="name">The name of the attribute or element, for the diagnostic.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="value">The value, or the zero ratio when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the text is missing or empty.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="name"/> is an attribute of the current element.</param>
    /// <returns><see langword="true"/> when the text is a value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined member.</exception>
    public bool TryParsePercentage(string? text, string name, PercentageType type, out Ratio value, bool required = false, bool isAttribute = false)
    {
        ValueParseResult<Ratio> result = OoxmlValues.ParsePercentage(text, type, Syntax);
        value = result.Value;
        return Complete(result.Status, result.DiagnosticCode, text, name, isAttribute ? name : null, PercentageTypeName(type), required, result.Value.Units, null);
    }

    /// <summary>
    /// Reads a percentage attribute of a type that has its own range, such as <c>ST_TextSpacingPercentOrPercentString</c>, as an integer count of 1/1,000 percent or
    /// with a percent sign, with the syntax of the package (FR-PPTX-027, FR-CORE-270 to FR-CORE-273).
    /// </summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="range">The simple type whose range is enforced.</param>
    /// <param name="value">The value, or the zero ratio when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing or empty.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public bool TryReadPercentage(string attribute, PercentageRange range, out Ratio value, bool required = false)
    {
        return TryParsePercentage(Attribute(attribute), attribute, range, out value, required, isAttribute: true);
    }

    /// <summary>
    /// Decodes the text of a percentage of a type that has its own range, as an integer count of 1/1,000 percent or with a percent sign, with the syntax of the package
    /// (FR-PPTX-027, FR-CORE-270 to FR-CORE-273). Both forms are accepted whatever the class; the syntax decides only that the other form is noted with PS0412.
    /// </summary>
    /// <param name="text">The text, or <see langword="null"/> when the value is missing.</param>
    /// <param name="name">The name of the attribute or element, for the diagnostic.</param>
    /// <param name="range">The simple type whose range is enforced.</param>
    /// <param name="value">The value, or the zero ratio when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the text is missing or empty.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="name"/> is an attribute of the current element.</param>
    /// <returns><see langword="true"/> when the text is a value.</returns>
    /// <remarks>A value outside the range is clamped to the nearest bound and reported with PS0411, as the four types of <see cref="PercentageType"/> are.</remarks>
    public bool TryParsePercentage(string? text, string name, PercentageRange range, out Ratio value, bool required = false, bool isAttribute = false)
    {
        // The codec enforces the widest range (ST_Percentage); the range of the type is applied here, so that both forms and the notes of the syntax are the codec's.
        ValueParseResult<Ratio> result = OoxmlValues.ParsePercentage(text, PercentageType.Percentage, Syntax);
        value = result.Value;
        if (result.HasValue && (result.Value.Units < range.Min || result.Value.Units > range.Max))
        {
            int bound = result.Value.Units < range.Min ? range.Min : range.Max;
            value = new Ratio(bound);
            ReadOnlySpan<KeyValuePair<string, string>> arguments =
            [
                new("value", MessageText.Sanitize(text)),
                new("attribute", MessageText.Sanitize(name)),
                new("type", range.TypeName),
                new("clamped", MessageText.Invariant(bound)),
            ];
            Report(s_valueClamped, name, isAttribute ? name : null, arguments);
            return true;
        }

        return Complete(result.Status, result.DiagnosticCode, text, name, isAttribute ? name : null, range.TypeName, required, result.Value.Units, null);
    }

    /// <summary>
    /// Reads a <c>ST_TextPoint</c> attribute: an integer count of 1/100 point, or a universal measure (<c>2pt</c>, <c>0.01in</c>) in either class (FR-PPTX-027,
    /// FR-CORE-251).
    /// </summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="value">The value in 1/100 point, or 0 when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing or empty.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public bool TryReadTextPoint(string attribute, out int value, bool required = false)
    {
        return TryParseTextPoint(Attribute(attribute), attribute, out value, required, isAttribute: true);
    }

    /// <summary>
    /// Decodes the text of a <c>ST_TextPoint</c>, −400,000 to 400,000 in 1/100 point: an integer or a universal measure, which is converted from EMU (127 EMU make 1/100
    /// point) and rounded to the nearest unit with ties away from zero. A value outside the range is clamped and reported with PS0411 (FR-PPTX-027).
    /// </summary>
    /// <param name="text">The text, or <see langword="null"/> when the value is missing.</param>
    /// <param name="name">The name of the attribute or element, for the diagnostic.</param>
    /// <param name="value">The value in 1/100 point, or 0 when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the text is missing or empty.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="name"/> is an attribute of the current element.</param>
    /// <returns><see langword="true"/> when the text is a value.</returns>
    public bool TryParseTextPoint(string? text, string name, out int value, bool required = false, bool isAttribute = false)
    {
        value = 0;
        string? locationAttribute = isAttribute ? name : null;
        if (!EndsWithLetter(text))
        {
            ValueParseResult<long> integer = OoxmlValues.ParseInteger(text, TextPointMin, TextPointMax, ParseStrictness.Lenient);
            value = (int)integer.Value;
            return Complete(integer.Status, integer.DiagnosticCode, text, name, locationAttribute, "ST_TextPoint", required, integer.Value, null);
        }

        ValueParseResult<Length> measure = OoxmlValues.ParseUniversalMeasure(text, positiveOnly: false);
        if (!measure.HasValue)
        {
            return Complete(measure.Status, measure.DiagnosticCode, text, name, locationAttribute, "ST_TextPoint", required, 0, null);
        }

        long units = ToHundredthsOfPoint(measure.Value.Emu);
        ValueParseStatus status = measure.Status;
        string? code = measure.DiagnosticCode;
        if (units < TextPointMin || units > TextPointMax)
        {
            units = units < TextPointMin ? TextPointMin : TextPointMax;
            status = ValueParseStatus.Clamped;
        }

        value = (int)units;
        return Complete(status, code, text, name, locationAttribute, "ST_TextPoint", required, units, null);
    }

    // ---- strings and identifiers -------------------------------------------------------------------------------------------------------

    /// <summary>Reads an <c>ST_Xstring</c> attribute, resolving its <c>_xHHHH_</c> escapes (FR-CORE-285). An empty attribute is a value.</summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="value">The text, or <see langword="null"/> when the attribute is missing.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing.</param>
    /// <returns><see langword="true"/> when the attribute is there.</returns>
    public bool TryReadString(string attribute, [NotNullWhen(true)] out string? value, bool required = false)
    {
        string? text = Attribute(attribute);
        if (text is null)
        {
            value = null;
            if (required)
            {
                Report(s_invalidValue, attribute, attribute, default);
            }

            return false;
        }

        // An escape has two underscores. Without one the text is the value, which needs no copy.
        value = text.Contains('_', StringComparison.Ordinal) ? OoxmlValues.DecodeXstring(text).Value : text;
        return true;
    }

    /// <summary>Reads an <c>ST_Lang</c> attribute (FR-CORE-286). A text that is not a well-formed tag is kept and reported with PS0412.</summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="value">The text as written, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing or empty.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public bool TryReadLanguage(string attribute, [NotNullWhen(true)] out string? value, bool required = false)
    {
        return TryParseLanguage(Attribute(attribute), attribute, out value, required, isAttribute: true);
    }

    /// <summary>Decodes the text of an <c>ST_Lang</c> (FR-CORE-286).</summary>
    /// <param name="text">The text, or <see langword="null"/> when the value is missing.</param>
    /// <param name="name">The name of the attribute or element, for the diagnostic.</param>
    /// <param name="value">The text as written, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the text is missing or empty.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="name"/> is an attribute of the current element.</param>
    /// <returns><see langword="true"/> when the text is a value.</returns>
    public bool TryParseLanguage(string? text, string name, [NotNullWhen(true)] out string? value, bool required = false, bool isAttribute = false)
    {
        ValueParseResult<string> result = OoxmlValues.ParseLanguage(text);
        bool has = Complete(result.Status, result.DiagnosticCode, text, name, isAttribute ? name : null, "ST_Lang", required, 0, null);
        value = has ? result.Value : null;
        return has;
    }

    /// <summary>Reads an <c>ST_Guid</c> attribute (FR-CORE-281).</summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="value">The value, or <see cref="Guid.Empty"/> when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing or empty.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public bool TryReadGuid(string attribute, out Guid value, bool required = false)
    {
        return TryParseGuid(Attribute(attribute), attribute, out value, required, isAttribute: true);
    }

    /// <summary>Decodes the text of an <c>ST_Guid</c> (FR-CORE-281).</summary>
    /// <param name="text">The text, or <see langword="null"/> when the value is missing.</param>
    /// <param name="name">The name of the attribute or element, for the diagnostic.</param>
    /// <param name="value">The value, or <see cref="Guid.Empty"/> when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the text is missing or empty.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="name"/> is an attribute of the current element.</param>
    /// <returns><see langword="true"/> when the text is a value.</returns>
    public bool TryParseGuid(string? text, string name, out Guid value, bool required = false, bool isAttribute = false)
    {
        ValueParseResult<Guid> result = OoxmlValues.ParseGuid(text);
        value = result.Value;
        return Complete(result.Status, result.DiagnosticCode, text, name, isAttribute ? name : null, "ST_Guid", required, 0, null);
    }

    /// <summary>Reads an <c>ST_HexColorRGB</c> attribute: six hexadecimal digits (FR-CORE-282).</summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="value">The color, or black when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing or empty.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public bool TryReadHexColor(string attribute, out Rgb24 value, bool required = false)
    {
        return TryParseHexColor(Attribute(attribute), attribute, out value, required, isAttribute: true);
    }

    /// <summary>Decodes the text of an <c>ST_HexColorRGB</c>: six hexadecimal digits (FR-CORE-282).</summary>
    /// <param name="text">The text, or <see langword="null"/> when the value is missing.</param>
    /// <param name="name">The name of the attribute or element, for the diagnostic.</param>
    /// <param name="value">The color, or black when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the text is missing or empty.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="name"/> is an attribute of the current element.</param>
    /// <returns><see langword="true"/> when the text is a value.</returns>
    public bool TryParseHexColor(string? text, string name, out Rgb24 value, bool required = false, bool isAttribute = false)
    {
        ValueParseResult<Rgb24> result = OoxmlValues.ParseHexColorRgb(text);
        value = result.Value;
        return Complete(result.Status, result.DiagnosticCode, text, name, isAttribute ? name : null, "ST_HexColorRGB", required, 0, null);
    }

    /// <summary>Reads a W3CDTF date-time attribute (FR-CORE-283).</summary>
    /// <param name="attribute">The name of the attribute of the current element.</param>
    /// <param name="value">The date-time, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the attribute is missing or empty.</param>
    /// <returns><see langword="true"/> when the attribute holds a value.</returns>
    public bool TryReadDateTime(string attribute, out W3cDateTime value, bool required = false)
    {
        return TryParseDateTime(Attribute(attribute), attribute, out value, required, isAttribute: true);
    }

    /// <summary>Decodes the text of a W3CDTF date-time (FR-CORE-283).</summary>
    /// <param name="text">The text, or <see langword="null"/> when the value is missing.</param>
    /// <param name="name">The name of the attribute or element, for the diagnostic.</param>
    /// <param name="value">The date-time, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when the text is missing or empty.</param>
    /// <param name="isAttribute"><see langword="true"/> when <paramref name="name"/> is an attribute of the current element.</param>
    /// <returns><see langword="true"/> when the text is a value.</returns>
    public bool TryParseDateTime(string? text, string name, out W3cDateTime value, bool required = false, bool isAttribute = false)
    {
        ValueParseResult<W3cDateTime> result = OoxmlValues.ParseW3cDateTime(text);
        value = result.Value;
        return Complete(result.Status, result.DiagnosticCode, text, name, isAttribute ? name : null, "W3CDTF", required, 0, null);
    }

    // ---- attribute groups --------------------------------------------------------------------------------------------------------------

    /// <summary>Reads a <c>CT_Point2D</c> from two attributes of the current element, each an <c>ST_Coordinate</c> (FR-CORE-287).</summary>
    /// <param name="xAttribute">The name of the attribute of the first coordinate, usually <c>x</c>.</param>
    /// <param name="yAttribute">The name of the attribute of the second coordinate, usually <c>y</c>.</param>
    /// <param name="value">The point, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when both attributes are missing or empty.</param>
    /// <returns><see langword="true"/> when both attributes hold a value.</returns>
    /// <remarks>A diagnostic names the first attribute in its location and both, separated by a comma, in its arguments.</remarks>
    public bool TryReadPoint2D(string xAttribute, string yAttribute, out Point2D value, bool required = false)
    {
        string? x = Attribute(xAttribute);
        string? y = Attribute(yAttribute);
        ValueParseResult<Point2D> result = OoxmlValues.ParsePoint2D(x, y, ParseStrictness.Lenient);
        value = result.Value;
        string? clamped = result.Status == ValueParseStatus.Clamped
            ? Join(MessageText.Invariant(result.Value.X.Emu), MessageText.Invariant(result.Value.Y.Emu))
            : null;
        return Complete(result.Status, result.DiagnosticCode, Join(x, y), Join(xAttribute, yAttribute), xAttribute, "CT_Point2D", required, 0, clamped);
    }

    /// <summary>Reads a <c>CT_PositiveSize2D</c> from two attributes of the current element, each an <c>ST_PositiveCoordinate</c> (FR-CORE-287).</summary>
    /// <param name="cxAttribute">The name of the attribute of the width, usually <c>cx</c>.</param>
    /// <param name="cyAttribute">The name of the attribute of the height, usually <c>cy</c>.</param>
    /// <param name="value">The size, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <param name="required"><see langword="true"/> to report PS0410 when both attributes are missing or empty.</param>
    /// <returns><see langword="true"/> when both attributes hold a value.</returns>
    /// <remarks>A diagnostic names the first attribute in its location and both, separated by a comma, in its arguments.</remarks>
    public bool TryReadPositiveSize2D(string cxAttribute, string cyAttribute, out Size2D value, bool required = false)
    {
        string? cx = Attribute(cxAttribute);
        string? cy = Attribute(cyAttribute);
        ValueParseResult<Size2D> result = OoxmlValues.ParsePositiveSize2D(cx, cy, ParseStrictness.Lenient);
        value = result.Value;
        string? clamped = result.Status == ValueParseStatus.Clamped
            ? Join(MessageText.Invariant(result.Value.Width.Emu), MessageText.Invariant(result.Value.Height.Emu))
            : null;
        return Complete(result.Status, result.DiagnosticCode, Join(cx, cy), Join(cxAttribute, cyAttribute), cxAttribute, "CT_PositiveSize2D", required, 0, clamped);
    }

    /// <summary>
    /// Reads a <c>CT_RelativeRect</c> from the attributes <c>l</c>, <c>t</c>, <c>r</c> and <c>b</c> of the current element, each an <c>ST_Percentage</c> that is 0 when
    /// it is missing, with the syntax of the package (FR-CORE-287).
    /// </summary>
    /// <param name="value">The rectangle, which is <see cref="RelativeRect.None"/> for an element without the attributes; <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="false"/> only when one of the attributes is not a value.</returns>
    public bool TryReadRelativeRect(out RelativeRect value)
    {
        string? l = Attribute("l");
        string? t = Attribute("t");
        string? r = Attribute("r");
        string? b = Attribute("b");
        ValueParseResult<RelativeRect> result = OoxmlValues.ParseRelativeRect(l, t, r, b, Syntax);
        value = result.Value;
        string? clamped = null;
        if (result.Status == ValueParseStatus.Clamped)
        {
            RelativeRect rect = result.Value;
            clamped = string.Join(',', MessageText.Invariant(rect.Left.Units), MessageText.Invariant(rect.Top.Units), MessageText.Invariant(rect.Right.Units), MessageText.Invariant(rect.Bottom.Units));
        }

        string text = string.Join(',', l, t, r, b);
        return Complete(result.Status, result.DiagnosticCode, text, "l,t,r,b", "l", "CT_RelativeRect", required: false, 0, clamped);
    }

    // ---- reporting ---------------------------------------------------------------------------------------------------------------------

    private static DiagnosticDescriptor Describe(
        string code,
        string name,
        DiagnosticSeverity severity,
        DiagnosticCategory category,
        string template,
        string helpAnchor)
    {
        return new DiagnosticDescriptor(DiagnosticCode.Parse(code, CultureInfo.InvariantCulture), name, severity, category, CompositeFormatTemplate.Parse(template), helpAnchor);
    }

    private static DiagnosticDescriptor DescriptorFor(string? code)
    {
        return code switch
        {
            "PS0411" => s_valueClamped,
            "PS0412" => s_nonCanonicalValue,
            "PS0413" => s_precisionReduced,
            "PS0414" => s_invalidBoolean,
            "PS0415" => s_invalidGuid,
            "PS0416" => s_invalidDateTime,
            "PS0417" => s_invalidHexColor,
            "PS0418" => s_invalidUniversalMeasure,
            _ => s_invalidValue,
        };
    }

    private static string Join(string? first, string? second)
    {
        return string.Concat(first, ",", second);
    }

    // True when the text, without trailing XML whitespace, ends with an ASCII letter: the shape of a universal measure ("2pt"), never of an integer.
    private static bool EndsWithLetter(string? text)
    {
        if (text is null)
        {
            return false;
        }

        ReadOnlySpan<char> trimmed = text.AsSpan().TrimEnd(" \t\r\n");
        return trimmed.Length > 0 && char.IsAsciiLetter(trimmed[^1]);
    }

    // 1 point is 12,700 EMU, so 1/100 point is 127 EMU. The rounding is to the nearest unit, ties away from zero (FR-CORE-251).
    private static long ToHundredthsOfPoint(long emu)
    {
        long magnitude = emu < 0 ? -emu : emu;
        long units = magnitude / EmuPerHundredthOfPoint;
        if ((magnitude % EmuPerHundredthOfPoint) * 2 >= EmuPerHundredthOfPoint)
        {
            units++;
        }

        return emu < 0 ? -units : units;
    }

    private static string CoordinateTypeName(CoordinateType type)
    {
        return type switch
        {
            CoordinateType.Coordinate => "ST_Coordinate",
            CoordinateType.CoordinateUnqualified => "ST_CoordinateUnqualified",
            CoordinateType.Coordinate32 => "ST_Coordinate32",
            CoordinateType.Coordinate32Unqualified => "ST_Coordinate32Unqualified",
            CoordinateType.PositiveCoordinate => "ST_PositiveCoordinate",
            CoordinateType.PositiveCoordinate32 => "ST_PositiveCoordinate32",
            CoordinateType.LineWidth => "ST_LineWidth",
            _ => "coordinate",
        };
    }

    private static string AngleTypeName(AngleType type)
    {
        return type switch
        {
            AngleType.Angle => "ST_Angle",
            AngleType.FixedAngle => "ST_FixedAngle",
            AngleType.PositiveFixedAngle => "ST_PositiveFixedAngle",
            AngleType.FovAngle => "ST_FOVAngle",
            _ => "angle",
        };
    }

    private static string PercentageTypeName(PercentageType type)
    {
        return type switch
        {
            PercentageType.Percentage => "ST_Percentage",
            PercentageType.PositivePercentage => "ST_PositivePercentage",
            PercentageType.FixedPercentage => "ST_FixedPercentage",
            PercentageType.PositiveFixedPercentage => "ST_PositiveFixedPercentage",
            _ => "percentage",
        };
    }

    private string? Attribute(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _reader.GetAttribute(name);
    }

    // Turns the status of a codec into the diagnostic that it asks for and says whether there is a value.
    private bool Complete(
        ValueParseStatus status,
        string? code,
        string? text,
        string name,
        string? locationAttribute,
        string typeName,
        bool required,
        long clamped,
        string? clampedText)
    {
        switch (status)
        {
            case ValueParseStatus.Ok:
                return true;
            case ValueParseStatus.Empty:
                if (required)
                {
                    Report(s_invalidValue, name, locationAttribute, default);
                }

                return false;
            case ValueParseStatus.Invalid:
                Report(DescriptorFor(code), name, locationAttribute, default);
                return false;
            case ValueParseStatus.Clamped:
                ReadOnlySpan<KeyValuePair<string, string>> arguments =
                [
                    new("value", MessageText.Sanitize(text)),
                    new("attribute", MessageText.Sanitize(name)),
                    new("type", typeName),
                    new("clamped", clampedText ?? MessageText.Invariant(clamped)),
                ];
                Report(s_valueClamped, name, locationAttribute, arguments);
                return true;
            default:
                // NonCanonical and Rounded: the value is good, and the codec says which note it asks for (PS0412 or PS0413).
                Report(DescriptorFor(code ?? s_nonCanonicalValue.Code.Value), name, locationAttribute, default);
                return true;
        }
    }

    // The diagnostics of a part are de-duplicated by the attribute or element name (FR-DIA-042), so that a part with thousands of the same fault gives one.
    /// <summary>Reports PS1007 for a color component that is not a finite number; it reads as 0 (spec 10 FR-FMT-305).</summary>
    internal void ReportNonFinite(PptxPartReader reader, params ReadOnlySpan<string> attributes)
    {
        foreach (string attribute in attributes)
        {
            if (reader.GetAttribute(attribute) is "NaN" or "INF" or "-INF" or "Infinity" or "-Infinity")
            {
                Report(DiagnosticDescriptors.ValueOutOfRangeClamped, reader.LocalName + "@" + attribute, attribute, []);
            }
        }
    }

    private void Report(DiagnosticDescriptor descriptor, string name, string? locationAttribute, ReadOnlySpan<KeyValuePair<string, string>> arguments)
    {
        _context.Scope.Diagnostics.Report(descriptor, _reader.CurrentLocation(locationAttribute), arguments, name);
    }

    /// <summary>
    /// A percentage type of the 2016 schemas that is a union of an integer range and a percent string and has a range of its own, as the text types do. The bounds
    /// are in units of 1/100,000 (<c>25000</c> and <c>25%</c> are both 25,000).
    /// </summary>
    /// <param name="TypeName">The name of the simple type, for the diagnostic.</param>
    /// <param name="Min">The smallest value of the type.</param>
    /// <param name="Max">The largest value of the type.</param>
    internal readonly record struct PercentageRange(string TypeName, int Min, int Max)
    {
        /// <summary>Gets <c>ST_TextSpacingPercentOrPercentString</c>: 0 to 13,200,000 (<c>a:spcPct@val</c>, <c>a:normAutofit@lnSpcReduction</c>).</summary>
        public static PercentageRange TextSpacing => new("ST_TextSpacingPercentOrPercentString", 0, 13_200_000);

        /// <summary>Gets <c>ST_TextFontScalePercentOrPercentString</c>: 1,000 to 100,000 (<c>a:normAutofit@fontScale</c>).</summary>
        public static PercentageRange TextFontScale => new("ST_TextFontScalePercentOrPercentString", 1_000, 100_000);

        /// <summary>Gets <c>ST_TextBulletSizePercent</c>: 25,000 to 400,000 (<c>a:buSzPct@val</c>).</summary>
        public static PercentageRange TextBulletSize => new("ST_TextBulletSizePercent", 25_000, 400_000);
    }
}
