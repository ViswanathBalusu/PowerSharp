// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Fonts;

/// <summary>
/// A caller rule that replaces one font family by another (spec 12 section 3.3, FR-LYT-065, FR-LYT-396). Rules apply in the order
/// of <see cref="FontOptions.SubstitutionRules"/>, before the built-in substitution table.
/// </summary>
/// <remarks>
/// The record is immutable and validated on construction: both families are checked when the record is created and when a
/// <c>with</c> expression changes them. Family names match ignoring case and leading and trailing spaces (FR-LYT-063); the
/// stored text is not changed.
/// </remarks>
/// <param name="SourceFamily">The family to replace. It must not be empty or white space or contain a control character.</param>
/// <param name="TargetFamily">The family that replaces it. It must not be empty or white space or contain a control character.</param>
/// <param name="Condition">When the rule applies. The default is <see cref="FontSubstitutionCondition.WhenMissing"/>.</param>
public sealed record FontSubstitutionRule(
    string SourceFamily,
    string TargetFamily,
    FontSubstitutionCondition Condition = FontSubstitutionCondition.WhenMissing)
{
    /// <summary>Gets the family to replace.</summary>
    public string SourceFamily
    {
        get;
        init => field = FontValidation.RequireFamily(value, nameof(SourceFamily));
    } = FontValidation.RequireFamily(SourceFamily, nameof(SourceFamily));

    /// <summary>Gets the family that replaces <see cref="SourceFamily"/>.</summary>
    public string TargetFamily
    {
        get;
        init => field = FontValidation.RequireFamily(value, nameof(TargetFamily));
    } = FontValidation.RequireFamily(TargetFamily, nameof(TargetFamily));

    /// <summary>Gets when the rule applies. It must be a member of <see cref="FontSubstitutionCondition"/>.</summary>
    public FontSubstitutionCondition Condition
    {
        get;
        init => field = RequireCondition(value, nameof(Condition));
    } = RequireCondition(Condition, nameof(Condition));

    private static FontSubstitutionCondition RequireCondition(FontSubstitutionCondition value, string propertyName)
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(
                propertyName,
                (int)value,
                FormattableString.Invariant($"The condition must be WhenMissing or Always, but is {(int)value}."));
        }

        return value;
    }
}
