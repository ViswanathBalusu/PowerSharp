// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.SmartArt;

/// <summary>Whether the cached drawing of a diagram still shows its content (spec 18 sections 3.4 and 6.9).</summary>
public enum SmartArtDrawingState
{
    /// <summary>The drawing is current.</summary>
    Fresh = 0,

    /// <summary>The diagram changed after the drawing was made.</summary>
    Stale = 1,

    /// <summary>There is no drawing.</summary>
    Absent = 2,
}

/// <summary>The changes of spec 18 section 6.9 that make a drawing stale.</summary>
internal enum SmartArtStaleReason
{
    NodeTree,
    Text,
    NodeFormatting,
    Definition,
    Reversal,
    BranchStyle,
    DiagramFormatting,
    FrameSize,
    ThemeFonts,
}
