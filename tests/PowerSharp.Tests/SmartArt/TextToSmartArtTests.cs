// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.SmartArt;

/// <summary>A text shape becomes a diagram (T18.31.06, spec 18 section 6.14).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-266")]
public sealed class TextToSmartArtTests
{
    [TestMethod]
    public void Paragraphs_BecomeNodes_GapsAttachToTheShallowerNode_AndEmptyOnesGo()
    {
        using var presentation = Presentation.Create();
        AutoShape shape = Box(presentation, ("Plan", 0), ("", 0), ("Scope", 3), ("Risks", 1), ("Build", 0));

        SmartArtFrame frame = shape.ConvertTextToSmartArt(SmartArtLayout.BasicBlockList);

        Assert.AreEqual("1 Plan, 2 Scope, 2 Risks, 1 Build", Tree(frame));
        Assert.IsTrue(frame.Diagram.GetAllNodes().All(static node => node.Text.Paragraphs.Count == 1));
    }

    [TestMethod]
    public void Frame_TakesThePlaceIdentityAndFormattingOfTheShape()
    {
        using var presentation = Presentation.Create();
        AutoShape shape = Box(presentation, ("Plan", 0), ("Build", 0));
        shape.Name = "Phases";
        shape.AltText = "The phases";
        Run run = shape.TextBody!.Paragraphs[0].Runs.First();
        run.Properties.Bold = true;
        uint id = shape.Id;
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        _ = shapes.AddAutoShape(PresetShape.Ellipse, Bounds());
        int count = shapes.Count;
        int index = shapes.ToList().IndexOf(shape);

        SmartArtFrame frame = shape.ConvertTextToSmartArt();

        Assert.AreEqual((id, "Phases", "The phases"), (frame.Id, frame.Name, frame.AltText));
        Assert.AreEqual((count, index), (shapes.Count, shapes.ToList().IndexOf(frame)));
        Assert.AreEqual(Bounds(), frame.GetSlideBounds());
        Assert.AreEqual(true, frame.Diagram.Nodes[0].Text.Paragraphs[0].Runs.First().Properties.Bold);
    }

    [TestMethod]
    public void Conversion_SurvivesSavingAndLoading()
    {
        using var presentation = Presentation.Create();
        _ = Box(presentation, ("Plan", 0), ("Scope", 1), ("Build", 0)).ConvertTextToSmartArt(SmartArtLayout.VerticalBulletList);

        using var stream = new MemoryStream(ObjectDecks.Save(presentation));
        using var loaded = Presentation.Load(stream);

        Assert.AreEqual("1 Plan, 2 Scope, 1 Build", Tree(loaded.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single()));
        Assert.IsFalse(loaded.Slides[0].Shapes.Shapes.OfType<AutoShape>().Any(static shape => shape.TextBody?.GetPlainText().Contains("Plan", StringComparison.Ordinal) == true));
    }

    [TestMethod]
    public void WithoutText_NothingChanges()
    {
        using var presentation = Presentation.Create();
        AutoShape shape = Box(presentation, ("", 0));
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => shape.ConvertTextToSmartArt());
        Assert.AreEqual(version, presentation.Version);
    }

    internal static Rect2D Bounds()
    {
        return new Rect2D(Length.FromInches(1), Length.FromInches(2), Length.FromInches(6), Length.FromInches(3));
    }

    internal static AutoShape Box(Presentation presentation, params (string Text, int Level)[] paragraphs)
    {
        Slide slide = presentation.Slides.Count == 0 ? presentation.Slides.Add(presentation.Masters[0].Layouts[0]) : presentation.Slides[0];
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Bounds());
        TextBody body = shape.EnsureTextBody();
        body.SetText(string.Join('\n', paragraphs.Select(static paragraph => paragraph.Text)));
        for (int i = 0; i < paragraphs.Length; i++)
        {
            body.Paragraphs[i].Properties.Level = paragraphs[i].Level;
        }

        return shape;
    }

    internal static string Tree(SmartArtFrame frame)
    {
        return string.Join(", ", frame.Diagram.GetAllNodes().Select(static node => node.Level + " " + node.Text.GetPlainText()));
    }
}
