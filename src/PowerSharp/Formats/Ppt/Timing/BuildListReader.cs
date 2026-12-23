// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Objects;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Timing;

/// <summary>Reads the builds of a page, the <c>BuildListContainer</c> (FR-PPT-201, T22.14.02), into the markup of <c>p:bldLst</c>.</summary>
/// <remarks>A build whose shape is not on the page is left out: it animates nothing.</remarks>
internal static class BuildListReader
{
    private const int BuildAtomLength = 16;

    /// <summary>Reads the builds.</summary>
    /// <param name="context">What the readers share.</param>
    /// <param name="record">The <c>BuildListContainer</c>.</param>
    /// <returns>The element, or <see langword="null"/> without builds.</returns>
    internal static XElement? Read(TimeRecordContext context, in RecordEntry record)
    {
        ArgumentNullException.ThrowIfNull(context);
        var builds = new List<XElement>();
        foreach (RecordEntry child in context.Reader.Children(record))
        {
            if (builds.Count >= context.Limits.MaxBuildEntries)
            {
                context.Fail(child, "more builds than the limits allow");
                return null;
            }

            if (TimeAtom.TryRead(context.Reader, context.Find(child, RecordType.BuildAtom), BuildAtomLength, out TimeAtom atom)
                && context.FindShape(atom.UInt32(8)) is { } shape
                && ReadBuild(context, child, shape) is { } build)
            {
                build.ReplaceAttributes(
                    new XAttribute(TimingXml.ShapeId, shape.Id),
                    TimingXml.Attribute("grpId", atom.UInt32(4)),
                    TimingXml.Attribute("uiExpand", atom.Byte(13) != 0 ? "1" : null),
                    build.Attributes().ToArray());
                builds.Add(build);
            }
        }

        return builds.Count == 0 ? null : new XElement(TimingXml.BuildList, builds);
    }

    private static XElement? ReadBuild(TimeRecordContext context, in RecordEntry record, Shape shape)
    {
        return (RecordType)record.Header.Type switch
        {
            RecordType.ParaBuild => ReadParagraphs(context, record, shape),
            RecordType.ChartBuild => ReadChart(context, record, shape),
            RecordType.DiagramBuild => ReadDiagram(context, record),
            _ => null,
        };
    }

    private static XElement ReadParagraphs(TimeRecordContext context, in RecordEntry record, Shape shape)
    {
        const uint AllAtOnce = 0;
        const uint ByLevel = 1;
        const uint Custom = 2;
        const uint Whole = 3;
        XElement build = TimingXml.Element("bldP");
        if (TimeAtom.TryRead(context.Reader, context.Find(record, RecordType.ParaBuildAtom), BuildAtomLength, out TimeAtom atom))
        {
            uint kind = atom.UInt32(0);
            build.SetAttributeValue("build", kind switch { AllAtOnce => "allAtOnce", ByLevel => "p", Custom => "cust", _ => null });
            build.SetAttributeValue("bldLvl", atom.UInt32(4) > 1 ? atom.UInt32(4) : null);

            // Some versions leave the flag out for a shape that is animated as a whole. PowerPoint then looks at the shape.
            bool isWhole = kind == Whole && atom.Byte(10) == 0 && shape is AutoShape text && TimingMaintenance.HasBackground(text);
            build.SetAttributeValue("animBg", atom.Byte(8) != 0 || isWhole ? "1" : null);
            build.SetAttributeValue("autoUpdateAnimBg", atom.Byte(10) != 0 ? "0" : null);
            build.SetAttributeValue("rev", atom.Byte(9) != 0 ? "1" : null);
            build.SetAttributeValue("advAuto", atom.Byte(11) != 0 ? atom.UInt32(12) : null);
        }

        XElement templates = new(TimingXml.TemplateList);
        uint level = 0;
        foreach (RecordEntry child in context.Reader.Children(record))
        {
            if (child.Header.Type == (ushort)RecordType.LevelInfoAtom && TimeAtom.TryRead(context.Reader, child, 4, out TimeAtom info))
            {
                level = info.UInt32(0);
            }
            else if (child.Header.Type == (ushort)RecordType.TimeExtTimeNodeContainer && ExtTimeNodeReader.Read(context, child, isSubEffect: true) is { } node)
            {
                templates.Add(TimingXml.Element("tmpl", level == 0 ? null : TimingXml.Attribute("lvl", level), new XElement(TimingXml.NodeList, node)));
            }
        }

        if (templates.HasElements)
        {
            build.Add(templates);
        }

        return build;
    }

    // Only a chart of Microsoft Graph is an OLE object; PowerPoint writes this build for its own charts and SmartArt graphics as well.
    private static XElement ReadChart(TimeRecordContext context, in RecordEntry record, Shape shape)
    {
        _ = TimeAtom.TryRead(context.Reader, context.Find(record, RecordType.ChartBuildAtom), 8, out TimeAtom atom);
        bool isRead = context.Find(record, RecordType.ChartBuildAtom) is { BodyLength: >= 8 };
        uint kind = isRead ? atom.UInt32(0) : 0;
        XAttribute? parts = kind is > 0 and < 5 ? TimingXml.Attribute("bld", TimingXml.ChartBuilds[kind]) : null;
        bool? background = isRead && kind != 0 ? atom.Byte(4) != 0 : null;
        if (shape is OleObjectFrame)
        {
            return TimingXml.Element("bldOleChart", parts, TimingXml.Attribute("animBg", background == true ? true : null));
        }

        return parts is null
            ? TimingXml.Element("bldGraphic", TimingXml.Element("bldAsOne"))
            : TimingXml.Element("bldGraphic", TimingXml.Element("bldSub", new XElement(TimingXml.A + "bldChart", parts, TimingXml.Attribute("animBg", background == false ? false : null))));
    }

    private static XElement ReadDiagram(TimeRecordContext context, in RecordEntry record)
    {
        return TimingXml.Element(
            "bldDgm",
            TimeAtom.TryRead(context.Reader, context.Find(record, RecordType.DiagramBuildAtom), 4, out TimeAtom atom) && atom.UInt32(0) is var kind and > 0
                && kind < TimingXml.LegacyDiagramBuilds.Length
                    ? TimingXml.Attribute("bld", TimingXml.LegacyDiagramBuilds[kind])
                    : null);
    }
}
