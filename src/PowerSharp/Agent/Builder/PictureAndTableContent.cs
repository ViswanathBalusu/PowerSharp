// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Builder;

/// <summary>Finds the images of an outline: through the resolver of the caller, or as a reference to an image of the template. Nothing is fetched (FR-AIX-183).</summary>
internal static class PictureContent
{
    /// <summary>Returns the image, or <see langword="null"/> with the code of the reason.</summary>
    internal static PresentationImage? Resolve(Presentation presentation, BuildOptions options, Presentation? template, string source, out string code)
    {
        code = "PSA1402";
        ReadOnlyMemory<byte>? data = options.ResolveImage?.Invoke(source);
        if (data is null && (presentation.Images.Find(source) ?? template?.Images.Find(source)) is { } known)
        {
            data = known.ReadAllBytes();
        }

        if (data is not { } bytes)
        {
            return null;
        }

        code = "PSA1401";
        try
        {
            return presentation.Images.Add(bytes);
        }
        catch (PowerSharpException)
        {
            return null;
        }
    }

    /// <summary>Puts the image into an empty placeholder, or into a rectangle of the slide.</summary>
    internal static PictureFrame Place(ShapeCollection shapes, Shape? placeholder, Rect2D bounds, PresentationImage image, OutlineImage source)
    {
        PictureFrame frame = placeholder is not null ? shapes.InsertPicture(placeholder, image.Reference) : shapes.AddPicture(image.Reference, bounds);
        if (frame.NaturalSize is { } size && size.Width.Emu > 0 && size.Height.Emu > 0 && !bounds.IsEmpty)
        {
            Rect2D target = source.Fit == PictureFit.Cover ? bounds : Inside(bounds, size);
            frame.Transform = new DeclaredTransform(target.Location, target.Size, null, null, null);
            frame.CropToFill(source.FocalPoint is { } focus ? new FocalPoint(Math.Clamp(focus.X, 0, 1), Math.Clamp(focus.Y, 0, 1)) : null);
        }

        frame.AltText = string.IsNullOrWhiteSpace(source.AltText) ? null : MarkdownSubset.Clean(source.AltText);
        return frame;
    }

    private static Rect2D Inside(Rect2D bounds, Size2D size)
    {
        double scale = Math.Min((double)bounds.Width.Emu / size.Width.Emu, (double)bounds.Height.Emu / size.Height.Emu);
        var width = new Length((long)Math.Round(size.Width.Emu * scale));
        var height = new Length((long)Math.Round(size.Height.Emu * scale));
        return new Rect2D(new Length(bounds.X.Emu + ((bounds.Width.Emu - width.Emu) / 2)), new Length(bounds.Y.Emu + ((bounds.Height.Emu - height.Emu) / 2)), width, height);
    }
}

/// <summary>The rows of a table piece. The first one is the header when <paramref name="HasHeader"/> is <see langword="true"/>.</summary>
internal sealed record TableRows(IReadOnlyList<IReadOnlyList<string>> Rows, bool HasHeader)
{
    /// <summary>Makes the rows of an outline table equally long.</summary>
    internal static TableRows? Of(OutlineTable? table)
    {
        int columns = table?.Rows.Max(static row => (int?)row.Count) ?? 0;
        return columns == 0
            ? null
            : new TableRows([.. table!.Rows.Select(row => (IReadOnlyList<string>)[.. Enumerable.Range(0, columns).Select(i => i < row.Count ? MarkdownSubset.Clean(row[i]) : string.Empty)])], table.HeaderRow);
    }

    /// <summary>Shows the data of a chart as a table: a row for each category and a column for each series.</summary>
    internal static TableRows? Of(OutlineChart? chart)
    {
        if (chart is null || chart.Series.Count == 0)
        {
            return null;
        }

        int rows = Math.Max(chart.Categories.Count, chart.Series.Max(static series => series.Values.Count));
        return new TableRows(
            [
                [MarkdownSubset.Clean(chart.Title ?? string.Empty), .. chart.Series.Select(static series => MarkdownSubset.Clean(series.Name))],
                .. Enumerable.Range(0, rows).Select(row => (IReadOnlyList<string>)
                [
                    row < chart.Categories.Count ? MarkdownSubset.Clean(chart.Categories[row]) : string.Empty,
                    .. chart.Series.Select(series => row < series.Values.Count && series.Values[row] is { } value ? value.ToString(CultureInfo.InvariantCulture) : string.Empty),
                ]),
            ],
            HasHeader: true);
    }
}

/// <summary>Makes the tables of outlines, in the default table style of the deck.</summary>
/// <remarks>
/// The columns share the width by the length of their text, and columns of numbers are aligned to the right. A table that is too high goes through the steps of the
/// overflow policy: autofit and shrink both mean smaller text, because tables have no autofit, and split continues the rows on the next slide below the same header.
/// Heights are estimates without fonts: a character is 0.55 times as wide as the font size and a line 1.2 times as high.
/// </remarks>
internal static class TableContent
{
    private const double DefaultSize = 18;
    private const double CharacterWidth = 0.55;
    private const double LineHeight = 1.2;
    private const double SideInsets = 14.4;
    private const double TopInsets = 7.2;

    // A sign inside a text makes it a date, a range or a phone number.
    private static readonly char[] s_signs = ['+', '-', '\u2212'];

    /// <summary>Adds the table at a position of the collection, and returns the rows that did not fit when the policy splits.</summary>
    internal static (Table Table, OverflowStep? Step, bool Overflowed, double FontSizePoints, TableRows? Remaining) Place(
        ShapeCollection shapes, int index, Placeholder? placeholder, Rect2D bounds, TableRows content, OverflowPolicy policy, bool canSplit, bool isContinued, Guid defaultStyle)
    {
        double[] widths = Widths(content, bounds.Width.ToPoints());
        double size = DefaultSize;
        double room = bounds.Height.ToPoints();
        double[] heights = Heights(content, widths, size);
        bool overflows = heights.Sum() > room;
        OverflowStep? done = null;
        TableRows shown = content;
        TableRows? rest = null;
        foreach (OverflowStep step in overflows ? TextFiller.StepsOf(policy, canSplit && isContinued) : [])
        {
            if (step is OverflowStep.Autofit or OverflowStep.Shrink)
            {
                double smaller = DefaultSize;
                while (smaller - 1 >= policy.MinFontSizePoints && Heights(content, widths, smaller).Sum() > room)
                {
                    smaller--;
                }

                if (Heights(content, widths, smaller).Sum() <= room)
                {
                    (size, done) = (smaller, step);
                }
            }
            else if (step == OverflowStep.Split && canSplit && Split(content, heights, room) is { } parts)
            {
                (shown, rest) = parts;
                done = step;
            }
            else if (step == OverflowStep.Error)
            {
                done = step;
            }

            if (done is not null)
            {
                break;
            }
        }

        heights = Heights(shown, widths, size);
        Table table = TableFactory.Create([.. widths.Select(Length.FromPoints)], [.. heights.Select(Length.FromPoints)], bounds.Location, shapes.FindPresentation());
        table.Placeholder = placeholder;
        table.Transform = new DeclaredTransform(bounds.Location, new Size2D(bounds.Width, Length.FromPoints(heights.Sum())), null, null, null);
        shapes.Insert(index, table);
        table.Style = new TableStyleIdReference(defaultStyle);
        table.Options = table.Options with { FirstRow = content.HasHeader, BandedRows = true };
        bool[] numbers = [.. Enumerable.Range(0, widths.Length).Select(column => IsNumeric(content, column))];
        for (int row = 0; row < shown.Rows.Count; row++)
        {
            for (int column = 0; column < widths.Length; column++)
            {
                TextBody body = table[row, column].EnsureTextBody();
                body.SetText(shown.Rows[row][column]);
                foreach (Paragraph paragraph in body.Paragraphs)
                {
                    paragraph.Properties.Alignment = numbers[column] ? TextAlignment.Right : null;
                    if (size < DefaultSize)
                    {
                        foreach (Run run in paragraph.Runs)
                        {
                            run.Properties.Size = Length.FromPoints(size);
                        }

                        paragraph.EndProperties.Size = Length.FromPoints(size);
                    }
                }
            }
        }

        return (table, done, overflows, size, rest);
    }

    private static (TableRows Shown, TableRows Remaining)? Split(TableRows content, double[] heights, double room)
    {
        int header = content.HasHeader ? 1 : 0;
        double used = header == 1 ? heights[0] : 0;
        int count = header;
        while (count < heights.Length && used + heights[count] <= room)
        {
            used += heights[count++];
        }

        if (count == header)
        {
            return null;
        }

        // The rows are shared evenly over the slides.
        int body = heights.Length - header;
        int slides = (int)Math.Ceiling((double)body / (count - header));
        count = Math.Min(count, header + (int)Math.Ceiling((double)body / slides));
        return (content with { Rows = [.. content.Rows.Take(count)] }, content with { Rows = [.. content.Rows.Take(header), .. content.Rows.Skip(count)] });
    }

    private static double[] Widths(TableRows content, double total)
    {
        double[] weights = [.. Enumerable.Range(0, content.Rows[0].Count).Select(column => Math.Clamp(content.Rows.Max(row => (double)row[column].Length), 6, 40))];
        double sum = weights.Sum();
        return [.. weights.Select(weight => Math.Max(1, total * weight / sum))];
    }

    private static double[] Heights(TableRows content, double[] widths, double size)
    {
        return
        [
            .. content.Rows.Select(row => (LineHeight * size * row.Select((text, column) =>
                text.Split('\n').Sum(line => TextFiller.CountLines(line, (widths[column] - SideInsets) / (CharacterWidth * size)))).Max()) + TopInsets),
        ];
    }

    private static bool IsNumeric(TableRows content, int column)
    {
        string[] cells = [.. content.Rows.Skip(content.HasHeader ? 1 : 0).Select(row => row[column].Trim()).Where(static text => text.Length > 0)];
        return cells.Length > 0 && cells.All(static text => text.Any(char.IsAsciiDigit) && text.LastIndexOfAny(s_signs) <= 0 && text.All(static c => char.IsAsciiDigit(c) || " \u00A0.,%+-\u2212$\u20AC\u00A3".Contains(c, StringComparison.Ordinal)));
    }
}
