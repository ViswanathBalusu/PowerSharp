// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats.Pptx;

/// <content>The options of saving SmartArt diagrams (spec 18 FR-SMA-208).</content>
public sealed partial record PptxSaveOptions
{
    /// <summary>
    /// Gets what is written as the cached drawing of a SmartArt diagram that was created or edited (spec 18 FR-SMA-208). The default is <see cref="SmartArtSavePolicy.Regenerate"/>.
    /// </summary>
    public SmartArtSavePolicy SmartArtDrawing { get; init; }
}
