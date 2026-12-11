// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// What sets a hyperlink off: a click or the pointer resting on the object (spec 07 section 4.12, FR-DOM-224). A shape holds one
/// link per trigger in <c>ClickAction</c> and <c>HoverAction</c>, a text run in <c>ClickHyperlink</c> and <c>HoverHyperlink</c>.
/// </summary>
public enum HyperlinkTrigger
{
    /// <summary>The link follows a click (<c>a:hlinkClick</c>).</summary>
    Click = 0,

    /// <summary>The link follows the pointer resting on the object (<c>a:hlinkHover</c> of a shape, <c>a:hlinkMouseOver</c> of a run).</summary>
    Hover,
}
