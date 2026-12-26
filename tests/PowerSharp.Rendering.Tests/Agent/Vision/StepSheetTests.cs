// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>The sheet of the click steps of a slide (FR-ANI-955, T20.24.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-955")]
public sealed class StepSheetTests
{
    // Step 0 shows the red box only; the blue box appears with the first click and the red one leaves with the second.
    private static TestSceneEnvironment Scene()
    {
        var scene = new TestSceneEnvironment(1);
        Slide slide = scene.Presentation.Slides[0];
        foreach (Shape shape in slide.Shapes.Shapes.ToArray())
        {
            slide.Shapes.Shapes.Remove(shape);
        }

        AutoShape red = VisionScene.AddBox(slide, "Red", 100, 100, 200, 100);
        AutoShape blue = VisionScene.AddBox(slide, "Blue", 500, 300, 200, 100, red: 0, blue: 255);
        MainSequence main = slide.GetOrCreateTiming().MainSequence;
        _ = main.AddEffect(blue, EffectPresets.FindByName("appear", EffectClass.Entrance)!.Key, EffectTrigger.OnClick);
        _ = main.AddEffect(red, EffectPresets.FindByName("disappear", EffectClass.Exit)!.Key, EffectTrigger.OnClick);
        return scene;
    }

    private static StepSheet Render(TestSceneEnvironment scene, StepSheetOptions? options = null)
    {
        return StepSheetRenderer.Render(scene.Presentation.Slides[0], options ?? new StepSheetOptions(), scene.Fonts, CancellationToken.None);
    }

    private static (byte Red, byte Green, byte Blue) At(RasterImage image, StepSheetCell cell, double x, double y)
    {
        double scale = cell.Bounds.Width / 960.0;
        return VisionScene.Pixel(image, cell.Bounds.X + (int)(x * scale), cell.Bounds.Y + (int)(y * scale));
    }

    [TestMethod]
    public void Sheet_ShowsTheSettledStateOfEveryStepWithinTheBudget()
    {
        using TestSceneEnvironment scene = Scene();

        StepSheet sheet = Render(scene, new StepSheetOptions { Marks = false, Columns = 3 });

        CollectionAssert.AreEqual((int[])[0, 1, 2], sheet.Cells.Select(static cell => cell.Step).ToArray());
        Assert.IsTrue(Math.Max(sheet.Image.Width, sheet.Image.Height) <= 1568);
        Assert.IsTrue((long)sheet.Image.Width * sheet.Image.Height <= 1_150_000);
        Assert.IsTrue(sheet.Cells[0].Bounds.X < sheet.Cells[1].Bounds.X && sheet.Cells[0].Bounds.Y == sheet.Cells[2].Bounds.Y);
        RasterImage image = VisionScene.Decode(sheet.Image);
        var white = ((byte)255, (byte)255, (byte)255);
        var red = ((byte)255, (byte)0, (byte)0);
        var blue = ((byte)0, (byte)0, (byte)255);
        Assert.AreEqual(red, At(image, sheet.Cells[0], 200, 150));
        Assert.AreEqual(white, At(image, sheet.Cells[0], 600, 350));
        Assert.AreEqual(red, At(image, sheet.Cells[1], 200, 150));
        Assert.AreEqual(blue, At(image, sheet.Cells[1], 600, 350));
        Assert.AreEqual(white, At(image, sheet.Cells[2], 200, 150));
        Assert.AreEqual(blue, At(image, sheet.Cells[2], 600, 350));
    }

    [TestMethod]
    public void Labels_AreDrawnAboveEveryStep()
    {
        using TestSceneEnvironment scene = Scene();

        StepSheet sheet = Render(scene);

        RasterImage image = VisionScene.Decode(sheet.Image);
        foreach (StepSheetCell cell in sheet.Cells)
        {
            bool ink = false;
            for (int y = cell.Bounds.Y - 14; y < cell.Bounds.Y - 1 && !ink; y++)
            {
                for (int x = cell.Bounds.X; x < cell.Bounds.X + 60 && !ink; x++)
                {
                    ink = VisionScene.Pixel(image, x, y).Red < 100;
                }
            }

            Assert.IsTrue(ink, "step " + cell.Step);
        }
    }

    [TestMethod]
    public void MarkMaps_ListWhatEachStepShowsInPixelsOfTheSheet()
    {
        using TestSceneEnvironment scene = Scene();

        StepSheet sheet = Render(scene);

        Assert.HasCount(1, sheet.Cells[0].Marks.Entries);
        Assert.HasCount(2, sheet.Cells[1].Marks.Entries);
        Assert.HasCount(1, sheet.Cells[2].Marks.Entries);
        Assert.AreNotEqual(sheet.Cells[0].Marks.Entries[0].Ref, sheet.Cells[2].Marks.Entries[0].Ref);
        foreach (StepSheetCell cell in sheet.Cells)
        {
            Assert.AreEqual((sheet.Image.Width, sheet.Image.Height), (cell.Marks.Width, cell.Marks.Height));
            foreach (MarkMapEntry entry in cell.Marks.Entries)
            {
                Assert.IsTrue(entry.Bounds.X >= cell.Bounds.X - 1 && entry.Bounds.Y >= cell.Bounds.Y - 1, cell.Step.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Assert.IsTrue(entry.Bounds.X + entry.Bounds.Width <= cell.Bounds.X + cell.Bounds.Width + 1);
                Assert.IsNotNull(entry.Badge);
            }
        }
    }

    [TestMethod]
    public void SlideWithoutClicks_HasStepZeroOnly_AndTheSameInputGivesTheSameBytes()
    {
        using var scene = new TestSceneEnvironment(1);

        StepSheet first = Render(scene);
        StepSheet second = Render(scene);

        Assert.AreEqual(0, first.Cells.Single().Step);
        CollectionAssert.AreEqual(first.Image.Data.ToArray(), second.Image.Data.ToArray());
    }

    [TestMethod]
    public void TooSmallABudget_IsRefused()
    {
        using TestSceneEnvironment scene = Scene();

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => Render(scene, new StepSheetOptions { MaxLongEdge = 60, MaxPixels = 2000 }));

        StringAssert.Contains(error.Message, "3 steps do not fit", StringComparison.Ordinal);
    }
}
