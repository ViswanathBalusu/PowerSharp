// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Values;

/// <summary>Whether a codec accepts non-canonical forms (spec 04 section 3.5).</summary>
public enum ParseStrictness
{
    /// <summary>For reading documents: non-canonical forms are accepted and reported as <see cref="ValueParseStatus.NonCanonical"/> or <see cref="ValueParseStatus.Rounded"/>.</summary>
    Lenient = 0,

    /// <summary>For conformance checks: non-canonical forms are <see cref="ValueParseStatus.Invalid"/>.</summary>
    Strict = 1,
}
