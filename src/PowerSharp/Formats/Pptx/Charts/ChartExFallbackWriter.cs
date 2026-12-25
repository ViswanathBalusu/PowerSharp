// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes what applications show that do not know extended charts, as <see cref="ChartSaveOptions.ExtendedFallback"/> says (SR-CHM-012, SR-CHM-013).</summary>
internal sealed class ChartExFallbackWriter : IFallbackGenerator
{
    /// <summary>The resolution that pictures of charts are asked for.</summary>
    public const int PictureDotsPerInch = 192;

    /// <summary>Gets or sets what is written.</summary>
    public ExtendedChartFallback Policy { get; set; } = ChartSaveOptions.Default.ExtendedFallback;

    /// <summary>Gets or sets what adds a picture of a chart to the part that is written and gives its relationship, or <see langword="null"/> when the save has no chart snapshot service.</summary>
    public Func<ChartFrame, string?>? AddPicture { get; set; }

    /// <summary>Returns whether a frame gets another fallback than the one that was read, although nothing changed.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="policy">The option.</param>
    /// <returns><see langword="true"/> when the page must be written.</returns>
    public static bool Replaces(ChartFrame frame, ExtendedChartFallback policy)
    {
        return frame.ChartKind == ChartKind.Extended && policy is (ExtendedChartFallback.Snapshot or ExtendedChartFallback.Placeholder);
    }

    /// <inheritdoc/>
    public bool MustWrite(ShapeWriteServices services, Shape shape)
    {
        return shape is ChartFrame frame
            && (Replaces(frame, Policy) || frame.IsFallbackRedacted || (frame.ChartKind == ChartKind.Extended && Policy == ExtendedChartFallback.SnapshotWhenChanged && ChartDirtyTracker.IsChanged(frame)));
    }

    /// <inheritdoc/>
    public bool WriteFallback(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (shape is not ChartFrame { ChartKind: ChartKind.Extended } frame)
        {
            return false;
        }

        if (frame.IsFallbackRedacted && Policy != ExtendedChartFallback.Placeholder)
        {
            // Whatever the option says, the picture that was read shows what was masked.
            if (!TryWritePicture(services, frame))
            {
                ChartExPlaceholder.Write(services, frame);
            }

            return true;
        }

        switch (Policy)
        {
            case ExtendedChartFallback.Placeholder:
                ChartExPlaceholder.Write(services, frame);
                return true;
            case ExtendedChartFallback.Snapshot:
            case ExtendedChartFallback.SnapshotWhenChanged when frame.ChartIfRead?.IsChanged == true || IsResized(services, frame):
                if (TryWritePicture(services, frame))
                {
                    return true;
                }

                ReportKept(services, frame);
                return false;
            default:
                return false;
        }
    }

    /// <inheritdoc/>
    public bool NeedsFallback(Shape shape)
    {
        return shape is ChartFrame { ChartKind: ChartKind.Extended };
    }

    /// <inheritdoc/>
    public void WriteMissingFallback(ShapeWriteServices services, Shape shape)
    {
        WriteNew(services, (ChartFrame)shape);
    }

    /// <summary>Writes the fallback of a frame that has none.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="frame">The frame.</param>
    public void WriteNew(ShapeWriteServices services, ChartFrame frame)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(frame);
        if (Policy is ExtendedChartFallback.Snapshot or ExtendedChartFallback.SnapshotWhenChanged)
        {
            if (TryWritePicture(services, frame))
            {
                return;
            }

            ReportKept(services, frame);
        }

        ChartExPlaceholder.Write(services, frame);
    }

    /// <summary>Writes <c>p:cNvPr</c> with the identity of the frame, which its fallback shares (SR-CHM-014).</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="frame">The frame.</param>
    internal static void WriteIdentity(PptxXmlWriter writer, ChartFrame frame)
    {
        writer.StartElement("p", "cNvPr");
        writer.WriteInt64("id", frame.Id);
        writer.WriteAttribute("name", OoxmlValues.EncodeXstring(frame.Name));
        if (frame.AltText is { } description)
        {
            writer.WriteAttribute("descr", OoxmlValues.EncodeXstring(description));
        }

        if (frame.IsHidden)
        {
            writer.WriteBoolean("hidden", true);
        }

        writer.EndElement();
    }

    /// <summary>Writes <c>p:spPr</c> with the transform of the frame and a rectangle.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="frame">The frame.</param>
    internal static void WriteProperties(ShapeWriteServices services, ChartFrame frame)
    {
        PptxXmlWriter writer = services.Writer;
        writer.StartElement("p", "spPr");
        if (frame.DeclaredTransform is { } transform)
        {
            TransformWriter.Write(services, "a", "xfrm", frame, transform);
        }

        writer.StartElement("a", "prstGeom");
        writer.WriteAttribute("prst", "rect");
        WriteEmpty(writer, "a", "avLst");
        writer.EndElement();
        writer.EndElement();
    }

    /// <summary>Writes an element without content.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="prefix">The prefix.</param>
    /// <param name="name">The local name.</param>
    internal static void WriteEmpty(PptxXmlWriter writer, string prefix, string name)
    {
        writer.StartElement(prefix, name);
        writer.EndElement();
    }

    private bool TryWritePicture(ShapeWriteServices services, ChartFrame frame)
    {
        if (AddPicture?.Invoke(frame) is not { } relationship)
        {
            return false;
        }

        PptxXmlWriter writer = services.Writer;
        writer.StartElement("p", "pic");
        writer.StartElement("p", "nvPicPr");
        WriteIdentity(writer, frame);
        writer.StartElement("p", "cNvPicPr");
        writer.StartElement("a", "picLocks");
        writer.WriteBoolean("noChangeAspect", true);
        writer.EndElement();
        writer.EndElement();
        WriteEmpty(writer, "p", "nvPr");
        writer.EndElement();
        writer.StartElement("p", "blipFill");
        writer.StartElement("a", "blip");
        writer.Writer.WriteAttributeString("embed", OoxmlNamespaces.RelationshipsTransitional, relationship);
        writer.EndElement();
        writer.StartElement("a", "stretch");
        WriteEmpty(writer, "a", "fillRect");
        writer.EndElement();
        writer.EndElement();
        WriteProperties(services, frame);
        writer.EndElement();
        return true;
    }

    // A picture of another size would be distorted. A frame that only moved, or has another name, keeps its picture, which gets those edits.
    private static bool IsResized(ShapeWriteServices services, ChartFrame frame)
    {
        return services.State.Transforms is { } transforms
            && transforms.TryGetEntry(frame, out ShapeTransformTable.Entry? entry)
            && entry.Transform?.Extent != entry.ReadTransform?.Extent;
    }

    // Once for each chart and save (SR-CHM-013).
    private static void ReportKept(ShapeWriteServices services, ChartFrame frame)
    {
        services.Writer.Scope.Diagnostics.Report(
            DiagnosticDescriptors.ExtendedFallbackRetained,
            new DiagnosticLocation(PartName: services.Writer.PartName, XmlPath: "mc:AlternateContent/mc:Fallback"),
            deduplicationKey: "chartEx:" + frame.Id.ToString(CultureInfo.InvariantCulture));
    }
}
