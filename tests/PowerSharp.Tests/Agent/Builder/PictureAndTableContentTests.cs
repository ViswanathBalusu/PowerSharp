// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Agent.Builder;

/// <summary>Pictures and tables of outlines (T38.08.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-070")]
[Requirement("FR-AIX-183")]
public sealed class PictureAndTableContentTests
{
    [TestMethod]
    public void Cover_FillsThePlaceholderAroundTheFocalPoint()
    {
        // The image is four times as wide as high; the slide has a square place. A quarter of the width shows, and the point at 1.0 keeps the right end.
        (Rect2D bounds, PictureFrame frame) = Place(400, 100, """, "fit": "cover", "focalPoint": { "x": 1, "y": 0.5 }""");
        Assert.AreEqual(bounds, frame.GetSlideBounds(BoundsKind.Frame));
        double shown = 0.25 * bounds.Width.Emu / bounds.Height.Emu;
        (int left, int top, int right, int bottom) = PictureDeck.CropOf(frame);
        Assert.AreEqual(100_000 * (1 - shown), left, 2);
        Assert.AreEqual((0, 0, 0), (top, right, bottom));
    }

    [TestMethod]
    public void Contain_ShowsAllInTheMiddle()
    {
        (Rect2D bounds, PictureFrame frame) = Place(400, 100, """, "fit": "contain" """);
        Rect2D shown = frame.GetSlideBounds(BoundsKind.Frame);
        Assert.AreEqual(bounds.Width, shown.Width);
        Assert.AreEqual(4.0, (double)shown.Width.Emu / shown.Height.Emu, 0.001);
        Assert.AreEqual(bounds.Y.Emu + (bounds.Height.Emu / 2), shown.Y.Emu + (shown.Height.Emu / 2), 2);
        (int left, int top, int right, int bottom) = PictureDeck.CropOf(frame);
        Assert.IsLessThan(5, Math.Abs(left) + Math.Abs(top) + Math.Abs(right) + Math.Abs(bottom));
    }

    [TestMethod]
    public void AnImageOfTheTemplate_IsFoundByItsReference()
    {
        using var template = Presentation.Create();
        PresentationImage image = template.Images.Add(TestPng.Create(20, 10));
        Slide slide = template.Slides.Add(template.Masters[0].Layouts[0]);
        _ = slide.Shapes.Shapes.AddPicture(image.Reference, new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(20), Length.FromPoints(10)));
        var outline = DeckOutline.FromJson("{ \"slides\": [ { \"title\": \"a\", \"image\": { \"source\": \"" + image.Ref + "\", \"altText\": \"x\" } } ] }");
        using Presentation deck = DeckBuilder.Build(outline, new BuildOptions { Template = template }).Presentation!;
        Assert.AreEqual("x", deck.Slides[0].Shapes.Descendants().OfType<PictureFrame>().Single().AltText);
    }

    [TestMethod]
    public void AnUnreadableImage_IsAnError()
    {
        DeckBuildResult result = DeckBuilder.Build(
            DeckOutline.FromJson("""{ "slides": [ { "image": { "source": "x" } } ] }"""), new BuildOptions { ResolveImage = static _ => new byte[] { 1, 2, 3 } });
        Assert.AreEqual("PSA1401", result.Report.Errors.Single().Code);
        Assert.IsNull(result.Presentation);
    }

    // The layout has the picture left of the title, which is read first all the same.
    [TestMethod]
    [Requirement("FR-ENH-221")]
    public void APictureWithCaption_IsInReadingOrder()
    {
        DeckBuildResult result = DeckBuilder.Build(
            DeckOutline.FromJson("""{ "slides": [ { "kind": "picture", "title": "a", "body": "b", "image": { "source": "x", "altText": "x" } } ] }"""),
            new BuildOptions { ResolveImage = static _ => TestPng.Create(20, 10) });
        using Presentation deck = result.Presentation!;
        Assert.AreEqual("Picture with Caption", deck.Slides[0].Layout!.Name);
        Assert.HasCount(3, deck.Slides[0].Shapes.Shapes);
        Assert.DoesNotContain("PSL3811", new DeckLinter().Lint(deck).Findings.Select(static finding => finding.RuleId));
    }

    [TestMethod]
    public void AMissingAltText_IsInTheReport()
    {
        DeckBuildResult result = DeckBuilder.Build(
            DeckOutline.FromJson("""{ "slides": [ { "title": "a", "image": { "source": "x" } } ] }"""), new BuildOptions { ResolveImage = static _ => TestPng.Create(20, 10) });
        using Presentation deck = result.Presentation!;
        Assert.IsTrue(result.Report.Lint!.Findings.Any(static finding => finding.RuleId == "PSL3810"));
    }

    [TestMethod]
    public void ATable_HasTheDefaultStyleAndRightAlignedNumbers()
    {
        using Presentation deck = Build("""[["Day", "Cost"], ["2026-01-02", "-1,200"], ["2026-01-03"]]""", null, out _);
        Table table = deck.Slides[0].Shapes.Descendants().OfType<Table>().Single();
        Assert.AreEqual(deck.TableStyles.DefaultStyleId, Assert.IsInstanceOfType<TableStyleIdReference>(table.Style).StyleId);
        Assert.IsTrue(table.Options.FirstRow);
        Assert.IsTrue(table.Options.BandedRows);
        Assert.AreEqual(TextAlignment.Right, table[1, 1].EnsureTextBody().Paragraphs[0].Properties.Alignment);
        Assert.IsNull(table[1, 0].EnsureTextBody().Paragraphs[0].Properties.Alignment);
        Assert.AreEqual(string.Empty, table[2, 1].EnsureTextBody().GetPlainText());
        Assert.IsNotNull(table.Placeholder);
    }

    [TestMethod]
    [Requirement("FR-AIX-182")]
    public void ALongTable_ContinuesBelowTheSameHeader()
    {
        string rows = string.Join(", ", Enumerable.Range(1, 40).Select(static i => $"[\"row {i}\", \"{i}\"]"));
        using Presentation deck = Build("[[\"Name\", \"Number\"], " + rows + "]", new OverflowPolicy { Steps = [OverflowStep.Split] }, out BuildReport report);
        Table[] tables = [.. deck.Slides.SelectMany(static slide => slide.Shapes.Descendants().OfType<Table>())];
        Assert.IsGreaterThan(1, tables.Length);
        Assert.IsTrue(tables.All(static table => table[0, 0].EnsureTextBody().GetPlainText() == "Name"));
        CollectionAssert.AreEqual(
            Enumerable.Range(1, 40).Select(static i => "row " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray(),
            tables.SelectMany(static table => Enumerable.Range(1, table.Rows.Count - 1).Select(row => table[row, 0].EnsureTextBody().GetPlainText())).ToArray());
        Assert.AreEqual(OverflowStep.Split, report.Slides[0].Slides[0].Overflow.Single().Step);
        foreach (Table table in tables)
        {
            Rect2D bounds = table.GetSlideBounds(BoundsKind.Frame);
            Assert.IsLessThanOrEqualTo(deck.SlideSize.Height, bounds.Y + bounds.Height);
        }
    }

    [TestMethod]
    public void ShrunkenTables_StayReadable()
    {
        string rows = string.Join(", ", Enumerable.Range(1, 13).Select(static i => $"[\"row {i}\"]"));
        using Presentation deck = Build("[" + rows + "]", new OverflowPolicy { Steps = [OverflowStep.Shrink], MinFontSizePoints = 12 }, out BuildReport report);
        OverflowAction action = report.Slides[0].Slides[0].Overflow.Single();
        Assert.AreEqual(OverflowStep.Shrink, action.Step);
        Assert.IsGreaterThanOrEqualTo(12.0, action.FontSizePoints!.Value);
        Assert.IsLessThan(18.0, action.FontSizePoints.Value);
    }

    private static Presentation Build(string rows, OverflowPolicy? policy, out BuildReport report)
    {
        DeckBuildResult result = DeckBuilder.Build(
            DeckOutline.FromJson("{ \"slides\": [ { \"title\": \"T\", \"table\": { \"headerRow\": true, \"rows\": " + rows + " } } ] }"), new BuildOptions { Overflow = policy! });
        report = result.Report;
        return result.Presentation!;
    }

    private static (Rect2D Bounds, PictureFrame Frame) Place(int width, int height, string members)
    {
        var asked = new List<string>();
        var outline = DeckOutline.FromJson("{ \"slides\": [ { \"title\": \"a\", \"image\": { \"source\": \"a.png\", \"altText\": \"x\"" + members + " } } ] }");
        using Presentation deck = DeckBuilder.Build(outline, new BuildOptions
        {
            ResolveImage = source =>
            {
                asked.Add(source);
                return TestPng.Create(width, height);
            },
        }).Presentation!;
        Assert.AreEqual("a.png", string.Join('|', asked));
        PictureFrame frame = deck.Slides[0].Shapes.Descendants().OfType<PictureFrame>().Single();
        Shape source = deck.Slides[0].Layout!.Shapes.Descendants().Single(shape => shape.Placeholder is { } marker && marker.EffectiveIndex == frame.Placeholder!.Value.EffectiveIndex && marker.Type == frame.Placeholder.Value.Type);
        return (source.GetSlideBounds(BoundsKind.Frame), frame);
    }
}

/// <summary>The head of a PNG, which is all that the library reads.</summary>
internal static class TestPng
{
    internal static byte[] Create(int width, int height)
    {
        byte[] bytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        return bytes;
    }
}
