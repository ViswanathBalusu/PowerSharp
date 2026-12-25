// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Chunking;

/// <summary>The part of a retrieval chunk that a diagram gives (spec 18 FR-SMA-304, spec 38 section 10).</summary>
internal static class SmartArtChunkText
{
    /// <summary>Returns one indented line per visible node.</summary>
    /// <param name="diagram">The diagram.</param>
    internal static string Get(SmartArtDiagram diagram)
    {
        return SmartArtTextScope.GetText(diagram, includeHidden: false);
    }
}
