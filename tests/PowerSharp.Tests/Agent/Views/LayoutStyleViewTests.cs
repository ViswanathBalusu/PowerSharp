// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>The Layout and Style levels (T38.02.04): snapshots of one shape whose values the test declares, written by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-010")]
[Requirement("TR-AIX-001")]
public sealed class LayoutStyleViewTests
{
    // 10 %, 10 %, 25 % and 20 % of the 12192000 x 6858000 slide.
    private static Presentation NewDeck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(
            PresetShape.Rectangle,
            new Rect2D(new Length(1219200), new Length(685800), new Length(3048000), new Length(1371600)),
            "Hi");
        shape.Name = "Box";
        shape.Format.Fill = new SolidFill(ColorSpec.FromSrgb(255, 0, 0));
        shape.Format.Line = new LineProperties { Fill = new SolidFill(ColorSpec.FromSrgb(0, 0, 255)), Width = Length.FromPoints(2) };
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        paragraph.Properties.Alignment = TextAlignment.Right;
        var run = (Run)paragraph.Items[0];
        run.Properties.Latin = new TextFont("Contoso Sans");
        run.Properties.Size = Length.FromPoints(24);
        run.Properties.Bold = true;
        return presentation;
    }

    private static string ShapeJson(Presentation presentation, DetailLevel detail)
    {
        DeckView view = presentation.Describe(new DescribeOptions(detail, [ElementRef.Parse("slide:256/shape:2")]));
        string json = view.Deck.ToString();
        int start = json.IndexOf("{\"ref\":\"slide:256/shape:2\"", System.StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, start);
        int depth = 0;
        for (int i = start; i < json.Length; i++)
        {
            depth += json[i] == '{' ? 1 : json[i] == '}' ? -1 : 0;
            if (depth == 0)
            {
                return json[start..(i + 1)];
            }
        }

        return json[start..];
    }

    [TestMethod]
    public void Layout_AddsTheFrameTheOrderAndTheAutofitSetting()
    {
        using Presentation presentation = NewDeck();

        Assert.AreEqual(
            "{\"ref\":\"slide:256/shape:2\",\"kind\":\"autoShape\",\"name\":\"Box\","
            + "\"bounds\":{\"x\":1219200,\"y\":685800,\"cx\":3048000,\"cy\":1371600,\"xPct\":10,\"yPct\":10,\"cxPct\":25,\"cyPct\":20},\"zOrder\":0,\"paintOrder\":0,\"geometry\":\"rect\","
            + "\"text\":{\"ref\":\"slide:256/shape:2/text\",\"role\":\"shape\",\"bodyFormat\":{\"insets\":{\"left\":\"7.2pt\",\"top\":\"3.6pt\",\"right\":\"7.2pt\",\"bottom\":\"3.6pt\"},\"anchor\":\"center\",\"wrap\":\"square\"},\"autofit\":{\"mode\":\"none\"},"
            + "\"paragraphs\":[{\"ref\":\"slide:256/shape:2/text/para:0\",\"level\":0,\"text\":\"Hi\"}]}}",
            ShapeJson(presentation, DetailLevel.Layout));
    }

    [TestMethod]
    public void Style_AddsTheEffectiveFontsColorsFillAndLine()
    {
        using Presentation presentation = NewDeck();
        Rgb24 accent = presentation.Masters[0].Theme.Colors[ThemeColorSlot.Light1]!.Srgb;  // the text of a new auto shape takes the light color of its shape style
        string hex = $"#{accent.R:X2}{accent.G:X2}{accent.B:X2}";

        string json = ShapeJson(presentation, DetailLevel.Style);

        Assert.Contains("\"fill\":{\"type\":\"solid\",\"color\":{\"hex\":\"#FF0000\"}},\"line\":{\"type\":\"solid\",\"color\":{\"hex\":\"#0000FF\"},\"width\":2}", json);
        Assert.Contains(
            "\"format\":{\"alignment\":\"right\",\"lineSpacing\":{\"percent\":100}},\"style\":{\"font\":\"Contoso Sans\",\"size\":24,\"bold\":true,"
            + "\"color\":{\"theme\":\"lt1\",\"hex\":\"" + hex + "\"},\"language\":\"en-US\"}",
            json);
    }

    [TestMethod]
    public void Style_ShowsTheThemeColorOfTheShapeStyleNotThePlaceholderColor()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);

        // A new auto shape declares nothing: its fill and line come from the style matrix of the theme, in the color of its style references.
        _ = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(new Length(0), new Length(0), new Length(914400), new Length(914400)));
        Rgb24 accent = presentation.Masters[0].Theme.Colors[ThemeColorSlot.Accent1]!.Srgb;

        string json = presentation.Describe(new DescribeOptions(DetailLevel.Style)).Deck.ToString();

        Assert.DoesNotContain("phClr", json);
        Assert.Contains($"\"fill\":{{\"type\":\"solid\",\"color\":{{\"theme\":\"accent1\",\"hex\":\"#{accent.R:X2}{accent.G:X2}{accent.B:X2}\"}}}}", json);
        Assert.Contains("\"line\":{\"type\":\"solid\",\"color\":{\"theme\":\"accent1\"", json);
    }
}
