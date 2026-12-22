// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Xps;

/// <summary>The encoding of the package thumbnail.</summary>
public enum ThumbnailFormat
{
    /// <summary>PNG.</summary>
    Png,

    /// <summary>JPEG.</summary>
    Jpeg,
}

/// <summary>The thumbnail of an XPS package (spec 28 section 3.3).</summary>
/// <param name="MaxLongEdge">The longest edge in pixels, 32 to 1024.</param>
/// <param name="Format">The encoding.</param>
public sealed record XpsThumbnailOptions(int MaxLongEdge = 256, ThumbnailFormat Format = ThumbnailFormat.Png)
{
    /// <summary>Checks the ranges.</summary>
    /// <exception cref="ArgumentException">A property is outside its range.</exception>
    public void Validate()
    {
        XpsExportOptions.Require(MaxLongEdge is >= 32 and <= 1024, nameof(MaxLongEdge), "The long edge is 32 to 1024 pixels.");
        XpsExportOptions.Require(Enum.IsDefined(Format), nameof(Format), "The format is not defined.");
    }
}
