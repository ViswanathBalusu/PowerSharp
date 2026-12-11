// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// Which color a hyperlinked text run takes (spec 07 FR-DOM-227): the <c>ahyp:hlinkClr@val</c> extension of the hyperlink
/// ([MS-ODRAWXML] 2.35). Without the extension a hyperlink uses the hyperlink color of the theme.
/// </summary>
public enum HyperlinkColorSource
{
    /// <summary>The hyperlink color of the theme (<c>val="hlink"</c>). The default.</summary>
    Theme = 0,

    /// <summary>The color of the text itself (<c>val="tx"</c>).</summary>
    Text,
}
