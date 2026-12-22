// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.RichText;

/// <summary>What a paragraph shows as its bullet.</summary>
public enum BulletKind
{
    /// <summary>No bullet (<c>a:buNone</c>).</summary>
    None = 0,

    /// <summary>A character (<c>a:buChar</c>).</summary>
    Character = 1,

    /// <summary>An automatic number (<c>a:buAutoNum</c>).</summary>
    AutoNumber = 2,

    /// <summary>A picture (<c>a:buBlip</c>).</summary>
    Picture = 3,
}
