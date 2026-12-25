// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Html;

/// <summary>Estimates the space that text takes without fonts: a character is half as wide as its size and a line 1.2 times as high (spec 31 section 6.10).</summary>
internal sealed class TextRoom
{
    private const double CharacterWidth = 0.5;
    private const double LineHeight = 1.2;
    private const double Tolerance = 1e-6;

    private readonly double _width;

    /// <summary>Initializes the space of a shape.</summary>
    /// <param name="shape">The shape with the text.</param>
    /// <param name="body">Its text body.</param>
    internal TextRoom(Shape shape, TextBody body)
    {
        Rect2D bounds = shape.GetSlideBounds(BoundsKind.Frame);
        EffectiveTextBodyProperties box = body.GetEffective();
        double width = (bounds.Width - box.InsetLeft - box.InsetRight).ToPoints();
        double height = (bounds.Height - box.InsetTop - box.InsetBottom).ToPoints();
        if (box.VerticalType is not (VerticalTextKind.Horizontal or VerticalTextKind.Unknown))
        {
            (width, height) = (height, width);
        }

        int columns = Math.Max(box.ColumnCount, 1);
        _width = Math.Max(1, (width - ((columns - 1) * box.ColumnSpacing.ToPoints())) / columns);
        Height = Math.Max(0, height * columns);
        InsetHeight = (box.InsetTop + box.InsetBottom).ToPoints();
    }

    /// <summary>Gets the height for text in points.</summary>
    internal double Height { get; }

    /// <summary>Gets the height of the margins above and below the text in points.</summary>
    internal double InsetHeight { get; }

    /// <summary>Tells whether text of a height fits.</summary>
    /// <param name="height">The height in points.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal bool Holds(double height)
    {
        return height <= Height + Tolerance;
    }

    /// <summary>Gets the height of a paragraph of the text body.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="isFirst">Whether it is the first one, which has no space before it.</param>
    /// <returns>The height in points, with the space around it.</returns>
    internal double HeightOf(Paragraph paragraph, bool isFirst)
    {
        EffectiveParagraphProperties effective = paragraph.GetEffective();
        double size = SizeOf(paragraph, effective);
        double single = size * LineHeight;
        double line = effective.LineSpacing.Unit == TextSpacingUnit.Percent ? single * Math.Max(0.1, effective.LineSpacing.Percent.ToFraction()) : effective.LineSpacing.Points.ToPoints();
        double room = Math.Max(1, _width - effective.MarginLeft.ToPoints() - effective.MarginRight.ToPoints());
        int lines = CountLines(string.Concat(paragraph.Items.Select(static item => item is Run run ? run.Text : "\n")), room, size);
        return (isFirst ? 0 : Space(effective.SpaceBefore)) + (lines * line) + Space(effective.SpaceAfter);

        double Space(TextSpacing spacing)
        {
            return spacing.Unit == TextSpacingUnit.Percent ? spacing.Percent.ToFraction() * single : spacing.Points.ToPoints();
        }
    }

    /// <summary>Gets a number of characters that is certainly more than the space holds.</summary>
    /// <param name="paragraph">A paragraph of the text body.</param>
    /// <returns>The number.</returns>
    internal int MostCharacters(Paragraph paragraph)
    {
        double size = Math.Max(1, SizeOf(paragraph, paragraph.GetEffective()));
        double lines = Math.Ceiling(Height / (size * LineHeight)) + 1;
        return (int)Math.Min(int.MaxValue / 2, 200 + (8 * lines * Math.Ceiling(_width / (size * CharacterWidth))));
    }

    /// <summary>Gets the height of paragraphs that are in no text body yet.</summary>
    /// <param name="blocks">The paragraphs.</param>
    /// <param name="widthPoints">The width of the text in points.</param>
    /// <param name="sizePoints">The font size of text without one of its own.</param>
    /// <returns>The height in points.</returns>
    internal static double Estimate(IReadOnlyList<HtmlTextBlock> blocks, double widthPoints, double sizePoints)
    {
        double height = 0;
        foreach (HtmlTextBlock block in blocks)
        {
            InlineFormat format = block.Items.Count > 0 ? block.Items[0].Format : block.Format;
            double size = format.IsSizeDeclared ? format.FontSizePoints : sizePoints;
            double room = Math.Max(1, widthPoints - Math.Max(0, block.MarginLeft ?? 0));
            height += (CountLines(block.Text, room, size) * size * LineHeight) + (block.SpaceBefore ?? 0) + (block.SpaceAfter ?? 0);
        }

        return height;
    }

    private static int CountLines(string text, double widthPoints, double sizePoints)
    {
        double perLine = widthPoints / (CharacterWidth * sizePoints);
        if (!text.Contains('\n', StringComparison.Ordinal))
        {
            return TextFiller.CountLines(text, perLine);
        }

        return text.Split('\n').Sum(line => TextFiller.CountLines(line, perLine));
    }

    private static double SizeOf(Paragraph paragraph, EffectiveParagraphProperties effective)
    {
        return (paragraph.Runs.FirstOrDefault()?.Properties.Size ?? paragraph.EndProperties.Size ?? effective.DefaultRun.Size).ToPoints();
    }
}
