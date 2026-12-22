// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Draws an OLE object as its preview picture (<c>p:oleObj/p:pic</c>, else the picture of <c>mc:Fallback</c>), scaled to the frame (FR-SCN-231).
/// The object itself is never opened or run.
/// </summary>
internal sealed class OlePreviewEmitter : IElementPart
{
    public void Emit(ElementContext element)
    {
        if (element.Shape is not OleObjectFrame ole)
        {
            return;
        }

        if (ole.Preview is { } preview && (preview.Blip.Image is not null || preview.Blip.Link is not null))
        {
            FrameFallbackChain.DrawPicture(element, preview);
        }
        else if (!FrameFallbackChain.TryDraw(element))
        {
            element.Page.ReportOnce(PowerSharp.Diagnostics.DiagnosticDescriptors.ImageUndecodable, "preview " + element.Ref, element.Ref);
            MissingImageEmitter.Emit(element);
        }
    }
}
