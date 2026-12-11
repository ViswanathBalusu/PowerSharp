// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The type of a placeholder (<c>p:ph@type</c>, <c>ST_PlaceholderType</c> of ECMA-376 part 1 section 19.7, spec 07 section 4.6,
/// FR-DOM-100, SR-DOM-031). The 16 members before <see cref="Unknown"/> map one to one to the schema tokens. A token that is
/// not in the schema, such as the <c>cameo</c> extension of [MS-PPTX] 2.22, reads as <see cref="Unknown"/> and
/// <see cref="Placeholder.TypeToken"/> keeps its spelling (FR-DOM-111). The values are stable: they appear in diagnostics, in
/// the JSON of agent views and in test expectations.
/// </summary>
public enum PlaceholderType
{
    /// <summary>A content placeholder (<c>obj</c>); the schema default when <c>type</c> is absent.</summary>
#pragma warning disable CA1720 // Object is the member name of spec 07 section 3.4 (PlaceholderType.Object); it mirrors the obj token.
    Object = 0,
#pragma warning restore CA1720

    /// <summary>A title (<c>title</c>).</summary>
    Title = 1,

    /// <summary>A body of text (<c>body</c>).</summary>
    Body = 2,

    /// <summary>A centered title (<c>ctrTitle</c>), the title of a title slide.</summary>
    CenteredTitle = 3,

    /// <summary>A subtitle (<c>subTitle</c>).</summary>
    Subtitle = 4,

    /// <summary>A date and time (<c>dt</c>).</summary>
    DateTime = 5,

    /// <summary>A slide number (<c>sldNum</c>).</summary>
    SlideNumber = 6,

    /// <summary>A footer (<c>ftr</c>).</summary>
    Footer = 7,

    /// <summary>A header (<c>hdr</c>), on notes and handouts.</summary>
    Header = 8,

    /// <summary>A chart (<c>chart</c>).</summary>
    Chart = 9,

    /// <summary>A table (<c>tbl</c>).</summary>
    Table = 10,

    /// <summary>A clip art picture (<c>clipArt</c>).</summary>
    ClipArt = 11,

    /// <summary>A diagram, such as a SmartArt graphic (<c>dgm</c>).</summary>
    Diagram = 12,

    /// <summary>A media clip (<c>media</c>).</summary>
    Media = 13,

    /// <summary>The image of a slide on a notes page (<c>sldImg</c>).</summary>
    SlideImage = 14,

    /// <summary>A picture (<c>pic</c>).</summary>
    Picture = 15,

    /// <summary>A token that is not in the schema; <see cref="Placeholder.TypeToken"/> keeps its spelling.</summary>
    Unknown = 16,
}
