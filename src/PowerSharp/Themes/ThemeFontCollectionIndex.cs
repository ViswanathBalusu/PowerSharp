// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Themes;

/// <summary>The theme font collection that a font reference names (<c>a:fontRef@idx</c>, spec 08 SR-THM-041).</summary>
public enum ThemeFontCollectionIndex
{
    /// <summary>No collection of the theme (<c>none</c>).</summary>
    None = 0,

    /// <summary>The major (heading) collection (<c>major</c>).</summary>
    Major = 1,

    /// <summary>The minor (body) collection (<c>minor</c>).</summary>
    Minor = 2,
}
