// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Values;

/// <summary>
/// The lexical forms a package uses for the simple types whose Strict and Transitional schemas differ: percentages
/// and <c>ST_OnOff</c> (spec 04 section 5.3). Readers choose the value from the conformance of the package (SR-CORE-041).
/// </summary>
public enum OoxmlValueSyntax
{
    /// <summary>ECMA-376 Transitional (and 1st-edition) content: percentages are integers or percent strings; "on" and "off" are valid.</summary>
    Transitional = 0,

    /// <summary>ECMA-376 Strict content: percentages are percent strings; "on" and "off" are not valid.</summary>
    Strict = 1,
}
