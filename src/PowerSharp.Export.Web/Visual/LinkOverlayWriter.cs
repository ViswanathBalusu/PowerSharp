// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Semantic;

namespace PowerSharp.Export.Web.Visual;

/// <summary>
/// Writes the links of a slide over its picture, placed in percent of the slide (T30.04.03, FR-WEB-054, spec 30 section 6.6). An area whose link the
/// semantic layer has too is for the pointer only (FR-WEB-029).
/// </summary>
internal static class LinkOverlayWriter
{
    /// <summary>Writes the areas.</summary>
    /// <param name="writer">The writer, inside the positioned container.</param>
    /// <param name="session">The export.</param>
    /// <param name="overlays">The areas.</param>
    /// <param name="described">The shapes whose links the semantic layer has.</param>
    public static void Write(HtmlWriter writer, HtmlExportSession session, IReadOnlyList<LinkOverlay> overlays, IReadOnlySet<string> described)
    {
        if (overlays.Count == 0)
        {
            return;
        }

        bool allCopies = overlays.All(overlay => FocusOrderPolicy.IsCopy(overlay, described));
        _ = writer.StartElement("div").Attribute("class", "ps-links");
        if (allCopies)
        {
            _ = writer.Attribute("aria-hidden", "true");
        }

        foreach (LinkOverlay overlay in overlays)
        {
            _ = writer.StartElement("a").Attribute("class", "ps-link");
            session.WriteStyleAttribute(writer, GetPosition(overlay));
            _ = UrlPolicy.WriteLink(writer, overlay.Href, session.Options.OpenExternalLinksInNewTab, reporter: null);
            if (overlay.Action is not null)
            {
                _ = writer.Attribute("data-action", overlay.Action);
            }

            if (overlay.ScreenTip is not null)
            {
                _ = writer.Attribute("title", overlay.ScreenTip);
            }

            bool isCopy = FocusOrderPolicy.IsCopy(overlay, described);
            if (isCopy || overlay.ContinuesPrevious)
            {
                // The further lines of a link are not further links.
                _ = writer.Attribute("tabindex", "-1");
                if (!allCopies)
                {
                    _ = writer.Attribute("aria-hidden", "true");
                }
            }
            else
            {
                _ = writer.Attribute("aria-label", overlay.Name);
            }

            _ = writer.EndElement();
        }

        _ = writer.EndElement();
    }

    /// <summary>Gets the declarations that place an area.</summary>
    public static string GetPosition(LinkOverlay overlay)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"left:{overlay.Left * 100:0.###}%;top:{overlay.Top * 100:0.###}%;width:{overlay.Width * 100:0.###}%;height:{overlay.Height * 100:0.###}%");
    }
}
