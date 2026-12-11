// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// How a slide show is run (spec 07 section 4.14, FR-DOM-260, SR-DOM-100): the choice of <c>p:present</c>, <c>p:browse</c> and
/// <c>p:kiosk</c> in <c>p:showPr</c>. The scroll bar of <see cref="Browsed"/> and the restart interval of <see cref="Kiosk"/>
/// are separate settings of <see cref="SlideShowSettings"/>.
/// </summary>
public enum SlideShowMode
{
    /// <summary>A speaker presents the show full screen (<c>p:present</c>). The default.</summary>
    Presenter = 0,

    /// <summary>An individual browses the show in a window (<c>p:browse</c>).</summary>
    Browsed = 1,

    /// <summary>The show runs unattended in a loop and restarts after a pause (<c>p:kiosk</c>).</summary>
    Kiosk = 2,
}
