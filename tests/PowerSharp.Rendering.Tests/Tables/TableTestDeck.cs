// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tables;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Tables;

/// <summary>
/// Tables on a slide with the font of <see cref="FitTestDeck"/>: a character of 20 pt is 10 pt wide and a line 24 pt high. The margins of a cell are the
/// default ones, 7.2 pt on the sides and 3.6 pt above and below, so that a line of 20 pt needs 31.2 pt.
/// </summary>
internal sealed class TableTestDeck : IDisposable
{
    private readonly FitTestDeck _deck = new();

    public Presentation Presentation => _deck.Presentation;

    public FontProvider Fonts => _deck.Fonts;

    public TableLayoutOptions Options => new() { Fonts = Fonts };

    public Table Add(double[] columns, double[] rows, double? frameWidth = null)
    {
        var table = new Table([.. columns.Select(Length.FromPoints)], [.. rows.Select(Length.FromPoints)]);
        _deck.Slide.Shapes.Shapes.Add(table);
        table.Transform = new DeclaredTransform(new Point2D(Length.FromPoints(100), Length.FromPoints(50)), new Size2D(Length.FromPoints(frameWidth ?? columns.Sum()), Length.FromPoints(rows.Sum())), null, null, null);
        return table;
    }

    /// <summary>Sets the text of a cell in 20 pt; an empty text sets the size of the paragraph mark.</summary>
    public static TableCell Write(TableCell cell, string text, double size = 20)
    {
        var table = (Table)cell.Row!.Parent!;
        table.SetText(cell.RowIndex, cell.ColumnIndex, text);
        FitTestDeck.SetSize(cell.TextBody!, size);
        if (text.Length == 0)
        {
            cell.TextBody!.Paragraphs[0].EndProperties.Size = Length.FromPoints(size);
        }

        return cell;
    }

    public TableLayout Layout(Table table)
    {
        return TableLayoutEngine.Layout(table, Options);
    }

    public static double[] Points(IEnumerable<Length> lengths)
    {
        return [.. lengths.Select(static length => Math.Round(length.ToPoints(), 2))];
    }

    public static double[] Points(Rect2D bounds)
    {
        return Points([bounds.X, bounds.Y, bounds.Width, bounds.Height]);
    }

    public void Dispose()
    {
        _deck.Dispose();
    }
}
