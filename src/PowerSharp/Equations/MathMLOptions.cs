// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Equations;

/// <summary>The MathML that is written (chapter 19 section 6.5.1).</summary>
public enum MathMLProfile
{
    /// <summary>MathML Core, for HTML.</summary>
    Core = 0,

    /// <summary>MathML 4 with the elements and attributes beyond Core where they say more.</summary>
    Full = 1,
}

/// <summary>How MathML is written (chapter 19 section 3.5).</summary>
/// <param name="Profile">The profile.</param>
/// <param name="IncludeLatexAnnotation">Whether the LaTeX is kept in an <c>annotation</c> (FR-MTH-142).</param>
/// <param name="Display">Whether <c>display</c> follows the kind of the content; otherwise it is always <c>inline</c>.</param>
public sealed record MathMLWriteOptions(MathMLProfile Profile = MathMLProfile.Core, bool IncludeLatexAnnotation = true, bool Display = true)
{
    private readonly MathMLProfile _profile = Check(Profile);

    /// <summary>Gets the profile.</summary>
    public MathMLProfile Profile
    {
        get => _profile;
        init => _profile = Check(value);
    }

    private static MathMLProfile Check(MathMLProfile profile)
    {
        return Enum.IsDefined(profile) ? profile : throw new ArgumentOutOfRangeException(nameof(profile), profile, "The profile is not a defined value.");
    }
}

/// <summary>How MathML is read (chapter 19 section 3.5).</summary>
/// <param name="MaxLength">The greatest number of characters accepted.</param>
public sealed record MathMLReadOptions(int MaxLength = MathLimits.MaxMathMLLength)
{
    private readonly int _maxLength = CheckLength(MaxLength);

    /// <summary>Gets the greatest number of characters accepted.</summary>
    public int MaxLength
    {
        get => _maxLength;
        init => _maxLength = CheckLength(value);
    }

    private static int CheckLength(int length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1, nameof(MaxLength));
        return length;
    }
}
