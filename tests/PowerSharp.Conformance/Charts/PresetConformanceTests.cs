// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Charts;

/// <summary>T16.18.08: a new chart of every type is valid, and files with groups that the rules for editing do not allow stay as they are. The packages are made here (corpus/charts/combinations).</summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-CHM-017")]
public sealed class PresetConformanceTests
{
    private static readonly XNamespace s_c = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    public static IEnumerable<object[]> Types => ChartTypes.All.Where(static type => type is not (ChartType.Combination or ChartType.Unknown)).Select(static type => new object[] { type });

    [TestMethod]
    [DynamicData(nameof(Types))]
    [Requirement("FR-CHM-236")]
    public void ANewChart_IsValid(ChartType type)
    {
        using Presentation presentation = New(type);

        SchemaAssert.Valid(ChartScenarios.ToPrintedSchema(ChartScenarios.Save(presentation)), message: type.ToString());
    }

    // Each has a group more than the rules R1, R4 and R7 of spec 16 section 6.5 allow.
    [TestMethod]
    [DataRow("a 3D group beside a 2D one", "Mixed2DAnd3D")]
    [DataRow("a pie beside columns", "AxesNotCombinable")]
    [DataRow("a third pair of axes", "TooManyAxisGroups")]
    [Requirement("FR-CHM-245")]
    public void AForbiddenCombination_IsReadAndKept(string combination, string rule)
    {
        byte[] file = Combine(combination);
        SchemaAssert.Valid(file, message: combination);

        using var presentation = Presentation.Load(new MemoryStream(file));
        Chart chart = ChartScenarios.ChartOf(presentation);
        Assert.IsTrue(chart.IsReadable);
        Assert.HasCount(combination == "a third pair of axes" ? 3 : 2, chart.PlotArea.Groups);
        Assert.IsEmpty(presentation.LoadDiagnostics.Entries.Where(static item => item.Code.Value.StartsWith("PS16", StringComparison.Ordinal)));

        CollectionAssert.AreEqual(ReadPart(file), ReadPart(ChartScenarios.Save(presentation)), "an unchanged chart keeps its part");
        StringAssert.Contains(presentation.Describe(new DescribeOptions(DetailLevel.Full)).ToJson(), "combinationRule:" + rule);
        Assert.DoesNotContain("combinationRule:", presentation.Describe(new DescribeOptions(DetailLevel.Content)).ToJson());

        // An edit elsewhere in the chart writes the part again, with all groups and axes.
        _ = chart.SetTitle("Edited");
        XElement edited = ChartScenarios.ReadChart(ChartScenarios.Save(presentation));
        XElement original = ReadRoot(file);
        CollectionAssert.AreEqual(Names(original), Names(edited));
    }

    private static string[] Names(XElement root)
    {
        return [.. root.Descendants(s_c + "plotArea").Single().Elements().Select(static element => element.Name.LocalName + " " + string.Join(' ', element.Elements(s_c + "axId").Select(static id => id.Attribute("val")!.Value)))];
    }

    private static Presentation New(ChartType type)
    {
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.Name == "Blank")).Shapes.Shapes.AddChart(type, new Rect2D(Length.FromPoints(0), Length.FromPoints(0), Length.FromPoints(400), Length.FromPoints(300)));
        return presentation;
    }

    // Puts the groups of other new charts into the plot area of columns.
    private static byte[] Combine(string combination)
    {
        byte[] file = Save(ChartType.ClusteredColumn);
        XElement root = ReadRoot(file);
        XElement plot = root.Descendants(s_c + "plotArea").Single();
        switch (combination)
        {
            case "a 3D group beside a 2D one":
                XElement solids = GetGroup(ChartType.ClusteredColumn3D);
                solids.Elements(s_c + "axId").Remove();
                solids.Add(plot.Element(s_c + "barChart")!.Elements(s_c + "axId"));
                AddGroup(plot, solids);
                break;
            case "a pie beside columns":
                AddGroup(plot, GetGroup(ChartType.Pie));
                break;
            default:
                AddWithAxes(plot, ChartType.Line, 1000);
                AddWithAxes(plot, ChartType.Area, 2000);
                break;
        }

        // Every series has an index of its own.
        int index = 0;
        foreach (XElement series in plot.Descendants(s_c + "ser"))
        {
            series.Element(s_c + "idx")!.SetAttributeValue("val", index);
            series.Element(s_c + "order")!.SetAttributeValue("val", index++);
        }

        return Replace(file, root);
    }

    private static void AddWithAxes(XElement plot, ChartType type, int offset)
    {
        XElement other = ReadRoot(Save(type)).Descendants(s_c + "plotArea").Single();
        foreach (XAttribute id in other.Descendants().Where(static element => element.Name == s_c + "axId" || element.Name == s_c + "crossAx").Attributes("val"))
        {
            id.Value = ((long)id % 1000 + offset).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        AddGroup(plot, other.Elements().Single(IsGroup));
        plot.Elements().Last(IsAxis).AddAfterSelf(other.Elements().Where(IsAxis));
    }

    private static void AddGroup(XElement plot, XElement group)
    {
        plot.Elements().Last(IsGroup).AddAfterSelf(group);
    }

    private static XElement GetGroup(ChartType type)
    {
        return ReadRoot(Save(type)).Descendants(s_c + "plotArea").Single().Elements().Single(IsGroup);
    }

    private static bool IsGroup(XElement element)
    {
        return element.Name.LocalName.EndsWith("Chart", StringComparison.Ordinal);
    }

    private static bool IsAxis(XElement element)
    {
        return element.Name.LocalName.EndsWith("Ax", StringComparison.Ordinal);
    }

    private static byte[] Save(ChartType type)
    {
        using Presentation presentation = New(type);
        return ChartScenarios.Save(presentation);
    }

    private static XElement ReadRoot(byte[] file)
    {
        return ChartScenarios.ReadChart(file);
    }

    private static ZipArchiveEntry Find(ZipArchive package)
    {
        return package.Entries.Single(static entry => entry.FullName.StartsWith("ppt/charts/chart", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal));
    }

    private static byte[] ReadPart(byte[] file)
    {
        using var package = new ZipArchive(new MemoryStream(file));
        using Stream part = Find(package).Open();
        using var bytes = new MemoryStream();
        part.CopyTo(bytes);
        return bytes.ToArray();
    }

    private static byte[] Replace(byte[] file, XElement root)
    {
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var package = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        using (Stream part = Find(package).Open())
        {
            part.SetLength(0);
            root.Save(part, System.Xml.Linq.SaveOptions.DisableFormatting);
        }

        return stream.ToArray();
    }
}
