// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.SmartArt.TextFit;

/// <summary>A paragraph that a shape shows.</summary>
/// <param name="Source">The paragraph as the text layout sees it.</param>
/// <param name="Point">The data point it comes from.</param>
/// <param name="Index">Its index in the text of the point.</param>
/// <param name="Level">The level in the drawing, from 0.</param>
/// <param name="HasBullet">Whether it has a bullet and the secondary font size.</param>
/// <param name="IsAligned">Whether the text itself says how it is aligned.</param>
internal sealed record ShownParagraph(LayoutParagraph Source, SmartArtPoint Point, int Index, int Level, bool HasBullet, bool IsAligned = false);

/// <summary>
/// Puts the text of several nodes into one shape (FR-SMA-195). Levels below the first have bullets and the secondary font size; with <c>stBulletLvl</c> 1 the
/// first level has them too and is indented like a second one.
/// </summary>
/// <remarks>
/// Measured in PowerPoint 16.0 build 20625 (docs/smartart/engine-notes.md): the bullets come without the variable <c>bulletEnabled</c>, which only says what a user may do, and
/// 0, 2 and 3 for <c>stBulletLvl</c> give the same.
/// </remarks>
internal static class ChildTextComposer
{
    private const int MaxLevel = 8;

    /// <summary>Gets the paragraphs of an item. An item without the text algorithm shows text only in a shape that is not hidden, and a connector shows none.</summary>
    internal static List<ShownParagraph> Compose(LayoutItem item)
    {
        if (item.Instance.PresentationOf.Count == 0 || (item.Algorithm != AlgorithmType.Text && (item.Algorithm == AlgorithmType.Connector || item.Instance is not { HasShape: true, Shape.HideGeometry: false })))
        {
            return [];
        }

        IReadOnlyList<SmartArtPoint> points = item.Instance.PresentationOf;
        int[] depths = [.. points.Select(DepthOf)];
        int top = depths.Min();
        int shift = item.Parameters.GetInteger(ParameterId.StartBulletLevel, 2) == 1 ? 1 : 0;
        var builder = new TextLayoutInputBuilder();
        var paragraphs = new List<ShownParagraph>();
        for (int i = 0; i < points.Count; i++)
        {
            int level = Math.Min(MaxLevel, depths[i] - top + shift);
            TextBody text = points[i].TextOrEmpty;
            IReadOnlyList<LayoutParagraph> source = builder.Build(text, new SizeF(1000, 1000)).Paragraphs;
            for (int j = 0; j < source.Count; j++)
            {
                bool isAligned = source[j].SourceIndex is var index && index >= 0 && index < text.Paragraphs.Count && text.Paragraphs[index].Properties.Alignment is not null;
                paragraphs.Add(new ShownParagraph(source[j], points[i], j, level, level > 0, isAligned));
            }
        }

        return paragraphs;
    }

    /// <summary>Gets the indent of a bulleted level: a multiple of 4.5 pt that grows with the font size, as PowerPoint writes it.</summary>
    internal static float GetIndent(double sizePt)
    {
        return 4.5f * (sizePt < 12 ? 1 : sizePt < 16 ? 2 : sizePt < 20 ? 3 : sizePt < 28 ? 4 : 5);
    }

    private static int DepthOf(SmartArtPoint point)
    {
        int depth = 0;
        for (SmartArtNode? node = point.IsNode ? point.Node.ParentNode : null; node is not null; node = node.ParentNode)
        {
            depth++;
        }

        return depth;
    }
}
