// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Writes chart frames: the graphic data as it was read, and <c>mc:AlternateContent</c> around every extended chart (SR-CHM-012). The saver refuses a chart that needs a new chart part before it writes anything (T16.06).
/// </summary>
internal sealed class ChartFrameWriter
{
    private const string MceUri = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private readonly KeptGraphicData<ChartPartSet> _kept;
    private readonly bool _isCanonical;
    private readonly ChartExFallbackWriter _fallback = new();

    // The relationships of new charts, by their frames.
    private readonly Dictionary<Shape, string> _written = new(ReferenceEqualityComparer.Instance);

    /// <summary>Initializes the writer of one page.</summary>
    /// <param name="kept">The graphic data that was read.</param>
    /// <param name="isCanonical">Whether the write is a hash of the page.</param>
    public ChartFrameWriter(KeptGraphicData<ChartPartSet> kept, bool isCanonical)
    {
        _kept = kept;
        _isCanonical = isCanonical;
    }

    /// <summary>Gets the writer of the fallbacks.</summary>
    public ChartExFallbackWriter Fallback => _fallback;

    /// <summary>Names the part that was written for a new chart.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="relationshipId">The relationship of the page to the part.</param>
    public void SetWritten(ChartFrame frame, string relationshipId)
    {
        _written[frame] = relationshipId;
    }

    /// <summary>Registers the writer.</summary>
    /// <param name="seams">The seams of the shape-tree write.</param>
    public void Register(ShapeTreeWriteSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        ShapeChildWriter? data = seams.GraphicData;
        seams.GraphicData = data is null ? WriteGraphicData : (services, shape) => data(services, shape) || WriteGraphicData(services, shape);
        if (!_isCanonical)
        {
            _ = seams.FallbackGenerators.Register(ShapeKind.Chart, _fallback);
            ShapeChildWriter? element = seams.Element;
            seams.Element = element is null ? WriteBlock : (services, shape) => element(services, shape) || WriteBlock(services, shape);
        }
    }

    private bool WriteGraphicData(ShapeWriteServices services, Shape shape)
    {
        if (shape is not ChartFrame frame)
        {
            return false;
        }

        if (_kept.TryGet(shape, out PreservedPayload? payload, out _))
        {
            services.WritePayload(payload);
            return true;
        }

        string? relationship = _written.GetValueOrDefault(frame);
        if (!_isCanonical && relationship is null)
        {
            return false;
        }

        services.Writer.StartElement("a", "graphicData");
        services.Writer.WriteAttribute("uri", frame.GraphicDataUri);
        if (relationship is not null)
        {
            XmlWriter xml = services.Writer.Writer;
            bool isExtended = frame.ChartKind == ChartKind.Extended;
            xml.WriteStartElement(isExtended ? "cx" : "c", "chart", isExtended ? ChartExNamespaces.Cx : ChartExNamespaces.C);
            xml.WriteAttributeString("r", "id", PptxNames.Relationships, relationship);
            xml.WriteEndElement();
        }
        services.Writer.EndElement();
        return true;
    }

    // A frame with an extended chart that the file has without a block.
    private bool WriteBlock(ShapeWriteServices services, Shape shape)
    {
        if (shape is not ChartFrame { ChartKind: ChartKind.Extended } frame || shape.AlternateContent is not null)
        {
            return false;
        }

        (string prefix, string namespaceUri) = ChartExNamespaces.GetRequired(frame.Chart.PlotArea.GroupList.OfType<ExtendedChartGroup>().FirstOrDefault()?.Layout);
        XmlWriter xml = services.Writer.Writer;
        xml.WriteStartElement("mc", "AlternateContent", MceUri);
        xml.WriteStartElement("mc", "Choice", MceUri);
        xml.WriteAttributeString("xmlns", prefix, XNamespace.Xmlns.NamespaceName, namespaceUri);
        xml.WriteAttributeString("Requires", prefix);
        ShapeTreeWriter.WriteGraphicFrame(services, frame);
        xml.WriteEndElement();
        xml.WriteStartElement("mc", "Fallback", MceUri);
        _fallback.WriteNew(services, frame);
        xml.WriteEndElement();
        xml.WriteEndElement();
        return true;
    }
}
