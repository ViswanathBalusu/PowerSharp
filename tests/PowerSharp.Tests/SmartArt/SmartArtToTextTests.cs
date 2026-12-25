// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SmartArt;

/// <summary>A diagram becomes a bulleted text box (T18.31.07, spec 18 section 6.14).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-267")]
public sealed class SmartArtToTextTests
{
    [TestMethod]
    public void Nodes_BecomeBulletedParagraphs_WithTheIdentityOfTheFrame()
    {
        using var presentation = Presentation.Create();
        SmartArtFrame frame = Frame(presentation, [new("Plan", [new("Scope")]), new("Build")]);
        frame.AltText = "Phases";
        frame.Diagram.GetAllNodes()[1].Text.Paragraphs[0].Runs.First().Properties.Italic = true;
        uint id = frame.Id;
        string name = frame.Name;

        AutoShape box = frame.ConvertToText();

        Assert.AreEqual((id, name, "Phases", true), (box.Id, box.Name, box.AltText, box.IsTextBox));
        Assert.AreEqual(TextToSmartArtTests.Bounds(), box.GetSlideBounds());
        Assert.AreSame(box, presentation.Slides[0].Shapes.Shapes.Single(static shape => shape is AutoShape { IsTextBox: true }));
        Assert.IsFalse(presentation.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Any());
        Assert.AreEqual(
            "0 Plan \u2022 228600, 1 Scope \u2022 457200, 0 Build \u2022 228600",
            string.Join(", ", box.TextBody!.Paragraphs.Select(static paragraph =>
                paragraph.Properties.Level + " " + string.Concat(paragraph.Runs.Select(static run => run.Text)) + " "
                + ((Bullet.Character)paragraph.Properties.Bullet!).Char + " " + paragraph.Properties.MarginLeft!.Value.Emu)));
        Assert.AreEqual(true, box.TextBody.Paragraphs[1].Runs.First().Properties.Italic);
    }

    [TestMethod]
    public void WithoutBullets_AndAgainToSmartArt_GivesTheSameTree()
    {
        using var presentation = Presentation.Create();
        SmartArtFrame frame = Frame(presentation, [new("Plan", [new("Scope")]), new("Build")]);

        AutoShape box = frame.ConvertToText(new ConvertToTextOptions(Bullets: false));

        Assert.IsTrue(box.TextBody!.Paragraphs.All(static paragraph => paragraph.Properties.Bullet is Bullet.None));
        Assert.AreEqual("1 Plan, 2 Scope, 1 Build", TextToSmartArtTests.Tree(box.ConvertTextToSmartArt(SmartArtLayout.VerticalBulletList)));
    }

    [TestMethod]
    public void DetachedFrame_Throws()
    {
        using var presentation = Presentation.Create();
        SmartArtFrame frame = Frame(presentation, [new("Plan")]);
        _ = frame.ConvertToText();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => frame.ConvertToText());
    }

    private static SmartArtFrame Frame(Presentation presentation, SmartArtNodeSpec[] nodes)
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        return slide.Shapes.Shapes.AddSmartArt(TextToSmartArtTests.Bounds(), SmartArtLayout.BasicBlockList, new SmartArtCreateOptions { Nodes = nodes });
    }
}
