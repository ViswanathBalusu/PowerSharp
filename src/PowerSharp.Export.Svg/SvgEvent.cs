// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Svg;

/// <summary>
/// The event attributes of SVG that a handler can be set for (spec 29 FR-SVG-088): the 19 of SVG 1.1 section 18, written on the shape group as the
/// attribute of the same name in lower case (<see cref="OnClick"/> is <c>onclick</c>). Handlers are code, so they are written only when the export
/// has <c>AllowEventAttributes</c> and only when a callback of the typed API set them through <see cref="SvgShapeContext.SetEventHandler"/> (FR-SVG-089).
/// </summary>
/// <remarks>
/// The legacy SVG 1.1 names are kept for the <see cref="SvgProfile.Svg2"/> profile too, although HTML-style names such as <c>onfocus</c> are the modern
/// equivalent of <see cref="OnFocusIn"/> (spec 29 open question 7).
/// </remarks>
public enum SvgEvent
{
    /// <summary>The element receives focus: <c>onfocusin</c>.</summary>
    OnFocusIn = 0,

    /// <summary>The element loses focus: <c>onfocusout</c>.</summary>
    OnFocusOut = 1,

    /// <summary>The element is activated by a click, a key or another device: <c>onactivate</c>.</summary>
    OnActivate = 2,

    /// <summary>The pointer is clicked on the element: <c>onclick</c>.</summary>
    OnClick = 3,

    /// <summary>A pointer button goes down on the element: <c>onmousedown</c>.</summary>
    OnMouseDown = 4,

    /// <summary>A pointer button goes up on the element: <c>onmouseup</c>.</summary>
    OnMouseUp = 5,

    /// <summary>The pointer moves onto the element: <c>onmouseover</c>.</summary>
    OnMouseOver = 6,

    /// <summary>The pointer moves over the element: <c>onmousemove</c>.</summary>
    OnMouseMove = 7,

    /// <summary>The pointer moves off the element: <c>onmouseout</c>.</summary>
    OnMouseOut = 8,

    /// <summary>The element is loaded: <c>onload</c>.</summary>
    OnLoad = 9,

    /// <summary>The element is unloaded: <c>onunload</c>.</summary>
    OnUnload = 10,

    /// <summary>Loading was aborted: <c>onabort</c>.</summary>
    OnAbort = 11,

    /// <summary>Loading failed: <c>onerror</c>.</summary>
    OnError = 12,

    /// <summary>The viewport is resized: <c>onresize</c>.</summary>
    OnResize = 13,

    /// <summary>The viewport is scrolled: <c>onscroll</c>.</summary>
    OnScroll = 14,

    /// <summary>The viewport is zoomed: <c>onzoom</c>.</summary>
    OnZoom = 15,

    /// <summary>An animation begins: <c>onbegin</c>.</summary>
    OnBegin = 16,

    /// <summary>An animation ends: <c>onend</c>.</summary>
    OnEnd = 17,

    /// <summary>An animation repeats: <c>onrepeat</c>.</summary>
    OnRepeat = 18,
}
