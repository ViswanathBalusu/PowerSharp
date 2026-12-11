// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Values;

/// <summary>
/// The result of a value codec call (FR-CORE-231): the parsed value, how it was obtained and the diagnostic code a
/// reader reports for it.
/// </summary>
/// <typeparam name="T">The type of the parsed value.</typeparam>
/// <param name="Value">
/// The parsed value; for <see cref="ValueParseStatus.Clamped"/> the clamped value; for <see cref="ValueParseStatus.Invalid"/>
/// and <see cref="ValueParseStatus.Empty"/> <c>default</c>, which the caller replaces by the default of the attribute.
/// </param>
/// <param name="Status">The outcome class.</param>
/// <param name="DiagnosticCode">
/// The registered code to report (for example <c>PS0411</c>), or <see langword="null"/> when nothing is to be reported:
/// always for <see cref="ValueParseStatus.Ok"/>, and for <see cref="ValueParseStatus.Empty"/>, where the caller reports
/// PS0410 only when the attribute is required (FR-CORE-240).
/// </param>
public readonly record struct ValueParseResult<T>(T Value, ValueParseStatus Status, string? DiagnosticCode)
{
    /// <summary>Gets a value that tells whether <see cref="Value"/> carries a parsed value: the status is neither <see cref="ValueParseStatus.Invalid"/> nor <see cref="ValueParseStatus.Empty"/>.</summary>
    public bool HasValue => Status != ValueParseStatus.Invalid && Status != ValueParseStatus.Empty;

    /// <summary>Creates a result without diagnostic.</summary>
    /// <param name="value">The value.</param>
    /// <returns>A result with status <see cref="ValueParseStatus.Ok"/>.</returns>
    internal static ValueParseResult<T> Ok(T value)
    {
        return new ValueParseResult<T>(value, ValueParseStatus.Ok, null);
    }

    /// <summary>Creates the result of an empty text.</summary>
    /// <returns>A result with status <see cref="ValueParseStatus.Empty"/>, <c>default</c> value and no code.</returns>
    internal static ValueParseResult<T> Empty()
    {
        return new ValueParseResult<T>(default!, ValueParseStatus.Empty, null);
    }

    /// <summary>Creates the result of a text that is not a value of the type.</summary>
    /// <param name="diagnosticCode">The code to report, <see cref="ValueDiagnosticCodes.InvalidValue"/> unless the type has its own.</param>
    /// <returns>A result with status <see cref="ValueParseStatus.Invalid"/> and <c>default</c> value.</returns>
    internal static ValueParseResult<T> Invalid(string diagnosticCode)
    {
        return new ValueParseResult<T>(default!, ValueParseStatus.Invalid, diagnosticCode);
    }
}

/// <summary>The codes of chapter 04 (spec 04 section 8) that the value codecs report.</summary>
internal static class ValueDiagnosticCodes
{
    /// <summary>PS0410: a value could not be parsed for its type.</summary>
    internal const string InvalidValue = "PS0410";

    /// <summary>PS0411: a value outside the range of its type was clamped or normalized.</summary>
    internal const string ValueClamped = "PS0411";

    /// <summary>PS0412: a value was accepted leniently.</summary>
    internal const string NonCanonicalValue = "PS0412";

    /// <summary>PS0413: a value was rounded to model precision.</summary>
    internal const string PrecisionReduced = "PS0413";

    /// <summary>PS0414: not an <c>xsd:boolean</c> or <c>ST_OnOff</c> value.</summary>
    internal const string InvalidBoolean = "PS0414";

    /// <summary>PS0415: not an <c>ST_Guid</c> value.</summary>
    internal const string InvalidGuid = "PS0415";

    /// <summary>PS0416: not a W3CDTF date-time.</summary>
    internal const string InvalidDateTime = "PS0416";

    /// <summary>PS0417: not six hex digits.</summary>
    internal const string InvalidHexColor = "PS0417";

    /// <summary>PS0418: not a universal measure.</summary>
    internal const string InvalidUniversalMeasure = "PS0418";
}
