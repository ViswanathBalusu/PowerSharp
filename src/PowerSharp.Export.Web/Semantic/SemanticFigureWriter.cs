// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Export.Web.Html;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Export.Web.Semantic;

/// <summary>
/// Writes pictures, graphic frames and described shapes as figures (T30.03.03, FR-WEB-026, FR-WEB-027, SR-WEB-004). One that is a picture
/// has it as an img element; for a drawing, which is in the visual layer, an element with the role of an image carries the alternate text. A chart adds a table of its data, and a diagram the tree of its texts.
/// </summary>
internal sealed class SemanticFigureWriter
{
    private readonly HtmlExportSession _session;
    private readonly SemanticTextWriter _text;
    private readonly SemanticChartTableWriter _charts;

    /// <summary>Creates the writer of an export.</summary>
    /// <param name="session">The export.</param>
    /// <param name="text">Writes the text of nodes.</param>
    public SemanticFigureWriter(HtmlExportSession session, SemanticTextWriter text)
    {
        _session = session;
        _text = text;
        _charts = new SemanticChartTableWriter(session);
    }

    /// <summary>Gets the alternate text of a shape, else its title, else its name.</summary>
    public static string GetLabel(Shape shape)
    {
        string? text = string.IsNullOrWhiteSpace(shape.AltText) ? shape.AltTextTitle : shape.AltText;
        return HtmlExportSession.OneLine(string.IsNullOrWhiteSpace(text) ? shape.GetAccessibleName() : text);
    }

    /// <summary>Tells whether a shape without text is worth a figure: it is described, it does something, or it is more than a drawn form.</summary>
    public static bool IsMeaningful(Shape shape)
    {
        return !string.IsNullOrWhiteSpace(shape.AltText)
            || !string.IsNullOrWhiteSpace(shape.AltTextTitle)
            || shape.ClickAction is not null
            || shape.Kind is not (ShapeKind.AutoShape or ShapeKind.TextBox or ShapeKind.Connector or ShapeKind.Group or ShapeKind.UnknownShape);
    }

    /// <summary>Writes a shape as a figure.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="reference">Its ref.</param>
    /// <param name="media">The address of the media whose poster the shape is, or <see langword="null"/>.</param>
    /// <param name="ct">Cancels the writing of files.</param>
    public void Write(HtmlWriter writer, RenderedSlide slide, Shape shape, string reference, string? media, CancellationToken ct)
    {
        int pageIndex = slide.Entry.PageIndex;
        string label = GetLabel(shape);
        _ = writer.StartElement("figure").Attribute("data-ref", reference);
        bool isLink = media is not null;
        if (media is not null)
        {
            _ = writer.StartElement("a");
            _ = UrlPolicy.WriteLink(writer, media, _session.Options.OpenExternalLinksInNewTab, reporter: null);
        }
        else
        {
            isLink = shape.ClickAction is { } link && _text.BeginLink(writer, link, pageIndex, reference);
        }

        bool isUnseen = _session.Options.SemanticLayer == HtmlSemanticLayer.VisuallyHidden;
        if (_session.Pictures.Get(slide, shape, reference, WebResourceKind.Picture, ct) is not { } picture || !_session.Pictures.TryWrite(writer, slide, picture, label, isUnseen, ct))
        {
            _ = writer.StartElement("span").Attribute("role", "img").Attribute("aria-label", label);
            if (isUnseen && isLink)
            {
                // The hidden layer shows when a link in it has the focus: there has to be something to see.
                _ = writer.Text(label);
            }

            _ = writer.EndElement();
        }

        if (isLink)
        {
            _ = writer.EndElement();
        }

        if (shape is SmartArtFrame smartArt)
        {
            WriteNodes(writer, smartArt.Diagram.Nodes, pageIndex);
        }

        if (shape is ChartFrame chart)
        {
            _charts.Write(writer, chart.Chart);
        }

        if (!string.IsNullOrWhiteSpace(shape.AltText) && !string.IsNullOrWhiteSpace(shape.AltTextTitle))
        {
            _ = writer.StartElement("figcaption").Text(HtmlExportSession.OneLine(shape.AltTextTitle)).EndElement();
        }

        _ = writer.EndElement().NewLine();
    }

    private void WriteNodes(HtmlWriter writer, IReadOnlyList<SmartArtNode> nodes, int pageIndex)
    {
        SmartArtNode[] visible = [.. nodes.Where(IsShown)];
        if (visible.Length == 0)
        {
            return;
        }

        _ = writer.StartElement("ul").NewLine();
        foreach (SmartArtNode node in visible)
        {
            _ = writer.StartElement("li");
            if (ElementRef.TryOf(node, out ElementRef? reference))
            {
                _ = writer.Attribute("data-ref", reference.ToString());
            }

            bool isFirst = true;
            foreach (Paragraph paragraph in node.Text.Paragraphs.Where(SemanticTextWriter.HasContent))
            {
                if (!isFirst)
                {
                    _ = writer.StartElement("br").EndElement();
                }

                _text.WriteContent(writer, paragraph, pageIndex);
                isFirst = false;
            }

            WriteNodes(writer, node.Children, pageIndex);
            _ = writer.EndElement().NewLine();
        }

        _ = writer.EndElement();
    }

    // A node that shows nothing but has children that do keeps its place in the tree.
    private static bool IsShown(SmartArtNode node)
    {
        return !node.IsHidden && (node.Text.Paragraphs.Any(SemanticTextWriter.HasContent) || node.Children.Any(IsShown));
    }
}
