// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Lint;

namespace PowerSharp.Export.Web.Lint;

/// <summary>PSL3006: text in a font that the page does not bring along, so that a browser takes another one or shows outlines (spec 30 section 12.4, FR-WEB-073).</summary>
internal sealed class WebFontFallbackRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL3006", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        var settings = ExportLintSettings.Of(context);
        (HtmlFontOptions options, RenderOptions rendering) = settings.Options switch
        {
            Html5ExportOptions html5 => (html5.Fonts, html5.Rendering),
            HtmlExportOptions html => (html.Fonts, html.Rendering),
            RenderOptions own => (new HtmlFontOptions(), own),
            _ => (new HtmlFontOptions(), new RenderOptions()),
        };
        if (options.Embedding == HtmlFontEmbedding.None)
        {
            // Who asks for a page without fonts knows it.
            return;
        }

        using var measurement = new LayoutMeasurement(rendering);
        foreach ((string family, bool canEmbed, IReadOnlyList<ElementRef> refs) in measurement.GetFontPlaces(settings.ExportedSlides(context.Presentation), context.CancellationToken))
        {
            bool isExcluded = options.ExcludedFamilies.Contains(family, StringComparer.OrdinalIgnoreCase);
            if ((isExcluded || !canEmbed) && refs is [var first, ..])
            {
                context.Report(
                    first,
                    "{font} is {reason}; {places} places use it.",
                    [new LintValue("font", family), new LintValue("reason", isExcluded ? "excluded by the request" : "not embeddable by its license"), new LintValue("places", refs.Count)]);
            }
        }
    }
}
