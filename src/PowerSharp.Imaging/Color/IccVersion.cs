// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Imaging;

/// <summary>The version of an ICC profile (ICC.1:2022 section 7.2.4).</summary>
/// <param name="Major">The major version: 2 or 4.</param>
/// <param name="Minor">The minor version.</param>
/// <param name="BugFix">The bug fix version.</param>
public readonly record struct IccVersion(int Major, int Minor, int BugFix)
{
    /// <summary>Returns <c>major.minor.bugfix</c>.</summary>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{BugFix}");
    }
}
