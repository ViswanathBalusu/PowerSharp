// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Shapes;

namespace PowerSharp.Formats.Pptx.Media;

/// <summary>
/// Recognizes a camera feed by the one published marker of it: the cameo placeholder type, <c>p232:phTypeExt/p232:type/p232:cameo</c> in the extension list of <c>p:ph</c> ([MS-PPTX] section 2.22,
/// <c>CT_PlaceholderTypeExtension</c>). No published markup marks a camera feed outside a placeholder.
/// </summary>
internal static class CameraFeedMapping
{
    internal const string Namespace = "http://schemas.microsoft.com/office/powerpoint/2023/02/main";

    internal static PreservedPayload? FindMarker(NonVisualPreservation preservation)
    {
        if (preservation.Placeholder.Payloads.IsDefaultOrEmpty)
        {
            return null;
        }

        return preservation.Placeholder.Payloads.FirstOrDefault(static payload => payload.Kind == PreservedKind.Extension && IsCameo(GraphicDataXml.Load(payload, null)));
    }

    private static bool IsCameo(XElement extension)
    {
        return extension.Element(XName.Get("phTypeExt", Namespace))?.Element(XName.Get("type", Namespace))?.Element(XName.Get("cameo", Namespace)) is not null;
    }
}
