// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Threading;
using PowerSharp.Export.Web.Html;

namespace PowerSharp.Export.Web.Visual;

/// <summary>Writes the <c>img</c> element of a slide.</summary>
internal static class SlideImageElement
{
    /// <summary>Writes the element.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="session">The export.</param>
    /// <param name="resource">The picture.</param>
    /// <param name="twice">The picture with twice the resolution, or <see langword="null"/>.</param>
    /// <param name="pagePath">The path of the page.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="alternateText">The alternate text; empty when the semantic layer says what is on the slide.</param>
    /// <param name="embed">Whether the picture is a data URL; it always is when the export has no files.</param>
    /// <param name="ct">Cancels the writing of files.</param>
    public static void Write(
        HtmlWriter writer,
        HtmlExportSession session,
        WebResource resource,
        WebResource? twice,
        string pagePath,
        int width,
        int height,
        string alternateText,
        bool embed,
        CancellationToken ct)
    {
        if (session.Policy.Resolve(resource, embed, pagePath, CspDirective.Image, ct) is not { } url)
        {
            return;
        }

        _ = writer.StartElement("img");
        ResourcePolicyEvaluator.WriteUrl(writer, "src", url);
        if (twice is not null && session.Policy.Resolve(twice, embed, pagePath, CspDirective.Image, ct) is { } large)
        {
            // A comma or a space would end the address in this attribute.
            string address = large.Replace(" ", "%20", StringComparison.Ordinal);
            _ = writer.Attribute("srcset", (address.StartsWith("data:", StringComparison.Ordinal) ? address : address.Replace(",", "%2C", StringComparison.Ordinal)) + " 2x");
        }
        _ = writer.Attribute("width", width.ToString(CultureInfo.InvariantCulture)).Attribute("height", height.ToString(CultureInfo.InvariantCulture));
        _ = writer.Attribute("alt", alternateText).EndElement();
    }
}
