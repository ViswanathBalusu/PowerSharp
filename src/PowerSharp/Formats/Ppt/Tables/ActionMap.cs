// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>The <c>action</c> of an <c>InteractiveInfoAtom</c> ([MS-PPT] <c>InteractiveInfoActionEnum</c>).</summary>
internal enum PptAction : byte
{
    /// <summary><c>II_NoAction</c>.</summary>
    None = 0,

    /// <summary><c>II_MacroAction</c>.</summary>
    Macro = 1,

    /// <summary><c>II_RunProgramAction</c>.</summary>
    Program = 2,

    /// <summary><c>II_JumpAction</c>.</summary>
    Jump = 3,

    /// <summary><c>II_HyperlinkAction</c>.</summary>
    Hyperlink = 4,

    /// <summary><c>II_OLEAction</c>.</summary>
    Ole = 5,

    /// <summary><c>II_MediaAction</c>.</summary>
    Media = 6,

    /// <summary><c>II_CustomShowAction</c>.</summary>
    CustomShow = 7,
}

/// <summary>The <c>hyperlinkType</c> of an <c>InteractiveInfoAtom</c> ([MS-PPT] <c>LinkToEnum</c>).</summary>
internal enum PptLinkKind : byte
{
    /// <summary><c>LT_NextSlide</c>.</summary>
    NextSlide = 0,

    /// <summary><c>LT_PreviousSlide</c>.</summary>
    PreviousSlide = 1,

    /// <summary><c>LT_FirstSlide</c>.</summary>
    FirstSlide = 2,

    /// <summary><c>LT_LastSlide</c>.</summary>
    LastSlide = 3,

    /// <summary><c>LT_CustomShow</c>.</summary>
    CustomShow = 6,

    /// <summary><c>LT_SlideNumber</c>.</summary>
    Slide = 7,

    /// <summary><c>LT_Url</c>.</summary>
    Url = 8,

    /// <summary><c>LT_OtherPresentation</c>.</summary>
    Presentation = 9,

    /// <summary><c>LT_OtherFile</c>.</summary>
    File = 10,

    /// <summary><c>LT_Nil</c>.</summary>
    Nil = 0xFF,
}

/// <summary>The rows of the table of spec 22 section 5.6 whose action needs nothing but the atom.</summary>
internal static class ActionMap
{
    /// <summary>Maps the <c>jump</c> of a jump action.</summary>
    /// <param name="jump">An <c>InteractiveInfoJumpEnum</c>.</param>
    /// <returns>The link, or <see langword="null"/> for <c>II_NoJump</c> and unknown values.</returns>
    internal static Hyperlink? GetJump(byte jump)
    {
        return jump switch
        {
            1 => Hyperlink.NextSlide,
            2 => Hyperlink.PreviousSlide,
            3 => Hyperlink.FirstSlide,
            4 => Hyperlink.LastSlide,
            5 => Hyperlink.LastViewedSlide,
            6 => Hyperlink.EndShow,
            _ => null,
        };
    }

    /// <summary>Maps a hyperlink that names a slide by its place in the show.</summary>
    /// <param name="kind">The kind of the hyperlink.</param>
    /// <returns>The link, or <see langword="null"/> for the kinds that need the external hyperlink.</returns>
    internal static Hyperlink? GetRelativeSlide(PptLinkKind kind)
    {
        return kind switch
        {
            PptLinkKind.NextSlide => Hyperlink.NextSlide,
            PptLinkKind.PreviousSlide => Hyperlink.PreviousSlide,
            PptLinkKind.FirstSlide => Hyperlink.FirstSlide,
            PptLinkKind.LastSlide => Hyperlink.LastSlide,
            _ => null,
        };
    }
}
