// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

/// <summary>
/// The outcome class of a value codec call (FR-CORE-231). A codec never throws on document input; it returns one
/// of these statuses together with the diagnostic code a reader reports.
/// </summary>
/// <remarks>
/// The members are declared in the order of spec 04 section 3.5. The order of severity (spec 04 section 6.3) is
/// a different one and is available through <see cref="ValueParseStatusExtensions.GetSeverity"/> and
/// <see cref="ValueParseStatusExtensions.MostSevere"/>.
/// </remarks>
public enum ValueParseStatus
{
    /// <summary>The text is in canonical form and inside the range of the type. The value is exact.</summary>
    Ok = 0,

    /// <summary>The text was accepted leniently although it is not canonical (diagnostic PS0412). The value is exact.</summary>
    NonCanonical = 1,

    /// <summary>The value was outside the range of the type and was clamped or normalized (diagnostic PS0411).</summary>
    Clamped = 2,

    /// <summary>The value was rounded to the precision of the type (diagnostic PS0412 for integers, PS0413 for percentages).</summary>
    Rounded = 3,

    /// <summary>The text is not a value of the type (diagnostic PS0410 or a type-specific code). The value is the default of the result type.</summary>
    Invalid = 4,

    /// <summary>The text is empty (FR-CORE-240). The caller applies the default of the attribute and reports PS0410 when the attribute is required.</summary>
    Empty = 5,
}

/// <summary>Severity order and combination of <see cref="ValueParseStatus"/> values (spec 04 section 6.3, rule 4).</summary>
public static class ValueParseStatusExtensions
{
    /// <summary>
    /// Gets the position of a status in the severity order <c>Invalid</c> &gt; <c>Clamped</c> &gt; <c>Rounded</c>
    /// &gt; <c>NonCanonical</c> &gt; <c>Ok</c>.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <returns>
    /// 0 for <see cref="ValueParseStatus.Ok"/>, 1 for <see cref="ValueParseStatus.NonCanonical"/>, 2 for
    /// <see cref="ValueParseStatus.Rounded"/>, 3 for <see cref="ValueParseStatus.Clamped"/> and 4 for
    /// <see cref="ValueParseStatus.Invalid"/>. <see cref="ValueParseStatus.Empty"/> yields 5: the text holds no value
    /// at all, which no other outcome can accompany.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="status"/> is not a defined member.</exception>
    public static int GetSeverity(this ValueParseStatus status)
    {
        switch (status)
        {
            case ValueParseStatus.Ok:
                return 0;
            case ValueParseStatus.NonCanonical:
                return 1;
            case ValueParseStatus.Rounded:
                return 2;
            case ValueParseStatus.Clamped:
                return 3;
            case ValueParseStatus.Invalid:
                return 4;
            case ValueParseStatus.Empty:
                return 5;
            default:
                throw new ArgumentOutOfRangeException(nameof(status), status, "The value is not a ValueParseStatus member.");
        }
    }

    /// <summary>Returns the more severe of two statuses; <paramref name="first"/> wins a tie.</summary>
    /// <param name="first">The first status.</param>
    /// <param name="second">The second status.</param>
    /// <returns>The status with the higher <see cref="GetSeverity"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A status is not a defined member.</exception>
    public static ValueParseStatus MostSevere(this ValueParseStatus first, ValueParseStatus second)
    {
        return second.GetSeverity() > first.GetSeverity() ? second : first;
    }
}
