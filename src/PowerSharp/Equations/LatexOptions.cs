// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Equations;

/// <summary>Where the body of a large operator written without braces ends (chapter 19 section 3.5, FR-MTH-118).</summary>
public enum NaryBodyRule
{
    /// <summary>At the next top-level relation or binary operator, or the end of the group.</summary>
    UntilRelationOrBinary = 0,
}

/// <summary>How LaTeX is read (chapter 19 section 3.5).</summary>
/// <param name="AllowUnknownCommandsAsText">Whether an unknown command becomes normal text instead of an error.</param>
/// <param name="MaxLength">The greatest number of characters accepted.</param>
/// <param name="NaryBody">Where the body of a large operator without braces ends.</param>
public sealed record LatexReadOptions(
    bool AllowUnknownCommandsAsText = false,
    int MaxLength = 65536,
    NaryBodyRule NaryBody = NaryBodyRule.UntilRelationOrBinary)
{
    private readonly int _maxLength = CheckLength(MaxLength);
    private readonly NaryBodyRule _naryBody = CheckRule(NaryBody);

    /// <summary>Gets the greatest number of characters accepted.</summary>
    public int MaxLength
    {
        get => _maxLength;
        init => _maxLength = CheckLength(value);
    }

    /// <summary>Gets where the body of a large operator without braces ends.</summary>
    public NaryBodyRule NaryBody
    {
        get => _naryBody;
        init => _naryBody = CheckRule(value);
    }

    private static int CheckLength(int length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1, nameof(MaxLength));
        return length;
    }

    private static NaryBodyRule CheckRule(NaryBodyRule rule)
    {
        return Enum.IsDefined(rule) ? rule : throw new ArgumentOutOfRangeException(nameof(rule), rule, "The rule is not a defined value.");
    }
}

/// <summary>How LaTeX is written (chapter 19 section 3.5).</summary>
/// <param name="AlwaysBrace">Whether every argument is braced; otherwise an argument of one letter, digit or symbol is written bare.</param>
/// <param name="UseUnicodeSymbols">Whether symbol characters stay as they are instead of becoming commands.</param>
public sealed record LatexWriteOptions(bool AlwaysBrace = true, bool UseUnicodeSymbols = false);
