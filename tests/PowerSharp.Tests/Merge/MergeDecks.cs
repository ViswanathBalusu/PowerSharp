// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diffing;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Tests.DeckMerge;

/// <summary>A base deck and two edited copies of it.</summary>
internal sealed class MergeDecks : IDisposable
{
    public MergeDecks(Action<Presentation>? ours = null, Action<Presentation>? theirs = null, Action<Presentation>? arrange = null)
    {
        Base = Start(arrange);
        Ours = Copy(Base);
        Theirs = Copy(Base);
        ours?.Invoke(Ours);
        theirs?.Invoke(Theirs);
    }

    public Presentation Base { get; }

    public Presentation Ours { get; }

    public Presentation Theirs { get; }

    public MergeResult Merge(MergePolicy policy = MergePolicy.Fail)
    {
        return Presentation.Merge(Base, Ours, Theirs, new PowerSharp.Diffing.MergeOptions { Policy = policy });
    }

    public static Rect2D Box(double x, double y, double width = 200, double height = 60)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    /// <summary>Three slides: "Text" and "Box", "Table" and two boxes with a connector, and one box.</summary>
    public static Presentation Start(Action<Presentation>? arrange = null)
    {
        using var deck = Presentation.Create();
        Slide first = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        first.Shapes.Shapes.AddTextBox(Box(50, 50, 400, 120), "First point\nSecond point\nThird point").Name = "Text";
        first.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(50, 200)).Name = "Box";
        Slide second = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        Table table = second.Shapes.Shapes.AddTable(2, 2, Box(50, 50, 400, 100));
        table.Name = "Table";
        for (int i = 0; i < 4; i++)
        {
            table[i / 2, i % 2].EnsureTextBody().SetText("Cell " + (char)('A' + i));
        }

        AutoShape left = second.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(50, 250, 100));
        left.Name = "Left";
        AutoShape right = second.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(350, 250, 100));
        right.Name = "Right";
        second.Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(left, 3), ConnectorEndpoint.To(right, 1)).Name = "Line";
        deck.Slides.Add(deck.Masters[0].Layouts[6]).Shapes.Shapes.AddTextBox(Box(50, 50), "The end").Name = "End";
        deck.Properties.Core.Title = "Start";
        arrange?.Invoke(deck);
        return Copy(deck);
    }

    public static Presentation Copy(Presentation deck)
    {
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx);
        return Presentation.Load(stream.ToArray());
    }

    public static Shape Find(Presentation deck, string name)
    {
        return deck.Slides.SelectMany(static slide => slide.Shapes.Descendants()).Single(shape => shape.Name == name);
    }

    public static TextBody TextOf(Presentation deck, string name)
    {
        return ((AutoShape)Find(deck, name)).EnsureTextBody();
    }

    public static string Lines(Presentation deck, string name)
    {
        return string.Join('|', TextOf(deck, name).Paragraphs.Select(static paragraph => paragraph.Text));
    }

    public static void Move(Presentation deck, string name, double x, double y)
    {
        Shape shape = Find(deck, name);
        shape.Transform = shape.Transform! with { Offset = Box(x, y).Location };
    }

    public static void Fill(Presentation deck, string name, byte red, byte green, byte blue)
    {
        ((AutoShape)Find(deck, name)).Format.Fill = PowerSharp.Formatting.Fill.Solid(PowerSharp.Primitives.Colors.ColorSpec.FromSrgb(red, green, blue));
    }

    public static string Conflicts(MergeResult result)
    {
        return string.Join('\n', result.Conflicts);
    }

    public void Dispose()
    {
        Base.Dispose();
        Ours.Dispose();
        Theirs.Dispose();
    }
}
