// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tables;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Builds the page of one paragraph (FR-SCN-386). The whole text is laid out, so that the paragraph has the lines, the numbers and the autofit of its slide;
/// the page is as large as its line boxes and has the orientation of the text frame, where lines run along x.
/// </summary>
internal static class ParagraphImageBuilder
{
    /// <summary>Gets the shape whose text has a paragraph, or <see langword="null"/>.</summary>
    internal static Shape? FindShape(Paragraph paragraph)
    {
        return paragraph.Parent is TextBody body ? body.Parent as Shape ?? (body.Parent as TableCell)?.FindAncestor<Table>() : null;
    }

    internal static ScenePage Build(PageBuildRequest request, Shape shape, Paragraph paragraph, SceneComponents components, CancellationToken ct)
    {
        // The builder needs the size of the page, which only the layout tells.
        PageBuildState measuring = new PageBuildState(request, components, SceneBuilder.CreateBuilder(request, default, null), ct).Detach();
        RectangleF area = LayOut(new ElementContext(measuring, shape), paragraph).Area;

        var page = new PageBuildState(request, components, SceneBuilder.CreateBuilder(request, new SizeF(area.Width, area.Height), null), ct);
        using (EmissionScope.Open(page.Builder))
        {
            var element = new ElementContext(page, shape);
            (TextLayout layout, LineRange lines, _, bool isStacked) = LayOut(element, paragraph);
            using ColorModeFilter.ColorModeScope colors = ColorModeFilter.OpenShape(element);
            TextBody body = paragraph.Body!;
            var toPage = Matrix3x2.CreateTranslation(-area.X, -area.Y);
            TextBodyEmitter.Emit(element, new SceneText(element.Ref, body, layout, toPage, area, TextBodyEmitter.GetLinks(body, layout)) { Lines = lines }, isStacked, clip: null);
        }

        return SceneBuilder.Finish(page);
    }

    private static (TextLayout Layout, LineRange Lines, RectangleF Area, bool IsStacked) LayOut(ElementContext element, Paragraph paragraph)
    {
        TextBody body = paragraph.Body!;
        (TextLayout layout, bool isStacked) = element.Shape is Table ? OfCell(element, body) : OfShape(element, body);
        int index = body.Paragraphs.TakeWhile(other => !ReferenceEquals(other, paragraph)).Count();
        int first = -1;
        int count = 0;
        RectangleF? area = null;
        for (int i = 0; i < layout.Lines.Count; i++)
        {
            LayoutLine line = layout.Lines[i];
            if (line.ParagraphIndex != index)
            {
                continue;
            }

            first = first < 0 ? i : first;
            count++;
            area = area is { } before ? VisualBounds.Unite(before, line.Bounds) : line.Bounds;
        }

        // A bullet stands before its line. Its height does not count: the page is as high as the lines.
        foreach (PositionedBullet bullet in layout.Bullets)
        {
            if (bullet.ParagraphIndex == index && area is { } lines)
            {
                area = RectangleF.FromEdges(Math.Min(lines.X, bullet.Bounds.X), lines.Y, Math.Max(lines.Right, bullet.Bounds.Right), lines.Bottom);
            }
        }

        // An empty paragraph has a height only, and one that an overflow hides has nothing; a page has an area.
        RectangleF page = area ?? default;
        page = new RectangleF(page.X, page.Y, Math.Max(1, page.Width), Math.Max(1, page.Height));
        return (layout, new LineRange(Math.Max(0, first), count), page, isStacked);
    }

    // Text on a warp path is drawn with the straight lines that the path would bend.
    private static (TextLayout Layout, bool IsStacked) OfShape(ElementContext element, TextBody body)
    {
        PageBuildState page = element.Page;
        var placement = TextBoxPlacement.Of(element);
        TextLayoutInput input = page.TextInputs.Build(body, placement.Size, placement.RotationDegrees);
        TextLayout layout = page.Request.Caches.TextLayouts.GetOrLayout(input, page.Snapshot.Fonts, SessionFonts.LayoutOptions(page.Options), page.CancellationToken);
        return (layout, TextBodyEmitter.IsStacked(input.Box.VerticalType));
    }

    private static (TextLayout Layout, bool IsStacked) OfCell(ElementContext element, TextBody body)
    {
        CellText text = element.Table.Content.Texts.First(text => ReferenceEquals(text.Body, body));
        return (text.Layout, TextBodyEmitter.IsStacked(text.Box.VerticalType));
    }
}
