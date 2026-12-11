// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// A Windows system color: one member for each of the 30 <c>ST_SystemColorVal</c> tokens (FR-CORE-138) plus
/// <see cref="Unknown"/>. Map members to and from the exact schema tokens with <see cref="ColorTokens"/>, not
/// with the member names. The default RGB values are the table of spec 04 section 6.11.
/// </summary>
public enum SystemColor
{
    /// <summary>The scroll bar gray area, token <c>scrollBar</c>.</summary>
    ScrollBar,

    /// <summary>The desktop background, token <c>background</c>.</summary>
    Background,

    /// <summary>The active window title bar, token <c>activeCaption</c>.</summary>
    ActiveCaption,

    /// <summary>The inactive window title bar, token <c>inactiveCaption</c>.</summary>
    InactiveCaption,

    /// <summary>The menu background, token <c>menu</c>.</summary>
    Menu,

    /// <summary>The window background, token <c>window</c>.</summary>
    Window,

    /// <summary>The window frame, token <c>windowFrame</c>.</summary>
    WindowFrame,

    /// <summary>The text in menus, token <c>menuText</c>.</summary>
    MenuText,

    /// <summary>The text in windows, token <c>windowText</c>.</summary>
    WindowText,

    /// <summary>The text in a title bar, token <c>captionText</c>.</summary>
    CaptionText,

    /// <summary>The active window border, token <c>activeBorder</c>.</summary>
    ActiveBorder,

    /// <summary>The inactive window border, token <c>inactiveBorder</c>.</summary>
    InactiveBorder,

    /// <summary>The background of multiple-document-interface applications, token <c>appWorkspace</c>.</summary>
    AppWorkspace,

    /// <summary>The background of selected items, token <c>highlight</c>.</summary>
    Highlight,

    /// <summary>The text of selected items, token <c>highlightText</c>.</summary>
    HighlightText,

    /// <summary>The face of three-dimensional elements and dialog boxes, token <c>btnFace</c>.</summary>
    ButtonFace,

    /// <summary>The shadow edge of three-dimensional elements, token <c>btnShadow</c>.</summary>
    ButtonShadow,

    /// <summary>The text of disabled items, token <c>grayText</c>.</summary>
    GrayText,

    /// <summary>The text on push buttons, token <c>btnText</c>.</summary>
    ButtonText,

    /// <summary>The text in an inactive title bar, token <c>inactiveCaptionText</c>.</summary>
    InactiveCaptionText,

    /// <summary>The highlight edge of three-dimensional elements, token <c>btnHighlight</c>.</summary>
    ButtonHighlight,

    /// <summary>The darkest shadow of three-dimensional elements, token <c>3dDkShadow</c>.</summary>
    ThreeDDarkShadow,

    /// <summary>The light edge of three-dimensional elements, token <c>3dLight</c>.</summary>
    ThreeDLight,

    /// <summary>The text of tooltips, token <c>infoText</c>.</summary>
    InfoText,

    /// <summary>The background of tooltips, token <c>infoBk</c>.</summary>
    InfoBackground,

    /// <summary>The color of a hot-tracked item, token <c>hotLight</c>.</summary>
    HotLight,

    /// <summary>The right side of the active title bar gradient, token <c>gradientActiveCaption</c>.</summary>
    GradientActiveCaption,

    /// <summary>The right side of the inactive title bar gradient, token <c>gradientInactiveCaption</c>.</summary>
    GradientInactiveCaption,

    /// <summary>The highlight of a flat-style menu item, token <c>menuHighlight</c>.</summary>
    MenuHighlight,

    /// <summary>The background of a flat-style menu bar, token <c>menuBar</c>.</summary>
    MenuBar,

    /// <summary>A token that is not an <c>ST_SystemColorVal</c> value; it has no schema token of its own.</summary>
    Unknown,
}
