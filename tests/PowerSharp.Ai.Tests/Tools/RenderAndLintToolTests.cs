// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Tools;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-012")]
public sealed class RenderAndLintToolTests
{
    [TestMethod]
    public async Task RenderSlide_Default_GivesAnImageAndTheMarkMap()
    {
        using TestSession test = await TestSession.CreateAsync();
        string slide = await test.SlideAsync(1);
        object? result = await test.InvokeAsync("render_slide", "{\"slide\":\"" + slide + "\",\"maxLongEdge\":400}");
        var parts = (AIContent[])result!;
        Assert.HasCount(2, parts);
        var image = (DataContent)parts[0];
        Assert.AreEqual("image/png", image.MediaType);
        var map = JsonElement.Parse(((TextContent)parts[1]).Text);
        Schemas.AssertValid(test.Tool("render_slide").ReturnJsonSchema!.Value, map, "render_slide");
        (int width, int height) = SizeOfPng(image.Data.Span);
        Assert.AreEqual(400, width);
        Assert.AreEqual(225, height);
        Assert.AreEqual(width, map.GetProperty("width").GetInt32());
        Assert.AreEqual(height, map.GetProperty("height").GetInt32());
        Assert.AreEqual(slide, map.GetProperty("slide").GetString());
        CollectionAssert.IsSubsetOf(
            map.GetProperty("entries").EnumerateArray().Select(static entry => entry.GetProperty("ref").GetString()).ToArray(), await test.ShapesAsync(1));
        Assert.IsGreaterThan(0, map.GetProperty("entries").GetArrayLength());
    }

    [TestMethod]
    public async Task RenderSlide_CropWithoutMarks_StillMapsTheShape()
    {
        using TestSession test = await TestSession.CreateAsync();
        string shape = (await test.ShapesAsync(1))[0];
        JsonElement map = await test.CallAsync("render_slide", "{\"slide\":\"slide#2\",\"marks\":false,\"maxLongEdge\":300,\"format\":\"jpeg\",\"crop\":\"" + shape + "\"}");
        Assert.IsTrue(map.GetProperty("entries").EnumerateArray().Any(entry => entry.GetProperty("ref").GetString() == shape));
        Assert.AreEqual("image/jpeg", map.GetProperty("mediaType").GetString());
        _ = await test.ErrorAsync("render_slide", "{\"slide\":\"slide#1\",\"crop\":\"" + shape + "\"}", "PSA3804");
    }

    [TestMethod]
    [Requirement("FR-CHR-205")]
    public async Task RenderSlide_Charts_ChangesThePictureAndNotTheDeck()
    {
        using TestSession test = await TestSession.CreateAsync();
        string slide = await test.SlideAsync(1);
        _ = await test.Session.UseAsync(test.Deck, static open => open.Presentation.Slides[1].Shapes.Shapes.AddChart(
            ChartType.ClusteredColumn,
            new Rect2D(Length.FromPoints(100), Length.FromPoints(100), Length.FromPoints(400), Length.FromPoints(250)),
            new NewChartData(["a", "b"], [new NewChartSeries("North", [1, 2]), new NewChartSeries("South", [3, 4])])), CancellationToken.None);
        long version = await test.VersionAsync();

        byte[] usual = await PictureAsync(string.Empty);

        CollectionAssert.AreEqual(usual, await PictureAsync(",\"charts\":{\"colorVisionSafe\":false,\"dataTable\":\"always\"}"));
        CollectionAssert.AreNotEqual(usual, await PictureAsync(",\"charts\":{\"colorVisionSafe\":true}"));
        Assert.AreEqual(version, await test.VersionAsync());

        async Task<byte[]> PictureAsync(string charts)
        {
            object? result = await test.InvokeAsync("render_slide", "{\"slide\":\"" + slide + "\",\"marks\":false,\"maxLongEdge\":500" + charts + "}");
            return ((AIContent[])result!).OfType<DataContent>().Single().Data.ToArray();
        }
    }

    [TestMethod]
    public async Task RenderSlide_LimitOfTheHost_IsNeverPassed()
    {
        using TestSession test = await TestSession.CreateAsync(new ToolsetOptions { MaxRenderPixels = 40_000 });
        JsonElement map = await test.CallAsync("render_slide", "{\"slide\":\"slide#1\",\"maxLongEdge\":8000}");
        Assert.IsLessThanOrEqualTo(40_000, map.GetProperty("width").GetInt32() * map.GetProperty("height").GetInt32());
    }

    [TestMethod]
    public async Task RenderContactSheet_Range_MapsTheCells()
    {
        using TestSession test = await TestSession.CreateAsync();
        JsonElement sheet = await test.CallAsync("render_contact_sheet", "{\"first\":2,\"maxLongEdge\":500}");
        JsonElement[] cells = [.. sheet.GetProperty("cells").EnumerateArray()];
        CollectionAssert.AreEqual((int[])[2, 3], cells.Select(static cell => cell.GetProperty("number").GetInt32()).ToArray());
        Assert.AreEqual(await test.SlideAsync(1), cells[0].GetProperty("slide").GetString());
        _ = await test.ErrorAsync("render_contact_sheet", "{\"first\":4}", "PSA3806");
        _ = await test.ErrorAsync("render_contact_sheet", "{\"first\":3,\"last\":2}", "PSA3806");
    }

    [TestMethod]
    public async Task LintPresentation_OverflowingText_IsFound()
    {
        using TestSession test = await TestSession.CreateAsync();
        string shape = (await test.ShapesAsync(1))[1];
        string longText = string.Join(' ', Enumerable.Repeat("overflowing words", 60));
        JsonElement applied = await test.CallAsync("apply_operations", "{\"ops\":[{\"op\":\"setText\",\"target\":\"" + shape + "\",\"text\":\"" + longText + "\"}]}");
        Assert.AreEqual("applied", applied.GetProperty("status").GetString());

        JsonElement report = await test.CallAsync("lint_presentation");
        JsonElement[] findings = [.. report.GetProperty("findings").EnumerateArray()];
        JsonElement[] ofShape = [.. findings.Where(item => item.GetProperty("ref").GetString()!.StartsWith(shape, StringComparison.Ordinal))];
        Assert.IsNotEmpty(ofShape, report.ToString());
        string rule = ofShape[0].GetProperty("ruleId").GetString()!;

        JsonElement only = await test.CallAsync("lint_presentation", "{\"rules\":[\"" + rule + "\"]}");
        Assert.IsTrue(only.GetProperty("findings").EnumerateArray().All(item => item.GetProperty("ruleId").GetString() == rule));
        Assert.IsGreaterThan(0, only.GetProperty("findings").GetArrayLength());
        JsonElement errors = await test.CallAsync("lint_presentation", "{\"minSeverity\":\"error\"}");
        Assert.IsTrue(errors.GetProperty("findings").EnumerateArray().All(static item => item.GetProperty("severity").GetString() == "error"));
        JsonElement elsewhere = await test.CallAsync("lint_presentation", "{\"scope\":[\"" + await test.SlideAsync(0) + "\"]}");
        Assert.IsFalse(elsewhere.GetProperty("findings").EnumerateArray().Any(item => item.GetProperty("ref").GetString()!.StartsWith(shape, StringComparison.Ordinal)));
        JsonElement error = await test.ErrorAsync("lint_presentation", "{\"rules\":[\"PSL9999\"]}", "PSA3803");
        Assert.AreEqual("/rules/0", error.GetProperty("jsonPointer").GetString());
    }

    [TestMethod]
    [Requirement("FR-ODP-504")]
    [Requirement("FR-PPT-504")]
    [DataRow("odp", "PSL2303")]
    [DataRow("fodp", "PSL2301")]
    [DataRow("ppt", "PSL2201")]
    public async Task LintPresentation_TargetFormats_SayWhatASaveWouldLose(string format, string rule)
    {
        using TestSession test = await TestSession.CreateAsync();
        string slide = await test.SlideAsync(1);
        JsonElement applied = await test.CallAsync(
            "apply_operations",
            "{\"ops\":[{\"op\":\"addChart\",\"slide\":\"" + slide + "\",\"bounds\":{\"x\":\"1in\",\"y\":\"1in\",\"width\":\"6in\",\"height\":\"4in\"},\"type\":\"waterfall\",\"data\":{\"categories\":[\"a\",\"b\"],\"series\":[{\"name\":\"s\",\"values\":[1,2]}]}}]}");
        Assert.AreEqual("applied", applied.GetProperty("status").GetString(), applied.ToString());

        Assert.IsFalse(Finds(await test.CallAsync("lint_presentation")));
        JsonElement report = await test.CallAsync("lint_presentation", "{\"targetFormats\":[\"" + format + "\"]}");
        Assert.IsTrue(Finds(report), report.ToString());
        Assert.IsTrue(Finds(await test.CallAsync("lint_presentation", "{\"targetFormats\":[\"" + format + "\"],\"rules\":[\"" + rule + "\"]}")));
        _ = await test.ErrorAsync("lint_presentation", "{\"targetFormats\":[\"docx\"]}", "PSA3805");

        bool Finds(JsonElement found)
        {
            return found.GetProperty("findings").EnumerateArray().Any(item => item.GetProperty("ruleId").GetString() == rule);
        }
    }

    [TestMethod]
    [Requirement("FR-AIS-102")]
    [Requirement("FR-PDF-488")]
    public async Task LintPresentation_RuleSet_SaysWhatAnExportWouldLose()
    {
        using TestSession test = await TestSession.CreateAsync();
        Assert.IsFalse(Finds(await test.CallAsync("lint_presentation"), "PSL2707"));
        Assert.IsFalse(Finds(await test.CallAsync("lint_presentation", "{\"ruleSet\":\"export:pdf\"}"), "PSL2707"));
        bool hasTitle = !Finds(await test.CallAsync("lint_presentation", "{\"ruleSet\":\"export:pdf:pdfua-1\"}"), "PSL2707");
        if (hasTitle)
        {
            _ = await test.CallAsync("apply_operations", "{\"ops\":[{\"op\":\"setProperties\",\"core\":{\"title\":\"\"}}]}");
            Assert.IsTrue(Finds(await test.CallAsync("lint_presentation", "{\"ruleSet\":\"export:pdf:pdfua-1\"}"), "PSL2707"));
        }

        _ = await test.ErrorAsync("lint_presentation", "{\"ruleSet\":\"export:pdf:pdfa-9\"}", "PSA3805");

        static bool Finds(JsonElement report, string rule)
        {
            return report.GetProperty("findings").EnumerateArray().Any(item => item.GetProperty("ruleId").GetString() == rule);
        }
    }

    [TestMethod]
    [Requirement("FR-AIS-102")]
    public async Task LintPresentation_MoreThanMaxFindings_CountsTheRest()
    {
        using TestSession test = await TestSession.CreateAsync();
        string longText = string.Join(' ', Enumerable.Repeat("overflowing words", 60));
        foreach (int slide in (int[])[1, 2])
        {
            _ = await test.CallAsync("apply_operations", "{\"ops\":[{\"op\":\"setText\",\"target\":\"" + (await test.ShapesAsync(slide))[1] + "\",\"text\":\"" + longText + "\"}]}");
        }

        JsonElement all = await test.CallAsync("lint_presentation");
        int count = all.GetProperty("findings").GetArrayLength();
        Assert.IsGreaterThan(1, count);

        JsonElement one = await test.CallAsync("lint_presentation", "{\"maxFindings\":1}");
        Assert.AreEqual(1, one.GetProperty("findings").GetArrayLength());
        Assert.IsTrue(one.GetProperty("truncated").GetBoolean());
        Assert.AreEqual(count - 1, one.GetProperty("omitted").GetProperty("count").GetInt32());
    }

    // The size is in the IHDR chunk, which is always first (ISO/IEC 15948, 11.2.2).
    private static (int Width, int Height) SizeOfPng(ReadOnlySpan<byte> png)
    {
        return (BinaryPrimitives.ReadInt32BigEndian(png[16..]), BinaryPrimitives.ReadInt32BigEndian(png[20..]));
    }
}
