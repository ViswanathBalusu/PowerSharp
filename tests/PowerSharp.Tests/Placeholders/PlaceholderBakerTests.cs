// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Slides;

namespace PowerSharp.Tests.Placeholders;

/// <summary>T07.09.03: what a placeholder inherits, declared on itself, resolves to the same values, with its counterparts and without them.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-028")]
[Requirement("FR-DOM-109")]
public sealed class PlaceholderBakerTests
{
    [TestMethod]
    [DataRow("title")]
    [DataRow("body@1")]
    [DataRow("pic@1")]
    public void Bake_KeepsEveryEffectiveValue(string placeholder)
    {
        (Presentation presentation, Shape shape) = Deck(placeholder);
        string before = Snapshot(shape);
        StringAssert.Contains(before, "x=1000 y=2000", StringComparison.Ordinal);

        PlaceholderBaker.Bake(shape);
        Assert.AreEqual(before, Snapshot(shape));

        // Without its counterpart the shape looks the same: nothing is inherited from the layout any more.
        shape.Placeholder = shape.Placeholder!.Value with { Index = Placeholder.NoLayoutCounterpart };
        Assert.IsNull(shape.GetPlaceholderParent());
        Assert.AreEqual(before, Snapshot(shape));

        long version = presentation.Version;
        PlaceholderBaker.Bake(shape);
        Assert.AreEqual(version, presentation.Version, "Nothing is left to declare.");
    }

    [TestMethod]
    public void Bake_WithTheMasterText_KeepsTheLookUnderAnotherMasterText()
    {
        (Presentation presentation, Shape shape) = Deck("title");
        string before = Snapshot(shape);

        PlaceholderBaker.Bake(shape, includeMasterText: true);
        presentation.Masters[0].TextStyles.Title.GetOrCreateLevel(0).DefaultRunProperties.Italic = false;
        presentation.Masters[0].TextStyles.Title.GetOrCreateLevel(0).DefaultRunProperties.Size = Length.FromPoints(9);

        Assert.AreEqual(before, Snapshot(shape));
    }

    [TestMethod]
    public void Bake_OwnValuesWin_AndOtherShapesStay()
    {
        (Presentation presentation, Shape shape) = Deck("title");
        var title = (AutoShape)shape;
        title.TextBody!.Properties.Anchor = TextAnchor.Bottom;
        title.Format.Fill = new SolidFill(ColorSpec.FromSrgb(new Rgb24(0x12, 0x34, 0x56)));
        PlaceholderBaker.Bake(title);
        Assert.AreEqual(TextAnchor.Bottom, title.TextBody.Properties.Anchor);
        Assert.AreEqual(new SolidFill(ColorSpec.FromSrgb(new Rgb24(0x12, 0x34, 0x56))), title.Format.Fill);

        AutoShape free = presentation.Slides[0].Shapes.Shapes.AddTextBox(Rect(1, 2, 3, 4), "free");
        long version = presentation.Version;
        PlaceholderBaker.Bake(free);
        Assert.AreEqual(version, presentation.Version);
    }

    // A layout with every kind of declared value and a slide whose placeholder declares none.
    private static (Presentation Presentation, Shape Shape) Deck(string placeholder)
    {
        Presentation presentation = SlideEditDeck.New();
        SlideMaster master = presentation.Masters[0];
        master.TextStyles.Title.GetOrCreateLevel(0).DefaultRunProperties.Italic = true;
        master.TextStyles.Title.GetOrCreateLevel(0).DefaultRunProperties.Size = Length.FromPoints(44);
        master.TextStyles.Body.GetOrCreateLevel(1).DefaultRunProperties.Size = Length.FromPoints(24);
        SlideLayout layout = SlideEditDeck.AddLayout(presentation, placeholder);
        var source = (AutoShape)layout.Shapes.Shapes[0];
        source.Transform = new DeclaredTransform(new Point2D(new Length(1000), new Length(2000)), new Size2D(new Length(3000), new Length(4000)), Angle.FromDegrees(30), true, null);
        source.Geometry = PresetGeometry.Create(PresetShape.Ellipse);
        source.Format.Fill = new SolidFill(ColorSpec.FromSrgb(new Rgb24(0xAA, 0x55, 0x00)));
        source.Format.Line = new LineProperties(width: new Length(38100), dash: new PresetDash(PresetLineDash.Dash));
        source.TextBody!.Properties.Anchor = TextAnchor.Center;
        source.TextBody.Properties.InsetLeft = new Length(12345);
        source.TextBody.Properties.VerticalType = VerticalTextKind.Vertical270;
        source.TextBody.Properties.ColumnCount = 2;
        ParagraphProperties level = source.TextBody.ListStyle.GetOrCreateLevel(0);
        level.Alignment = TextAlignment.Right;
        level.MarginLeft = new Length(77700);
        level.DefaultRunProperties.Bold = true;
        level.DefaultRunProperties.Fill = new SolidFill(ColorSpec.FromSrgb(new Rgb24(0x00, 0xAA, 0x00)));

        Slide slide = presentation.Slides.Add(layout);
        Shape shape = slide.Shapes.Shapes[0];
        if (placeholder.StartsWith("pic", StringComparison.Ordinal))
        {
            Placeholder marker = shape.Placeholder!.Value;
            slide.Shapes.Shapes.RemoveAt(0);
            shape = new PictureFrame { Placeholder = marker };
            slide.Shapes.Shapes.Add(shape);
        }
        else
        {
            _ = ((AutoShape)shape).TextBody!.Paragraphs[0].AppendRun("text");
        }

        return (presentation, shape);
    }

    private static string Snapshot(Shape shape)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        EffectiveShapeFormat format = FormatResolver.Resolve(FormatQuery.Of(shape, null));
        string text = string.Empty;
        if (shape is AutoShape { TextBody: { } body })
        {
            Paragraph paragraph = body.Paragraphs[0];
            text = paragraph.GetEffective() + "\n" + ((Run)paragraph.Items[0]).GetEffective() + "\n" + body.GetEffective() + "\n" + body.ListStyle.Materialize(1, shape);
        }

        ShapeGeometry geometry = shape is PictureFrame picture ? picture.GetEffectiveGeometry().Value : ((AutoShape)shape).GetEffectiveGeometry().Value;
        return $"x={frame.X.Emu} y={frame.Y.Emu} {frame}\n{((PresetGeometry)geometry).Preset}\n{format.Fill.Value}\n{format.Line.IsVisible} {format.Line.Width.Value} {format.Line.Dash.Value} {format.Line.Fill.Value}\n{format.Effects.Value}\n{text}";
    }

    private static Rect2D Rect(long x, long y, long width, long height)
    {
        return new Rect2D(new Length(x), new Length(y), new Length(width), new Length(height));
    }
}
