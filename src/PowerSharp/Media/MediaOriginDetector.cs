// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Media;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Shapes;

namespace PowerSharp.Media;

/// <summary>Reads the recording markup of a shape: <c>p15:isNarration</c> in the extension list of <c>p:nvPr</c> ([MS-PPTX] "Narration Extensions", <c>CT_IsNarration</c>, default false).</summary>
internal static class MediaOriginDetector
{
    private const string Extension = "{42D2F446-02D8-4167-A562-619A0277C38B}";
    private const string P15 = "http://schemas.microsoft.com/office/powerpoint/2012/main";

    internal static bool IsMarkedNarration(Shape shape)
    {
        Presentation? presentation = shape.Presentation ?? (shape.Tree?.Parent as SlideBase)?.HomePresentation;
        if (presentation is null
            || PageShapeReaders.FindHome(presentation, shape) is not { } home
            || !home.Readers.NonVisual.TryGetPreservation(shape, out NonVisualPreservation? kept))
        {
            return false;
        }

        foreach (PreservedPayload payload in kept.Application)
        {
            if (payload.Kind == PreservedKind.Extension && string.Equals(payload.ExtensionUri, Extension, StringComparison.OrdinalIgnoreCase))
            {
                XElement? marker = GraphicDataXml.Load(payload, null).Element(XName.Get("isNarration", P15));
                return marker?.Attribute("val")?.Value is "1" or "true";
            }
        }

        return false;
    }
}
