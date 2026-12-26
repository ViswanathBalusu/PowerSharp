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

    // What a paragraph of each level inherits. Nothing that an import writes changes it, but each change makes the presentation look all of it up again.
    private readonly EffectiveParagraphProperties?[] _levels = new EffectiveParagraphProperties?[StyleMapper.MaxLevel + 1];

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
        ParagraphProperties own = paragraph.Properties;
        EffectiveParagraphProperties inherited = InheritedBy(paragraph);
        TextSpacing lineSpacing = own.LineSpacing ?? inherited.LineSpacing;
        double size = SizeOf(paragraph, inherited);
        double single = size * LineHeight;
        double line = lineSpacing.Unit == TextSpacingUnit.Percent ? single * Math.Max(0.1, lineSpacing.Percent.ToFraction()) : lineSpacing.Points.ToPoints();
        double room = Math.Max(1, _width - (own.MarginLeft ?? inherited.MarginLeft).ToPoints() - (own.MarginRight ?? inherited.MarginRight).ToPoints());
        string text = paragraph.Items is [Run only] ? only.Text : string.Concat(paragraph.Items.Select(static item => item is Run run ? run.Text : "\n"));
        int lines = CountLines(text, room, size);
        return (isFirst ? 0 : Space(own.SpaceBefore ?? inherited.SpaceBefore)) + (lines * line) + Space(own.SpaceAfter ?? inherited.SpaceAfter);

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
        double size = Math.Max(1, SizeOf(paragraph, InheritedBy(paragraph)));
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
        int lines = 0;
        ReadOnlySpan<char> rest = text;
        for (int end = rest.IndexOf('\n'); end >= 0; end = rest.IndexOf('\n'))
        {
            lines += TextFiller.CountLines(rest[..end], perLine);
            rest = rest[(end + 1)..];
        }

        return lines + TextFiller.CountLines(rest, perLine);
    }

    // The properties of a paragraph that has none of its own.
    private EffectiveParagraphProperties InheritedBy(Paragraph paragraph)
    {
        int level = paragraph.Level;
        if ((uint)level >= (uint)_levels.Length || paragraph.Body is not { Owner: Shape shape } body || paragraph.Properties.DefaultRunPropertiesOrNull is not null)
        {
            return paragraph.GetEffective();
        }

        return _levels[level] ??= body.ListStyle.Materialize(level, shape);
    }

    private static double SizeOf(Paragraph paragraph, EffectiveParagraphProperties effective)
    {
        return (paragraph.Runs.FirstOrDefault()?.Properties.Size ?? paragraph.EndProperties.Size ?? effective.DefaultRun.Size).ToPoints();
    }
}
