// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml.Linq;
using PowerSharp.Animation;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>Makes the elements of the build entries (SR-ANI-120 to SR-ANI-124). Templates are the matter of <see cref="TimingWriter"/>.</summary>
internal static class BuildListWriter
{
    /// <summary>Makes the element of an entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="templates">The list of its templates, or <see langword="null"/>.</param>
    /// <returns>The element.</returns>
    public static XElement Write(BuildEntry entry, XElement? templates)
    {
        XAttribute? shape = TimingXml.Attribute(TimingXml.ShapeId, entry.ShapeId);
        XAttribute? group = TimingXml.Attribute("grpId", entry.GroupId);
        XAttribute? expand = TimingXml.Attribute("uiExpand", entry.UiExpand);
        return entry switch
        {
            ParagraphBuild text => TimingXml.Element(
                "bldP",
                shape,
                group,
                expand,
                TimingXml.Attribute("build", text.Build is { } build ? TimingXml.ParagraphBuilds[(int)build] : null),
                TimingXml.Attribute("bldLvl", text.Level),
                TimingXml.Attribute("animBg", text.AnimateBackground),
                TimingXml.Attribute("autoUpdateAnimBg", text.AutoUpdateBackground),
                TimingXml.Attribute("rev", text.Reverse),
                TimingXml.Attribute("advAuto", text.AutoAdvance),
                templates),
            LegacyDiagramBuild diagram => TimingXml.Element("bldDgm", shape, group, expand, TimingXml.Attribute("bld", diagram.Build is { } build ? TimingXml.LegacyDiagramBuilds[(int)build] : null)),
            OleChartBuild chart => TimingXml.Element("bldOleChart", shape, group, expand, TimingXml.Attribute("bld", chart.Build is { } build ? TimingXml.ChartBuilds[(int)build] : null), TimingXml.Attribute("animBg", chart.AnimateBackground)),
            GraphicBuild graphic => TimingXml.Element("bldGraphic", shape, group, expand, WriteParts(graphic)),
            _ => throw new ArgumentException("There is no markup for a build entry of the type " + entry.GetType().Name + ".", nameof(entry)),
        };
    }

    private static XElement WriteParts(GraphicBuild graphic)
    {
        return graphic.Parts switch
        {
            ChartBuildProperties chart => TimingXml.Element("bldSub", new XElement(
                TimingXml.A + "bldChart",
                TimingXml.Attribute("bld", chart.Build is { } build ? TimingXml.ChartBuilds[(int)build] : null),
                TimingXml.Attribute("animBg", chart.AnimateBackground))),
            DiagramBuildProperties diagram => TimingXml.Element("bldSub", new XElement(
                TimingXml.A + "bldDgm",
                TimingXml.Attribute("bld", diagram.Build is { } build ? TimingXml.DiagramBuilds[(int)build] : null),
                TimingXml.Attribute("rev", diagram.Reverse))),
            _ => TimingXml.Element("bldAsOne"),
        };
    }
}
