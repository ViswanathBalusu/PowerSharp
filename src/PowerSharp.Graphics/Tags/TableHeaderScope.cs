// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Tags;

/// <summary>Which cells a header cell of a table describes (ISO 32000-2 Table 384, the <c>scope</c> attribute of HTML).</summary>
public enum TableHeaderScope
{
    /// <summary>The cells of its row.</summary>
    Row = 0,

    /// <summary>The cells of its column.</summary>
    Column = 1,

    /// <summary>The cells of its row and of its column.</summary>
    Both = 2,
}
