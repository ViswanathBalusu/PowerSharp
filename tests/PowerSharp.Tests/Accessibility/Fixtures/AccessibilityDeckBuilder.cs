// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Accessibility.Fixtures;

/// <summary>Generated decks with one accessibility problem each (TR-ENH-011), and what the tests of the repairs share.</summary>
internal static class AccessibilityDeckBuilder
{
    /// <summary>A deck with one slide of the layout with a title only; the title is the backmost shape.</summary>
    public static Presentation NewDeck(out Slide slide, string title = "Results")
    {
        var presentation = Presentation.Create();
        SlideLayout layout = presentation.Masters[0].Layouts.First(static l => l.Shapes.Shapes.Any(static s => s.Placeholder is { Type: PlaceholderType.Title }));
        slide = presentation.Slides.Add(layout);
        foreach (Shape shape in slide.Shapes.Shapes.Where(static s => s.Placeholder is not { Type: PlaceholderType.Title }).ToList())
        {
            _ = slide.Shapes.Shapes.Remove(shape);
        }

        _ = ((AutoShape)slide.Shapes.Shapes[0]).EnsureTextBody().Paragraphs[0].AppendRun(title);
        slide.Shapes.Shapes[0].Name = "Title";
        Place(slide.Shapes.Shapes[0], 50, 20, 600, 60);
        return presentation;
    }

    /// <summary>The bounds in points.</summary>
    public static Rect2D Points(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    public static AutoShape AddText(ShapeCollection shapes, string text, double x, double y, double width = 100, double height = 40)
    {
        AutoShape shape = shapes.AddTextBox(Points(x, y, width, height), text);
        shape.Name = text;
        return shape;
    }

    public static void Place(Shape shape, double x, double y, double width, double height)
    {
        Rect2D bounds = Points(x, y, width, height);
        shape.Transform = new DeclaredTransform(new Point2D(bounds.X, bounds.Y), new Size2D(bounds.Width, bounds.Height), null, null, null);
    }

    public static Shape AddPicture(Presentation presentation, Slide slide, double x, double y, double width, double height)
    {
        Shape picture = slide.Shapes.Shapes.AddPicture(presentation.Images.Add(ObjectDecks.Png).Reference, Points(x, y, width, height));
        picture.AltText = null;
        return picture;
    }

    /// <summary>A table without a header row, whose cells have the given texts.</summary>
    public static Table AddTable(Slide slide, params string[][] rows)
    {
        Table table = slide.Shapes.Shapes.AddTableFromData(rows, Points(50, 100, 600, 40 * rows.Length));
        table.Options = table.Options with { FirstRow = false };
        return table;
    }

    public static IEnumerable<Run> Runs(Table table, int row)
    {
        return table.Rows[row].Cells.SelectMany(static cell => cell.TextBody!.Paragraphs).SelectMany(static paragraph => paragraph.Items).OfType<Run>();
    }

    /// <summary>The names of the shapes from the back to the front.</summary>
    public static string Order(ShapeCollection shapes)
    {
        return string.Join(' ', shapes.Select(static shape => shape.Name));
    }

    public static string Ref(object node)
    {
        return ElementRef.Of(node).ToString();
    }

    public static ApplyResult Apply(Presentation presentation, params DeckOperation[] operations)
    {
        ApplyResult result = presentation.Apply(operations);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join(" | ", result.Errors));
        return result;
    }

    public static JsonElement Data(ApplyResult result)
    {
        return result.Operations[0].Data ?? throw new InvalidOperationException("The result has no data.");
    }

    /// <summary>The refs of the entries of a list in the data of a result.</summary>
    public static string[] Refs(JsonElement data, string list)
    {
        return [.. data.GetProperty(list).EnumerateArray().Select(static entry => entry.ValueKind == JsonValueKind.String ? entry.GetString()! : entry.GetProperty("ref").GetString()!)];
    }

    public static LintFinding[] FindingsOf(Presentation presentation, string rule)
    {
        return [.. new DeckLinter().Lint(presentation).Findings.Where(finding => finding.RuleId == rule)];
    }

    /// <summary>The status of a criterion of WCAG 2.2 in the accessibility report.</summary>
    public static AccessibilityStatus Status(Presentation presentation, string criterion)
    {
        return new AccessibilityReporter().Create(presentation).Criteria.Single(result => result.Id == criterion).Status;
    }
}
