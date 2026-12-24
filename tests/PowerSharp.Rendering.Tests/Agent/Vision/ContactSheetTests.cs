// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Progress;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>Many slides in one image (T38.05.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-174")]
public sealed class ContactSheetTests
{
    [TestMethod]
    public void EverySlide_IsInItsCell()
    {
        using TestSceneEnvironment scene = CreateDeck(7);
        scene.Presentation.Slides[3].Hidden = true;

        ContactSheet sheet = Render(scene, new ContactSheetOptions());

        Assert.AreEqual("0,1,2,4,5,6", string.Join(',', sheet.Cells.Select(static cell => cell.Index)));
        Assert.IsTrue((long)sheet.Image.Width * sheet.Image.Height <= 1_150_000 && Math.Max(sheet.Image.Width, sheet.Image.Height) <= 1568);
        using RasterImage pixels = VisionScene.Decode(sheet.Image);
        var bounds = new PixelBounds(0, 0, pixels.Width, pixels.Height);
        foreach (ContactSheetCell cell in sheet.Cells)
        {
            Assert.AreEqual(ElementRef.Of(scene.Presentation.Slides[cell.Index]), cell.Slide);
            Assert.AreEqual((long)cell.Bounds.Width * cell.Bounds.Height, cell.Bounds.GetOverlap(bounds));

            // The left half of slide n is (20 n, 0, 200), the right half white.
            Assert.AreEqual(((byte)(20 * cell.Index), (byte)0, (byte)200), VisionScene.Pixel(pixels, cell.Bounds.X, cell.Bounds.Y));
            Assert.AreEqual(((byte)(20 * cell.Index), (byte)0, (byte)200), VisionScene.Pixel(pixels, cell.Bounds.X + 5, cell.Bounds.Bottom - 1));
            Assert.AreEqual((255, 255, 255), VisionScene.Pixel(pixels, cell.Bounds.Right - 1, cell.Bounds.Bottom - 1));

            // The label above has ink.
            Assert.IsTrue(Enumerable.Range(cell.Bounds.X, 60).Any(x => Enumerable.Range(cell.Bounds.Y - 12, 8).Any(y => VisionScene.Pixel(pixels, x, y).Red < 60)));
        }
    }

    [TestMethod]
    public void ParallelRendering_GivesTheSameBytes()
    {
        using TestSceneEnvironment scene = CreateDeck(9);

        ContactSheet one = Render(scene, new ContactSheetOptions { Render = new RenderOptions { MaxDegreeOfParallelism = 1 } });
        ContactSheet four = Render(scene, new ContactSheetOptions { Render = new RenderOptions { MaxDegreeOfParallelism = 4 } });

        Assert.IsTrue(one.Image.Data.Span.SequenceEqual(four.Image.Data.Span));
    }

    [TestMethod]
    public void Jpeg_HasEverySlideInItsCell()
    {
        using TestSceneEnvironment scene = CreateDeck(3);

        ContactSheet png = Render(scene, new ContactSheetOptions());
        ContactSheet jpeg = Render(scene, new ContactSheetOptions { Format = VisionImageFormat.Jpeg, JpegQuality = 95 });

        Assert.AreEqual("image/jpeg", jpeg.Image.MediaType);
        using RasterImage expected = VisionScene.Decode(png.Image);
        using RasterImage pixels = VisionScene.Decode(jpeg.Image);
        foreach (ContactSheetCell cell in jpeg.Cells)
        {
            int x = (cell.Bounds.X + (cell.Bounds.Width / 2)) * 4;
            int y = cell.Bounds.Y + (cell.Bounds.Height / 2);
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(expected.GetRowSpan(y)[x + i], pixels.GetRowSpan(y)[x + i], 12f);
            }
        }
    }

    [TestMethod]
    public void Columns_AndSlides_AreFollowed()
    {
        using TestSceneEnvironment scene = CreateDeck(6);

        ContactSheet sheet = Render(scene, new ContactSheetOptions { Columns = 2, Slides = PageSelection.Slides(5, 1, 2) });

        Assert.HasCount(3, sheet.Cells);
        Assert.AreEqual(sheet.Cells[0].Bounds.Y, sheet.Cells[1].Bounds.Y);
        Assert.AreEqual(sheet.Cells[0].Bounds.X, sheet.Cells[2].Bounds.X);
        Assert.IsGreaterThan(sheet.Cells[0].Bounds.Bottom, sheet.Cells[2].Bounds.Y);
    }

    [TestMethod]
    [Requirement("FR-AIX-143")]
    [Requirement("FR-DIA-211")]
    public void Progress_RisesWithEverySlide_AndEndsAtOne()
    {
        using TestSceneEnvironment scene = CreateDeck(4);
        var clock = new TestClock();
        var reports = new List<ProgressInfo>();
        var render = new RenderOptions
        {
            MaxDegreeOfParallelism = 4,
            Time = clock,
            Progress = new Handler(info =>
            {
                reports.Add(info);
                clock.Advance(TimeSpan.FromSeconds(1));
            }),
        };

        _ = Render(scene, new ContactSheetOptions { Render = render });

        // The start, the four slides, the encoding and the end.
        Assert.AreEqual(
            "0:Rendering 0.238:Rendering 0.475:Rendering 0.712:Rendering 0.95:Rendering 0.95:Compressing 1:Compressing",
            string.Join(' ', reports.Select(static r => FormattableString.Invariant($"{Math.Round(r.Fraction, 3)}:{r.Phase}"))));
        Assert.AreEqual("0,1,2,3", string.Join(',', reports.Skip(1).Take(4).Select(static r => r.SlideIndex)));
    }

    [TestMethod]
    [Requirement("FR-DIA-214")]
    public void Progress_HandlerThatThrows_ItsExceptionPropagates()
    {
        using TestSceneEnvironment scene = CreateDeck(3);
        var failure = new FormatException("handler");

        Assert.AreSame(failure, Assert.ThrowsExactly<FormatException>(
            () => Render(scene, new ContactSheetOptions { Render = new RenderOptions { Progress = new Handler(_ => throw failure) } })));
    }

    [TestMethod]
    public void TheGrid_KeepsToTheBudgetForAnyNumberOfSlides()
    {
        var budget = new VisionBudget(1568, 1_150_000);
        for (int slides = 1; slides <= 200; slides++)
        {
            SheetGrid grid = SheetGrid.Find(slides, new SizeF(960, 540), null, budget)!.Value;
            Assert.IsTrue(grid.Width <= 1568 && grid.Height <= 1568 && (long)grid.Width * grid.Height <= 1_150_000 && grid.Columns * grid.Rows >= slides, slides + ": " + grid);
        }

        // 1,150,000 pixels are fewer than 1,000 slides of at least 48 by 27 pixels with labels need.
        Assert.IsNull(SheetGrid.Find(1000, new SizeF(960, 540), null, budget));
    }

    [TestMethod]
    public void WhatCannotBeShown_IsRefused()
    {
        using TestSceneEnvironment scene = CreateDeck(3);

        _ = Assert.Throws<ArgumentException>(() => Render(scene, new ContactSheetOptions { MaxLongEdge = 60 }));
        _ = Assert.Throws<ArgumentException>(() => Render(scene, new ContactSheetOptions { Columns = 0 }));
        using var empty = new TestSceneEnvironment();
        _ = Assert.Throws<ArgumentException>(() => Render(empty, new ContactSheetOptions()));
    }

    private static ContactSheet Render(TestSceneEnvironment scene, ContactSheetOptions options)
    {
        return ContactSheetRenderer.Render(scene.Presentation, options, scene.Fonts, CancellationToken.None);
    }

    private static TestSceneEnvironment CreateDeck(int slides)
    {
        var scene = new TestSceneEnvironment(slides);
        foreach (Slide slide in scene.Presentation.Slides)
        {
            _ = VisionScene.AddBox(slide, "left", 0, 0, 480, 540, (byte)(20 * slide.Index), 0, 200);
        }

        return scene;
    }

    private sealed class Handler(Action<ProgressInfo> report) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            report(value);
        }
    }
}
