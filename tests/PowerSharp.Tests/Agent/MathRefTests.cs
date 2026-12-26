// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent;

/// <summary>The <c>math:k</c> step counts the math items of a paragraph and round-trips through <see cref="ElementRef"/> (T19.18.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-401")]
public sealed class MathRefTests
{
    [TestMethod]
    public void MathStep_CountsOnlyMathItemsAndRoundTrips()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(
            new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(300), Length.FromPoints(100)),
            "a ");
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        var first = MathItem.FromLatex("x");
        var second = MathItem.FromLatex("y");
        paragraph.InsertItem(1, first);
        _ = paragraph.AppendRun(" b ");
        paragraph.InsertItem(3, second);

        var reference = ElementRef.Of(second);

        StringAssert.EndsWith(reference.ToString(), "/text/para:0/math:1", StringComparison.Ordinal);
        Assert.AreSame(second, RefResolver.Default.Resolve(deck, ElementRef.Parse(reference.ToString())).Node);
        string json = JsonSerializer.Serialize(reference);
        Assert.AreEqual(reference, JsonSerializer.Deserialize<ElementRef>(json));
    }
}
