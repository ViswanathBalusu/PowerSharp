// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web.Html;
using PowerSharp.Rendering;

namespace PowerSharp.Export.Web.Visual;

/// <summary>Writes a slide as SVG with the page writer of the SVG export (T30.04.01, FR-WEB-050, FR-WEB-051, FR-WEB-055).</summary>
internal sealed class SvgSlideWriter
{
    private const string RootStart = "<svg ";

    private readonly HtmlExportSession _session;

    /// <summary>Creates the writer of an export.</summary>
    /// <param name="session">The export.</param>
    public SvgSlideWriter(HtmlExportSession session)
    {
        _session = session;
    }

    /// <summary>Gets the options with which the page writer of the SVG export runs: those of the slide image, with everything that the page decides replaced.</summary>
    /// <param name="options">The options of the HTML export.</param>
    /// <returns>The options.</returns>
    public static SvgExportOptions GetOptions(HtmlExportOptions options)
    {
        bool isSvg = options.SlideImages is SlideImageFormat.SvgImage;
        SvgExportOptions svg = options.SlideImages is SlideImageFormat.SvgImage image ? image.Options : SvgExportOptions.Default;
        return svg with
        {
            Fonts = options.Fonts.Embedding switch
            {
                HtmlFontEmbedding.None => SvgFontMode.SystemOnly,
                HtmlFontEmbedding.Woff => SvgFontMode.EmbedWoff,
                _ => SvgFontMode.EmbedWoff2,
            },
            Images = SvgResourceMode.DataUri,
            Resources = null,
            ResourceUrl = null,
            IdPrefix = string.Empty,
            JpegQuality = options.Images.JpegQuality,
            SufficientResolution = options.Images.SufficientResolution,
            DeleteCroppedAreas = isSvg && options.Images.DeleteCroppedAreas,
            Accessibility = options.SemanticLayer == HtmlSemanticLayer.None,
            Responsive = options.Responsive && options.SlideEmbedding == HtmlSlideEmbedding.Inline,
            Rendering = options.Rendering.WithoutChartDataTables() with
            {
                Structure = StructureMode.Tagged,
                ElementMarkers = options.ElementMarkers,
                EmitLinks = true,
                AllowScriptLinks = false,
            },
            Runtime = options.Runtime,
        };
    }

    /// <summary>Writes the slide as an element of the page or, when the resource policy says so, as a picture or not at all.</summary>
    public void Write(HtmlWriter writer, RenderedSlide slide, string alternateText, string pagePath, CancellationToken ct)
    {
        if (_session.Options.SlideEmbedding == HtmlSlideEmbedding.External)
        {
            WriteImage(writer, slide, null, alternateText, pagePath, ct);
            return;
        }

        if (_session.Policy.HasPolicy)
        {
            WebResource resource = _session.Registry.Reserve(WebResourceKind.SlideSvg, "image/svg+xml", null, ElementRef.Of(slide.Entry.Slide), slide.Entry.Position);
            HtmlResourceDecision decision = _session.Policy.Decide(resource);
            if (decision.Kind == HtmlResourceDecisionKind.Ignore)
            {
                return;
            }

            if (decision.Kind == HtmlResourceDecisionKind.Link && (decision.Url is not null || _session.Registry.CanLink))
            {
                WriteImage(writer, slide, resource, alternateText, pagePath, ct);
                return;
            }
        }

        WriteInline(writer, slide, ct);
    }

    // Has IDs of its own and the fonts of the page.
    private void WriteInline(HtmlWriter writer, RenderedSlide slide, CancellationToken ct)
    {
        using var document = new MemoryStream();
        string prefix = FormattableString.Invariant($"s{slide.Entry.Position}-");
        _ = _session.Svg.WritePage(slide.Scene, document, slide.Entry.Title, slide.Entry.Slide.Number, declaration: false, ct, _session.Fonts.Faces, prefix, layers: _session.Player?.GetLayers(slide));
        _session.Fonts.CollectSlide();
        _session.Policy.RequireEmbeddable(null, document.Length);
        string text = Encoding.UTF8.GetString(document.GetBuffer(), 0, (int)document.Length);
        _session.AllowStyles(text);
        if (_session.Options.SemanticLayer != HtmlSemanticLayer.None && text.StartsWith(RootStart, StringComparison.Ordinal))
        {
            text = string.Concat(RootStart, "aria-hidden=\"true\" focusable=\"false\" ", text.AsSpan(RootStart.Length));
        }

        _ = writer.Raw(text);
    }

    // Refers to an SVG document which needs nothing else.
    private void WriteImage(HtmlWriter writer, RenderedSlide slide, WebResource? reserved, string alternateText, string pagePath, CancellationToken ct)
    {
        using var document = new MemoryStream();
        _ = _session.Svg.WritePage(slide.Scene, document, slide.Entry.Title, slide.Entry.Slide.Number, declaration: true, ct);
        WebResource resource;
        if (reserved is null)
        {
            resource = _session.Registry.Register(WebResourceKind.SlideSvg, "image/svg+xml", document.ToArray(), source: ElementRef.Of(slide.Entry.Slide), slideNumber: slide.Entry.Position);
        }
        else
        {
            _session.Registry.Complete(reserved, document.ToArray());
            resource = reserved;
        }

        (int width, int height) = SlideContainerWriter.GetPixelSize(slide.Scene);
        SlideImageElement.Write(writer, _session, resource, null, pagePath, width, height, alternateText, embed: false, ct);
    }
}
