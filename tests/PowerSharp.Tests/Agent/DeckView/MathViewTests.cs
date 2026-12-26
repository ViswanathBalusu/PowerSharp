// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent;

/// <summary>The math fields of DeckView at each detail level (spec 19 section 12.1, T19.18.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-400")]
public sealed class MathViewTests
{
    private static Presentation DeckWith(params MathItem[] items)
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(
            new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(300), Length.FromPoints(100)),
            "x = ");
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        foreach (MathItem item in items)
        {
            paragraph.InsertItem(paragraph.Items.Count, item);
        }

        return deck;
    }

    private static JsonElement[] Math(Presentation deck, DetailLevel detail, bool unicodeMath = false)
    {
        using var document = JsonDocument.Parse(deck.Describe(new DescribeOptions(detail) { UnicodeMath = unicodeMath }).ToJson());
        return [.. Find(document.RootElement, "math").SelectMany(static list => list.EnumerateArray()).Select(static item => item.Clone())];
    }

    private static IEnumerable<JsonElement> Find(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (property.Name == name)
                {
                    yield return property.Value;
                }

                foreach (JsonElement found in Find(property.Value, name))
                {
                    yield return found;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in element.EnumerateArray())
            {
                foreach (JsonElement found in Find(child, name))
                {
                    yield return found;
                }
            }
        }
    }

    private static string[] Names(JsonElement entry)
    {
        return [.. entry.EnumerateObject().Select(static property => property.Name)];
    }

    [TestMethod]
    public void Content_ListsRefRangeLatexAndDisplay()
    {
        using Presentation deck = DeckWith(MathItem.FromLatex(@"\frac{1}{2}"), MathItem.FromLatex("x^2", display: true));

        JsonElement[] math = Math(deck, DetailLevel.Content);

        Assert.HasCount(2, math);
        CollectionAssert.AreEqual((string[])["ref", "range", "latex", "display"], Names(math[0]));
        StringAssert.EndsWith(math[1].GetProperty("ref").GetString(), "/math:1", StringComparison.Ordinal);
        Assert.AreEqual(@"\frac{1}{2}", math[0].GetProperty("latex").GetString());
        Assert.IsFalse(math[0].GetProperty("display").GetBoolean());
        Assert.IsTrue(math[1].GetProperty("display").GetBoolean());
    }

    [TestMethod]
    public void Content_UnicodeMathWhenRequested()
    {
        var item = MathItem.FromLatex(@"\frac{1}{2}");
        string expected = item.ToUnicodeMath();
        using Presentation deck = DeckWith(item);

        JsonElement math = Math(deck, DetailLevel.Content, unicodeMath: true).Single();

        Assert.AreEqual(expected, math.GetProperty("unicodeMath").GetString());
    }

    [TestMethod]
    public void Style_AddsFontSizeColorAndTheJustificationOfDisplayMath()
    {
        var item = MathItem.FromLatex("x", display: true);
        item.ApplyFormat(static properties => properties.Size = Length.FromPoints(33));
        using Presentation deck = DeckWith(item, MathItem.FromLatex("y"));

        JsonElement[] math = Math(deck, DetailLevel.Style);

        Assert.AreEqual("Cambria Math", math[0].GetProperty("font").GetString());
        Assert.AreEqual(33, math[0].GetProperty("size").GetDouble());
        Assert.AreEqual("tx1", math[0].GetProperty("color").GetProperty("theme").GetString());
        StringAssert.StartsWith(math[0].GetProperty("color").GetProperty("hex").GetString(), "#", StringComparison.Ordinal);
        Assert.AreEqual("centerGroup", math[0].GetProperty("justification").GetString());
        Assert.IsFalse(math[1].TryGetProperty("justification", out _));
        Assert.IsFalse(math[0].TryGetProperty("structures", out _));
    }

    [TestMethod]
    public void Full_CountsTheStructuresByKind()
    {
        using Presentation deck = DeckWith(MathItem.FromLatex(@"\frac{\sqrt{x}}{\sqrt{y}}"), MathItem.FromLatex("z"));

        JsonElement[] math = Math(deck, DetailLevel.Full);

        Assert.AreEqual("""{"fraction":1,"radical":2}""", math[0].GetProperty("structures").GetRawText());
        Assert.IsFalse(math[1].TryGetProperty("structures", out _));
        Assert.IsFalse(math[1].TryGetProperty("preserved", out _));
    }
}
