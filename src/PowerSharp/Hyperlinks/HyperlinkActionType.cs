// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The kind of action a <see cref="Hyperlink"/> performs when it is clicked or hovered (spec 07 FR-DOM-222). Section 6.11 of
/// spec 07 maps each kind to the <c>action</c> attribute of <c>CT_Hyperlink</c> (ECMA-376 Part 1 section 20.1.2.2.23) and to
/// its relationship.
/// </summary>
public enum HyperlinkActionType
{
    /// <summary>No action: the hyperlink does nothing. The default.</summary>
    NoAction = 0,

    /// <summary>Opens a URL (<see cref="Hyperlink.Url"/>): an absolute or relative reference or a <c>mailto:</c> address.</summary>
    Url,

    /// <summary>Jumps to the first slide of the show (<c>ppaction://hlinkshowjump?jump=firstslide</c>).</summary>
    FirstSlide,

    /// <summary>Jumps to the previous slide (<c>jump=previousslide</c>).</summary>
    PreviousSlide,

    /// <summary>Jumps to the next slide (<c>jump=nextslide</c>).</summary>
    NextSlide,

    /// <summary>Jumps to the last slide of the show (<c>jump=lastslide</c>).</summary>
    LastSlide,

    /// <summary>Ends the slide show (<c>jump=endshow</c>).</summary>
    EndShow,

    /// <summary>Jumps to the slide that was shown last (<c>jump=lastslideviewed</c>).</summary>
    LastViewedSlide,

    /// <summary>Jumps to a slide of the presentation (<see cref="Hyperlink.TargetSlide"/>, <c>ppaction://hlinksldjump</c>).</summary>
    Slide,

    /// <summary>Starts a custom show (<c>ppaction://customshow?id=N&amp;return=true</c>).</summary>
    CustomShow,

    /// <summary>Opens a file (<see cref="Hyperlink.Path"/>, <c>ppaction://hlinkfile</c>).</summary>
    OpenFile,

    /// <summary>Opens another presentation (<see cref="Hyperlink.Path"/>, <c>ppaction://hlinkpres</c>), optionally at a slide.</summary>
    OpenPresentation,

    /// <summary>Starts or stops the media of the object (<c>ppaction://media</c>).</summary>
    StartStopMedia,

    /// <summary>Runs a macro (<see cref="Hyperlink.MacroName"/>, <c>ppaction://macro?name=M</c>); PowerSharp only stores the name.</summary>
    Macro,

    /// <summary>Runs a program (<see cref="Hyperlink.Path"/>, <c>ppaction://program</c>); PowerSharp never runs it.</summary>
    Program,

    /// <summary>Invokes a verb of the embedded OLE object (<see cref="Hyperlink.OleVerb"/>, <c>ppaction://ole?verb=N</c>).</summary>
    OleVerb,

    /// <summary>
    /// An action this version does not know. <see cref="Hyperlink.RawAction"/> and <see cref="Hyperlink.RawTarget"/> keep what
    /// the file said and are written back unchanged.
    /// </summary>
    Unknown,
}
