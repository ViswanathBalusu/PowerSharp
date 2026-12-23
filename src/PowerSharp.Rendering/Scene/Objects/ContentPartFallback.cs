// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

// A content part whose content is not modeled, ink that cannot be read among them, draws the fallback picture of its file (FR-MED-188).
internal sealed class ContentPartFallback : IElementPart
{
    internal static ContentPartFallback Instance { get; } = new();

    public void Emit(ElementContext element)
    {
        if (!FrameFallbackChain.TryDraw(element))
        {
            ContributorIsolation.Report(element, "unknown content", exception: null);
            MissingPartBox.Emit(element);
        }
    }
}
