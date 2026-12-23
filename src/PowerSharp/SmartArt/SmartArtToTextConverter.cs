// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.SmartArt;

/// <content>Conversion to a bulleted text box (spec 18 section 6.14).</content>
public sealed partial class SmartArtFrame
{
    // The indent that PowerPoint gives a level of a bulleted list.
    private const long IndentPerLevel = 228_600;

    /// <summary>
    /// Replaces the frame with a text box of the same place, ID, name and alternative text that holds one paragraph for each node in pre-order, at the level of
    /// the node less one, with the formatting of the node text (FR-SMA-267). Further paragraphs of a node follow as lines of its paragraph. Animations of
    /// single elements of the diagram are removed.
    /// </summary>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <returns>The text box. The frame is on no page afterwards.</returns>
    /// <exception cref="InvalidOperationException">The frame is on no page; nothing changes.</exception>
    public AutoShape ConvertToText(ConvertToTextOptions? options = null)
    {
        if (ParentCollection is not { } shapes || Tree is not { } tree || Presentation is null)
        {
            throw new InvalidOperationException("Only a diagram on a page can be converted to text.");
        }

        options ??= new ConvertToTextOptions();
        ShapeFrame place = GetEffectiveFrame().Value;
        var box = new AutoShape
        {
            IsTextBox = true,
            Name = Name,
            AltText = AltText,
            AltTextTitle = AltTextTitle,
            DeclaredDecorative = DeclaredDecorative,
            IsHidden = IsHidden,
            DeclaredTransform = new DeclaredTransform(
                place.Offset,
                new Primitives.Geometry.Size2D(place.Width, place.Height),
                place.Rotation == default ? null : place.Rotation,
                place.FlipHorizontal ? true : null,
                place.FlipVertical ? true : null),
            DeclaredGeometry = PresetGeometry.Create(PresetShape.Rectangle),
        };

        var body = new TextBody();
        foreach (SmartArtNode node in SmartArtTextScope.Nodes(Diagram, options.IncludeHiddenNodes))
        {
            _ = body.AddParagraph(ParagraphOf(node, options));
        }

        if (body.Paragraphs.Count > 1)
        {
            body.RemoveParagraphAt(0);
        }

        ((ITextBodyOwner)box).SetTextBody(body);
        using (ChangeBatch.Begin(tree))
        {
            SmartArtAnimationTargets.OnConverted(this);
            shapes.ReplaceKeepingId(this, box);
            box.CopyHyperlinksFrom(this);
        }

        return box;
    }

    private Paragraph ParagraphOf(SmartArtNode node, ConvertToTextOptions options)
    {
        TextBody? source = node.Point.TextBody?.Clone();
        Paragraph paragraph;
        if (source is null)
        {
            paragraph = new TextBody().Paragraphs[0].Clone();
        }
        else
        {
            SmartArtConverter.RemoveRelationships(source);
            paragraph = source.Paragraphs[0].Clone();
            for (int i = 1; i < source.Paragraphs.Count; i++)
            {
                _ = paragraph.AppendLineBreak();
                paragraph.AppendCopiesOf(source.Paragraphs[i]);
            }
        }

        int level = Math.Clamp(node.Level - 1, 0, 8);
        paragraph.Properties.Level = level;
        if (options.Bullets)
        {
            paragraph.Properties.Bullet = new Bullet.Character("\u2022");
            paragraph.Properties.MarginLeft = new Length(IndentPerLevel * (level + 1));
            paragraph.Properties.Indent = new Length(-IndentPerLevel);
        }
        else
        {
            paragraph.Properties.Bullet = new Bullet.None();
            paragraph.Properties.MarginLeft = new Length(IndentPerLevel * level);
            paragraph.Properties.Indent = new Length(0);
        }

        // The size that the text is fitted to, when a current drawing knows it.
        if (node.Format.FindPrimary() is { } primary && SmartArtEffectiveValues.FittedSize(Diagram, primary.Point) is { } fitted)
        {
            foreach (Run run in paragraph.Runs)
            {
                run.Properties.Size ??= fitted;
            }
        }

        return paragraph;
    }
}
