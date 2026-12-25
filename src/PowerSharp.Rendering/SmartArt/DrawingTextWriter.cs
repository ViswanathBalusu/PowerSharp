// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Rendering.SmartArt.Algorithms;
using PowerSharp.Rendering.SmartArt.TextFit;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>The text of a drawing shape with its place (<c>dsp:txBody</c> and <c>dsp:txXfrm</c>).</summary>
internal sealed record ShapeFrameText(TextBody Body, DeclaredTransform Place);

/// <summary>
/// Writes the text of an output shape in the form of PowerPoint (FR-SMA-202): copies of the paragraphs of the nodes, with the fitted size on what declares none, the paragraph values of the layout and the margins as insets.
/// What the text itself declares stays.
/// </summary>
internal static class DrawingTextWriter
{
    // PowerPoint 16.0 build 20625 writes tab stops of 3.5 times the font size, kerning from 12 pt, and columns 0.1 pt apart (docs/smartart/engine-notes.md).
    private const long TabEmuPerPoint = 44_450;
    private const double KerningPt = 12;
    private const long ColumnGap = 1270;

    /// <summary>Makes the text of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="text3D">The 3D of the text in the quick style, or <see langword="null"/>.</param>
    /// <returns>The text, or <see langword="null"/> for a shape that shows none.</returns>
    internal static ShapeFrameText? Create(OutputShape shape, Text3DSpec? text3D)
    {
        if (shape.TextFrame is not { } frame || shape.Text.Count == 0)
        {
            return null;
        }

        var body = new TextBody();
        WriteProperties(body.Properties, frame, text3D);
        bool hasBullets = shape.Text.Any(static paragraph => paragraph.HasBullet);
        bool keepsSizes = shape.Item.Custom?.CustomText == true;
        foreach (ShownParagraph shown in shape.Text)
        {
            IReadOnlyList<Paragraph> source = shown.Point.TextOrEmpty.Paragraphs;
            int index = shown.Source.SourceIndex;
            Paragraph paragraph = index >= 0 && index < source.Count ? source[index].Clone() : new Paragraph();
            double fitted = shown.HasBullet ? shape.SecondaryPt : shape.PrimaryPt;
            WriteParagraph(paragraph, TextAlgorithm.GetStyle(shape.Item, shown, hasBullets, (float)fitted), shown.HasBullet, fitted);
            WriteRuns(paragraph, keepsSizes ? shown.Source.EndStyle.SizePt : fitted);
            _ = body.AddParagraph(paragraph);
        }

        // The one that a new body has.
        body.RemoveParagraphAt(0);
        return new ShapeFrameText(body, new DeclaredTransform(frame.Bounds.Location, frame.Bounds.Size, frame.Rotation == default ? null : frame.Rotation, null, null));
    }

    private static void WriteProperties(TextBodyProperties properties, ShownTextFrame frame, Text3DSpec? text3D)
    {
        properties.SpaceFirstLastParagraph = false;
        properties.VerticalType = frame.IsVertical ? VerticalTextKind.Vertical : VerticalTextKind.Horizontal;
        properties.Wrap = TextWrapping.Square;
        properties.InsetLeft = ToLength(frame.Margins.Left);
        properties.InsetTop = ToLength(frame.Margins.Top);
        properties.InsetRight = ToLength(frame.Margins.Right);
        properties.InsetBottom = ToLength(frame.Margins.Bottom);
        properties.ColumnCount = 1;
        properties.ColumnSpacing = new Length(ColumnGap);
        properties.Anchor = frame.Anchor;
        properties.AnchorCenter = frame.CentersAnchor;
        properties.Autofit = new Autofit.None();
        properties.Text3D = text3D;
    }

    private static void WriteParagraph(Paragraph paragraph, LayoutParagraphStyle style, bool hasBullet, double size)
    {
        ParagraphProperties properties = paragraph.Properties;
        properties.Level = style.Level;
        properties.MarginLeft ??= ToLength(style.MarginLeftPt);
        properties.Indent ??= ToLength(style.IndentPt);
        properties.Alignment ??= style.Alignment switch
        {
            LayoutAlignment.Left => TextAlignment.Left,
            LayoutAlignment.Right => TextAlignment.Right,
            _ => TextAlignment.Center,
        };
        if (size > 0)
        {
            properties.DefaultTabSize ??= new Length((long)Math.Round(size * TabEmuPerPoint));
        }

        properties.LineSpacing ??= Percent(style.LineSpacing);
        properties.SpaceBefore ??= TextSpacing.FromPercent(Ratio.Zero);
        properties.SpaceAfter ??= Percent(style.SpaceAfter);
        properties.Bullet ??= hasBullet ? new Bullet.Character("\u2022") : new Bullet.None();
    }

    private static void WriteRuns(Paragraph paragraph, double size)
    {
        if (paragraph.Items.Count == 0)
        {
            Write(paragraph.EndProperties);
        }

        foreach (InlineItem item in paragraph.Items)
        {
            switch (item)
            {
                case Run run:
                    Write(run.Properties);
                    break;
                case LineBreak lineBreak:
                    Write(lineBreak.Properties);
                    break;
                case TextField field:
                    Write(field.Properties);
                    break;
            }
        }

        void Write(RunProperties properties)
        {
            if (size > 0)
            {
                properties.Size ??= Length.FromPoints(Math.Round(size, 2));
            }

            properties.KerningMinSize ??= Length.FromPoints(KerningPt);
        }
    }

    private static TextSpacing Percent(LayoutSpacing spacing)
    {
        return TextSpacing.FromPercent(Ratio.FromFraction(Math.Round(spacing.Value, 5)));
    }

    private static Length ToLength(float points)
    {
        return new Length((long)Math.Round(points * 12700.0));
    }
}
