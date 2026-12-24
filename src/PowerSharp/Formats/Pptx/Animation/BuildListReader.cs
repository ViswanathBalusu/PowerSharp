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
    public static BuildEntry? Read(TimingElement element, TimingReadContext context, bool deep = true)
    {
        if (element.Name.Namespace != TimingXml.P || element.Name.LocalName is not ("bldP" or "bldDgm" or "bldOleChart" or "bldGraphic") || context.Unsigned(element, TimingXml.ShapeId) is not { } shape)
        {
            return null;
        }

        uint group = context.Unsigned(element, TimingAttributes.GrpId) ?? 0;
        BuildEntry entry = element.Name.LocalName switch
        {
            "bldP" => ReadParagraphs(element, shape, group, context, deep),
            "bldDgm" => new LegacyDiagramBuild(shape, group) { Build = context.Enum<LegacyDiagramBuildKind>(element, TimingAttributes.Bld, TimingXml.LegacyDiagramBuilds) },
            "bldOleChart" => new OleChartBuild(shape, group) { Build = context.Enum<OleChartBuildKind>(element, TimingAttributes.Bld, TimingXml.ChartBuilds), AnimateBackground = context.Boolean(element, TimingAttributes.AnimBg) },
            _ => ReadGraphic(element, shape, group, context),
        };
        entry.UiExpand = context.Boolean(element, TimingAttributes.UiExpand);
        entry.ReadSource = element;
        element.MarkItem();
        return entry;
    }

    private static ParagraphBuild ReadParagraphs(TimingElement element, uint shape, uint group, TimingReadContext context, bool deep)
    {
        var entry = new ParagraphBuild(shape, group)
        {
            Build = context.Enum<ParagraphBuildKind>(element, TimingAttributes.Build, TimingXml.ParagraphBuilds),
            Level = context.Unsigned(element, TimingAttributes.BldLvl),
            AnimateBackground = context.Boolean(element, TimingAttributes.AnimBg),
            AutoUpdateBackground = context.Boolean(element, TimingAttributes.AutoUpdateAnimBg),
            Reverse = context.Boolean(element, TimingAttributes.Rev),
            AutoAdvance = context.Time(element, TimingAttributes.AdvAuto),
        };
        if (deep)
        {
            foreach (TimingElement template in element.Element(TimingXml.TemplateList)?.Elements(TimingNames.Tmpl) ?? default)
            {
                if (template.Element(TimingXml.NodeList)?.FirstChild is { } node && TimeNodeReader.Read(node, context) is { } effect)
                {
                    template.MarkItem();
                    entry.Templates.Add(new ParagraphBuildTemplate(effect, context.Unsigned(template, TimingAttributes.Lvl)) { ReadSource = template });
                }
            }
        }

        return entry;
    }

    private static GraphicBuild ReadGraphic(TimingElement element, uint shape, uint group, TimingReadContext context)
    {
        var entry = new GraphicBuild(shape, group);
        if (element.Element(TimingNames.BldSub)?.FirstChild is not { } parts)
        {
            return entry;
        }

        if (parts.Name == TimingXml.A + "bldChart")
        {
            entry.Chart = new ChartBuildProperties(context.Enum<ChartBuildKind>(parts, TimingAttributes.Bld, TimingXml.ChartBuilds), context.Boolean(parts, TimingAttributes.AnimBg));
        }
        else if (parts.Name == TimingXml.A + "bldDgm")
        {
            entry.Diagram = new DiagramBuildProperties(context.Enum<DiagramBuildKind>(parts, TimingAttributes.Bld, TimingXml.DiagramBuilds), context.Boolean(parts, TimingAttributes.Rev));
        }

        return entry;
    }
}
