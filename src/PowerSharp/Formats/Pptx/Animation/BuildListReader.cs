// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Animation;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>Reads the entries of <c>p:bldLst</c> (SR-ANI-120 to SR-ANI-124).</summary>
internal static class BuildListReader
{
    /// <summary>Reads an entry.</summary>
    /// <param name="element">The element. The entry refers to it, so it is not changed any more.</param>
    /// <param name="context">The read.</param>
    /// <param name="deep">Whether the templates are read too.</param>
    /// <returns>The entry, or <see langword="null"/> when the element is none; the list keeps such an element.</returns>
    public static BuildEntry? Read(XElement element, TimingReadContext context, bool deep = true)
    {
        if (element.Name.Namespace != TimingXml.P || element.Name.LocalName is not ("bldP" or "bldDgm" or "bldOleChart" or "bldGraphic") || context.Unsigned(element, TimingXml.ShapeId) is not { } shape)
        {
            return null;
        }

        uint group = context.Unsigned(element, "grpId") ?? 0;
        BuildEntry entry = element.Name.LocalName switch
        {
            "bldP" => ReadParagraphs(element, shape, group, context, deep),
            "bldDgm" => new LegacyDiagramBuild(shape, group) { Build = context.Enum<LegacyDiagramBuildKind>(element, "bld", TimingXml.LegacyDiagramBuilds) },
            "bldOleChart" => new OleChartBuild(shape, group) { Build = context.Enum<OleChartBuildKind>(element, "bld", TimingXml.ChartBuilds), AnimateBackground = context.Boolean(element, "animBg") },
            _ => ReadGraphic(element, shape, group, context),
        };
        entry.UiExpand = context.Boolean(element, "uiExpand");
        entry.ReadFrom = element;
        TimingXml.MarkItem(element);
        return entry;
    }

    private static ParagraphBuild ReadParagraphs(XElement element, uint shape, uint group, TimingReadContext context, bool deep)
    {
        var entry = new ParagraphBuild(shape, group)
        {
            Build = context.Enum<ParagraphBuildKind>(element, "build", TimingXml.ParagraphBuilds),
            Level = context.Unsigned(element, "bldLvl"),
            AnimateBackground = context.Boolean(element, "animBg"),
            AutoUpdateBackground = context.Boolean(element, "autoUpdateAnimBg"),
            Reverse = context.Boolean(element, "rev"),
            AutoAdvance = context.Time(element, "advAuto"),
        };
        if (deep)
        {
            foreach (XElement template in element.Element(TimingXml.TemplateList)?.Elements(TimingXml.P + "tmpl") ?? [])
            {
                if (template.Element(TimingXml.NodeList)?.Elements().FirstOrDefault() is { } node && TimeNodeReader.Read(node, context) is { } effect)
                {
                    TimingXml.MarkItem(template);
                    entry.Templates.Add(new ParagraphBuildTemplate(effect, context.Unsigned(template, "lvl")) { ReadFrom = template });
                }
            }
        }

        return entry;
    }

    private static GraphicBuild ReadGraphic(XElement element, uint shape, uint group, TimingReadContext context)
    {
        var entry = new GraphicBuild(shape, group);
        XElement? parts = element.Element(TimingXml.P + "bldSub")?.Elements().FirstOrDefault();
        if (parts?.Name == TimingXml.A + "bldChart")
        {
            entry.Chart = new ChartBuildProperties(context.Enum<ChartBuildKind>(parts, "bld", TimingXml.ChartBuilds), context.Boolean(parts, "animBg"));
        }
        else if (parts?.Name == TimingXml.A + "bldDgm")
        {
            entry.Diagram = new DiagramBuildProperties(context.Enum<DiagramBuildKind>(parts, "bld", TimingXml.DiagramBuilds), context.Boolean(parts, "rev"));
        }

        return entry;
    }
}
