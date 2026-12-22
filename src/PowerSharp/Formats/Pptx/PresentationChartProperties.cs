// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Pictures;

namespace PowerSharp.Formats.Pptx;

/// <summary>The extension <c>p15:chartTrackingRefBased</c> of the presentation properties, <see cref="Presentation.ChartPropertiesFollowDataPoint"/> (SR-CHM-084, SR-DOM-105).</summary>
internal static class PresentationChartProperties
{
    private const string P15 = "http://schemas.microsoft.com/office/powerpoint/2012/main";
    private const string Prefix = "p15";
    private const string Name = "chartTrackingRefBased";

    private static readonly PptxAttributeOrder s_valOrder = new("val");

    /// <summary>Reads the extension.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the start tag of <c>p:ext</c>.</param>
    /// <param name="owner">The presentation.</param>
    internal static void Read(PptxReadContext context, PptxPartReader reader, object owner)
    {
        ImageSettingsMapping.ReadElement(
            context,
            reader,
            owner,
            Name,
            static (settings, values, text) => settings.ChartTrackingRefBased = values.TryParseBoolean(text, "p15:chartTrackingRefBased/@val", out bool value) && value,
            P15);
    }

    /// <summary>Writes the content of the extension.</summary>
    /// <param name="writer">The writer, in <c>p:ext</c>.</param>
    /// <param name="owner">The presentation.</param>
    internal static void Write(PptxXmlWriter writer, object owner)
    {
        writer.StartElement(Prefix, Name, s_valOrder);
        writer.WriteBoolean("val", ((Presentation)owner).Settings.ChartTrackingRefBased ?? false);
        writer.EndElement();
    }

    /// <summary>Tells whether the presentation has the extension.</summary>
    /// <param name="owner">The presentation.</param>
    /// <returns><see langword="true"/> when the value is declared.</returns>
    internal static bool IsPresent(object owner)
    {
        return ((Presentation)owner).Settings.ChartTrackingRefBased is not null;
    }
}
