// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Navigation;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Structure;

/// <summary>A link of a page.</summary>
/// <param name="Quad">The region in default user space.</param>
/// <param name="Action">What the link does.</param>
/// <param name="Source">The hyperlink: regions with the same one are parts of one link.</param>
/// <param name="Tooltip">The screen tip, or <see langword="null"/>.</param>
/// <param name="Target">Where the link goes, for a link without a screen tip and without text.</param>
internal sealed record PdfPageLink(PdfQuad Quad, PdfLinkAction Action, object Source, string? Tooltip, string Target);

/// <summary>
/// Puts the link annotations of a page into the structure tree (spec 27 FR-PDF-237, FR-PDF-238; ISO 32000-1 section 14.7.4.3, ISO 14289-1
/// section 7.18): a <c>Link</c> element with the text of the link and a reference to each of its annotations.
/// </summary>
/// <remarks>
/// The display list has no tags for links, so the text of a link is found by its place: a glyph run whose middle is in the region of a link
/// belongs to it. A link without such text, for example that of a picture, becomes an element of its own at the end of the page.
/// </remarks>
internal sealed class AnnotationStructureWriter
{
    private readonly PdfStructureBuilder _structure;
    private readonly PdfObjectWriter _objects;
    private readonly double _pageHeight;
    private readonly List<Region> _regions;
    private readonly List<Region> _ordered = [];
    private readonly Dictionary<object, LinkText> _links = new(ReferenceEqualityComparer.Instance);

    /// <summary>Starts the links of a page.</summary>
    /// <param name="structure">The structure, whose page has begun.</param>
    /// <param name="objects">Allocates the annotations.</param>
    /// <param name="links">The links.</param>
    /// <param name="pageHeight">The height of the page in units of default user space.</param>
    public AnnotationStructureWriter(PdfStructureBuilder structure, PdfObjectWriter objects, IReadOnlyList<PdfPageLink> links, double pageHeight)
    {
        ArgumentNullException.ThrowIfNull(structure);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(links);
        _structure = structure;
        _objects = objects;
        _pageHeight = pageHeight;

        // The smallest region wins: the link of a word is in front of the link of its shape.
        _regions = [.. links.Select(static link => new Region(link)).OrderBy(static region => QuadPointsBuilder.Area(region.Link.Quad))];
    }

    /// <summary>Finds the link that a run belongs to.</summary>
    /// <param name="run">The run.</param>
    /// <param name="toPage">The matrix from the space of the run to the page, y down.</param>
    /// <returns>The region of the link, or <see langword="null"/>.</returns>
    public Region? Find(GlyphRun run, in PdfMatrix toPage)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (_regions.Count == 0 || run.GlyphCount == 0 || _structure.Current.Role is StructureRole.Lbl or StructureRole.Figure or StructureRole.Formula)
        {
            return null;
        }

        PointF first = run.GetGlyphOrigin(0);
        PointF last = run.GetGlyphOrigin(run.GlyphCount - 1);
        bool isVertical = run.Orientation != GlyphOrientation.Horizontal;
        double x = ((first.X + (double)last.X) / 2) + (isVertical ? 0 : 0.1 * run.EmSize);
        double y = ((first.Y + (double)last.Y) / 2) + (isVertical ? 0.3 : -0.3) * run.EmSize;
        var point = new Vector2((float)((x * toPage.A) + (y * toPage.C) + toPage.E), (float)(_pageHeight - ((x * toPage.B) + (y * toPage.D) + toPage.F)));
        return _regions.Find(region => Contains(region.Link.Quad, point));
    }

    /// <summary>Opens the element of a link for a run, a new one when the link has none in the open element.</summary>
    /// <param name="region">The region of the link.</param>
    /// <param name="run">The run.</param>
    public void Open(Region region, GlyphRun run)
    {
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(run);
        if (_links.TryGetValue(region.Link.Source, out LinkText? link) && link.Element.Parent == _structure.Current)
        {
            _structure.Reopen(link.Element);
        }
        else
        {
            _structure.Open(new StructureTag(StructureRole.Link));
            link = new LinkText(_structure.Current);
            _links[region.Link.Source] = link;
        }

        Add(region, link, run);
    }

    /// <summary>Adds a run of the open link, which may be in another of its regions.</summary>
    /// <param name="region">The region of the run.</param>
    /// <param name="run">The run.</param>
    public void Continue(Region region, GlyphRun run)
    {
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(run);
        Add(region, _links[region.Link.Source], run);
    }

    /// <summary>Makes elements for the links that have no text and writes all annotations.</summary>
    /// <param name="packer">Writes the annotations.</param>
    /// <param name="quadPoints">Whether annotations may have <c>/QuadPoints</c>.</param>
    /// <returns>The object numbers of the annotations in structure order, for <c>/Annots</c>.</returns>
    public int[] Finish(ObjectStreamPacker packer, bool quadPoints)
    {
        ArgumentNullException.ThrowIfNull(packer);
        List<Region> remaining = _regions.FindAll(static region => region.Text is null);
        if (remaining.Count > 0)
        {
            PdfStructureElement? section = _structure.PageElement;
            if (section is not null)
            {
                _structure.Reopen(section);
            }

            foreach (IGrouping<object, Region> link in remaining.GroupBy(static region => region.Link.Source, ReferenceEqualityComparer.Instance))
            {
                string? description = GetFigureText(section, link.First().Link.Quad);
                _structure.Open(new StructureTag(StructureRole.Link));
                var text = new LinkText(_structure.Current);
                _ = text.Text.Append(description);
                foreach (Region region in link)
                {
                    AddAnnotation(region, text);
                }

                _structure.Close();
            }

            if (section is not null)
            {
                _structure.Close();
            }
        }

        foreach (Region region in _ordered)
        {
            PdfPageLink link = region.Link;
            string text = string.Join(' ', region.Text!.Text.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            string contents = !string.IsNullOrWhiteSpace(link.Tooltip) ? link.Tooltip : text.Length > 0 ? text : link.Target;
            LinkAnnotationWriter.Write(packer.BeginObject(region.Number), link.Quad, link.Action, quadPoints, contents, region.Key);
            packer.EndObject();
        }

        return [.. _ordered.Select(static region => region.Number)];
    }

    // The alternate text of the figure in the region of a link.
    private string? GetFigureText(PdfStructureElement? section, in PdfQuad quad)
    {
        if (section is null)
        {
            return null;
        }

        foreach (PdfStructureElement element in PdfStructureBuilder.GetElements(section))
        {
            if (element.Tag is { Role: StructureRole.Figure, AlternateText: { Length: > 0 } text, BoundingBox: { } box }
                && Contains(quad, new Vector2(box.X + (box.Width / 2), (float)(_pageHeight - box.Y - (box.Height / 2)))))
            {
                return text;
            }
        }

        return null;
    }

    private static bool Contains(in PdfQuad quad, Vector2 point)
    {
        float a = Side(quad.TopLeft, quad.TopRight, point);
        float b = Side(quad.TopRight, quad.BottomRight, point);
        float c = Side(quad.BottomRight, quad.BottomLeft, point);
        float d = Side(quad.BottomLeft, quad.TopLeft, point);
        return (a >= 0 && b >= 0 && c >= 0 && d >= 0) || (a <= 0 && b <= 0 && c <= 0 && d <= 0);
    }

    private static float Side(Vector2 from, Vector2 to, Vector2 point)
    {
        Vector2 edge = to - from;
        Vector2 offset = point - from;
        return (edge.X * offset.Y) - (edge.Y * offset.X);
    }

    private void Add(Region region, LinkText link, GlyphRun run)
    {
        if (link.Last is { } last && last != region && link.Text.Length > 0 && run.SourceText.Length > 0 && !(IsWrittenWithoutSpaces(link.Text[^1]) && IsWrittenWithoutSpaces(run.SourceText[0])))
        {
            // The space at which a line wraps is in no run.
            _ = link.Text.Append(' ');
        }

        link.Last = region;
        _ = link.Text.Append(run.SourceText);
        if (region.Text is null)
        {
            AddAnnotation(region, link);
        }
    }

    // Chinese and Japanese: from the CJK radicals to the last ideographs of the basic plane, and the full-width forms.
    private static bool IsWrittenWithoutSpaces(char character)
    {
        return character is (>= '\u2E80' and <= '\u9FFF') or (>= '\uF900' and <= '\uFAFF') or (>= '\uFF00' and <= '\uFFEF') or (>= '\uD840' and <= '\uDFFF');
    }

    private void AddAnnotation(Region region, LinkText link)
    {
        region.Text = link;
        region.Number = _objects.AllocateObjectNumber();
        region.Key = _structure.AddAnnotation(region.Number);
        _ordered.Add(region);
    }

    /// <summary>The annotation of one region.</summary>
    /// <param name="link">The link.</param>
    internal sealed class Region(PdfPageLink link)
    {
        /// <summary>Gets the link.</summary>
        public PdfPageLink Link { get; } = link;

        /// <summary>Gets or sets the element that has the annotation and its text.</summary>
        public LinkText? Text { get; set; }

        /// <summary>Gets or sets the object number of the annotation.</summary>
        public int Number { get; set; }

        /// <summary>Gets or sets the <c>/StructParent</c> of the annotation.</summary>
        public int Key { get; set; }
    }

    /// <summary>The element of a link.</summary>
    /// <param name="element">The element.</param>
    internal sealed class LinkText(PdfStructureElement element)
    {
        /// <summary>Gets the element.</summary>
        public PdfStructureElement Element { get; } = element;

        /// <summary>Gets or sets the region of the last run.</summary>
        public Region? Last { get; set; }

        /// <summary>Gets the text of the runs so far.</summary>
        public StringBuilder Text { get; } = new();
    }
}
