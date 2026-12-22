// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Animation.TimingFixtures;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>The entries of <c>p:bldLst</c> (T20.08.06).</summary>
[TestClass]
[Requirement("SR-ANI-120")]
[Requirement("SR-ANI-121")]
[Requirement("SR-ANI-122")]
[Requirement("SR-ANI-123")]
[Requirement("SR-ANI-124")]
public sealed class BuildListReaderTests
{
    [TestMethod]
    [DataRow("whole", ParagraphBuildKind.Whole)]
    [DataRow("allAtOnce", ParagraphBuildKind.AllAtOnce)]
    [DataRow("p", ParagraphBuildKind.Paragraph)]
    [DataRow("cust", ParagraphBuildKind.Custom)]
    public void AParagraphBuild_IsRead(string token, ParagraphBuildKind kind)
    {
        ParagraphBuild build = Entry<ParagraphBuild>("<p:bldP spid=\"2\" grpId=\"5\" uiExpand=\"1\" build=\"" + token + "\" bldLvl=\"3\" animBg=\"1\" autoUpdateAnimBg=\"0\" rev=\"1\" advAuto=\"1000\"/>");

        Assert.AreEqual((2u, 5u, true), (build.ShapeId, build.GroupId, build.UiExpand));
        Assert.AreEqual((kind, 3u, true, false, true, 1000u), (build.Build, build.Level, build.AnimateBackground, build.AutoUpdateBackground, build.Reverse, build.AutoAdvance?.Milliseconds));
    }

    [TestMethod]
    public void WhatIsNotDeclared_IsNull()
    {
        ParagraphBuild build = Entry<ParagraphBuild>("<p:bldP spid=\"2\" grpId=\"0\"/>");

        Assert.AreEqual((null, null, null, null, null, null, null), (build.UiExpand, build.Build, build.Level, build.AnimateBackground, build.AutoUpdateBackground, build.Reverse, build.AutoAdvance));
        Assert.IsEmpty(build.Templates);
    }

    [TestMethod]
    public void Templates_HaveTheirLevelAndEffect()
    {
        ParagraphBuild build = Entry<ParagraphBuild>("<p:bldP spid=\"2\" grpId=\"0\"><p:tmplLst><p:tmpl lvl=\"2\"><p:tnLst><p:par><p:cTn presetID=\"7\"/></p:par></p:tnLst></p:tmpl><p:tmpl><p:tnLst><p:par><p:cTn presetID=\"8\"/></p:par></p:tnLst></p:tmpl></p:tmplLst></p:bldP>");

        CollectionAssert.AreEqual(new[] { (2u, 7), ((uint?)null, (int?)8) }, build.Templates.Select(static template => (template.Level, template.Effect.Timing.PresetId)).ToArray());
    }

    [TestMethod]
    [DataRow("allAtOnce", ChartBuildKind.AllAtOnce, OleChartBuildKind.AllAtOnce)]
    [DataRow("series", ChartBuildKind.Series, OleChartBuildKind.Series)]
    [DataRow("category", ChartBuildKind.Category, OleChartBuildKind.Category)]
    [DataRow("seriesEl", ChartBuildKind.SeriesElement, OleChartBuildKind.SeriesElement)]
    [DataRow("categoryEl", ChartBuildKind.CategoryElement, OleChartBuildKind.CategoryElement)]
    public void AChartBuild_IsRead(string token, ChartBuildKind kind, OleChartBuildKind oleKind)
    {
        Assert.AreEqual(new ChartBuildProperties(kind, false), Entry<GraphicBuild>("<p:bldGraphic spid=\"2\" grpId=\"0\"><p:bldSub><a:bldChart bld=\"" + token + "\" animBg=\"0\"/></p:bldSub></p:bldGraphic>").Chart);
        OleChartBuild build = Entry<OleChartBuild>("<p:bldOleChart spid=\"2\" grpId=\"0\" bld=\"" + token + "\" animBg=\"0\"/>");
        Assert.AreEqual((oleKind, false), (build.Build, build.AnimateBackground));
    }

    [TestMethod]
    [DataRow("allAtOnce", DiagramBuildKind.AllAtOnce)]
    [DataRow("one", DiagramBuildKind.One)]
    [DataRow("lvlOne", DiagramBuildKind.LevelOne)]
    [DataRow("lvlAtOnce", DiagramBuildKind.LevelAtOnce)]
    public void ADiagramBuild_IsRead(string token, DiagramBuildKind kind)
    {
        Assert.AreEqual(new DiagramBuildProperties(kind, true), Entry<GraphicBuild>("<p:bldGraphic spid=\"2\" grpId=\"0\"><p:bldSub><a:bldDgm bld=\"" + token + "\" rev=\"1\"/></p:bldSub></p:bldGraphic>").Diagram);
    }

    [TestMethod]
    public void AGraphicBuild_AsOne_HasNoParts()
    {
        GraphicBuild build = Entry<GraphicBuild>("<p:bldGraphic spid=\"2\" grpId=\"0\"><p:bldAsOne/></p:bldGraphic>");

        Assert.AreEqual((GraphicBuildMode.AsOne, null, null), (build.Mode, build.Chart, build.Diagram));
    }

    [TestMethod]
    public void TheLegacyDiagramBuilds_AreRead()
    {
        string[] tokens = ["whole", "depthByNode", "depthByBranch", "breadthByNode", "breadthByLvl", "cw", "cwIn", "cwOut", "ccw", "ccwIn", "ccwOut", "inByRing", "outByRing", "up", "down", "allAtOnce", "cust"];
        LegacyDiagramBuildKind[] kinds =
        [
            LegacyDiagramBuildKind.Whole, LegacyDiagramBuildKind.DepthByNode, LegacyDiagramBuildKind.DepthByBranch, LegacyDiagramBuildKind.BreadthByNode, LegacyDiagramBuildKind.BreadthByLevel,
            LegacyDiagramBuildKind.Clockwise, LegacyDiagramBuildKind.ClockwiseIn, LegacyDiagramBuildKind.ClockwiseOut, LegacyDiagramBuildKind.CounterClockwise, LegacyDiagramBuildKind.CounterClockwiseIn,
            LegacyDiagramBuildKind.CounterClockwiseOut, LegacyDiagramBuildKind.InByRing, LegacyDiagramBuildKind.OutByRing, LegacyDiagramBuildKind.Up, LegacyDiagramBuildKind.Down, LegacyDiagramBuildKind.AllAtOnce,
            LegacyDiagramBuildKind.Custom,
        ];
        string builds = "<p:bldLst>" + string.Concat(tokens.Select(static (token, i) => "<p:bldDgm spid=\"2\" grpId=\"" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\" bld=\"" + token + "\"/>")) + "</p:bldLst>";

        CollectionAssert.AreEqual(kinds, Read(string.Empty, builds).Timing.Builds.Cast<LegacyDiagramBuild>().Select(static build => build.Build!.Value).ToArray());
    }

    private static T Entry<T>(string xml)
        where T : BuildEntry
    {
        string builds = "<p:bldLst>" + xml + "</p:bldLst>";
        (SlideTiming timing, string codes) = Read(string.Empty, builds);
        Assert.AreEqual(string.Empty, codes);
        AssertWritten(string.Empty, builds);
        return (T)timing.Builds.Single();
    }
}
