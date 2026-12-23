// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Formatting;

/// <summary>Maps the text-area properties of a graphic style to the settings of a text body (FR-ODP-174).</summary>
internal static class TextAreaMapper
{
    /// <summary>Applies the properties.</summary>
    /// <param name="properties">The properties that the shape declares; one that is absent leaves the setting alone.</param>
    /// <param name="fit">The properties that decide how the text and its box fit each other, or <see langword="null"/> when the shape declares none of them. They belong together, so all of them are read.</param>
    /// <param name="body">The settings.</param>
    /// <param name="grows">Whether the shape is a text box; the standard evaluates <c>draw:auto-grow-height</c> and <c>draw:auto-grow-width</c> only for those.</param>
    public static void Apply(OdfPropertyReader properties, OdfPropertyReader? fit, TextBodyProperties body, bool grows)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(body);
        ApplyAlignment(properties, body);
        body.InsetLeft = Inset(properties, "padding-left") ?? body.InsetLeft;
        body.InsetTop = Inset(properties, "padding-top") ?? body.InsetTop;
        body.InsetRight = Inset(properties, "padding-right") ?? body.InsetRight;
        body.InsetBottom = Inset(properties, "padding-bottom") ?? body.InsetBottom;
        ApplyWrapping(properties, body);
        if (fit is not null)
        {
            body.Autofit = ReadAutofit(fit, grows) ?? body.Autofit;
        }
    }

    private static void ApplyAlignment(OdfPropertyReader properties, TextBodyProperties body)
    {
        switch (properties.Get(OdfNamespace.Draw, "textarea-horizontal-align"))
        {
            case null:
                break;
            case "center":
                body.AnchorCenter = true;
                break;
            case "left" or "justify":
                body.AnchorCenter = false;
                break;
            case "right":
                // The model centers the text area or lets it fill the shape.
                body.AnchorCenter = false;
                ReportApproximated(properties, "odf.textarea.right");
                break;
            default:
                properties.ReportInvalid("draw:textarea-horizontal-align");
                break;
        }

        switch (properties.Get(OdfNamespace.Draw, "textarea-vertical-align"))
        {
            case null:
                break;
            case "top" or "justify":
                body.Anchor = TextAnchor.Top;
                break;
            case "middle":
                body.Anchor = TextAnchor.Center;
                break;
            case "bottom":
                body.Anchor = TextAnchor.Bottom;
                break;
            default:
                properties.ReportInvalid("draw:textarea-vertical-align");
                break;
        }
    }

    private static Length? Inset(OdfPropertyReader properties, string localName)
    {
        return properties.GetDistance(OdfNamespace.Fo, localName) ?? properties.GetDistance(OdfNamespace.Fo, "padding");
    }

    private static void ApplyWrapping(OdfPropertyReader properties, TextBodyProperties body)
    {
        switch (properties.Get(OdfNamespace.Fo, "wrap-option"))
        {
            case null:
                break;
            case "wrap":
                body.Wrap = TextWrapping.Square;
                break;
            case "no-wrap":
                body.Wrap = TextWrapping.None;
                break;
            default:
                properties.ReportInvalid("fo:wrap-option");
                break;
        }

        // The extension has the directions that the standard lacks, and wins.
        string? mode = properties.Get(OdfNamespace.Loext, "writing-mode") ?? properties.Get(OdfNamespace.Style, "writing-mode");
        switch (mode)
        {
            case null or "page":
                break;
            case "lr-tb" or "rl-tb" or "lr" or "rl":
                body.VerticalType = VerticalTextKind.Horizontal;
                break;
            case "tb-rl" or "tb":
                body.VerticalType = VerticalTextKind.EastAsianVertical;
                break;
            case "tb-lr":
                body.VerticalType = VerticalTextKind.MongolianVertical;
                break;
            case "tb-rl90":
                body.VerticalType = VerticalTextKind.Vertical;
                break;
            case "bt-lr":
                body.VerticalType = VerticalTextKind.Vertical270;
                break;
            default:
                properties.ReportInvalid("style:writing-mode");
                break;
        }
    }

    // Text that is made to fit the box comes before a box that is made to fit the text.
    private static Autofit? ReadAutofit(OdfPropertyReader properties, bool grows)
    {
        switch (properties.Get(OdfNamespace.Draw, "fit-to-size"))
        {
            case null or "false":
                break;
            case "true" or "all" or "proportional":
                // The letters are stretched to the box; the model only makes them smaller.
                ReportApproximated(properties, "odf.textarea.fit");
                return new Autofit.Normal();
            case "shrink-to-fit":
                return new Autofit.Normal();
            default:
                properties.ReportInvalid("draw:fit-to-size");
                break;
        }

        if (properties.GetBoolean(OdfNamespace.Style, "shrink-to-fit") == true)
        {
            return new Autofit.Normal();
        }

        if (!grows)
        {
            return null;
        }

        bool? height = properties.GetBoolean(OdfNamespace.Draw, "auto-grow-height");
        bool? width = properties.GetBoolean(OdfNamespace.Draw, "auto-grow-width");
        return height == true || width == true ? new Autofit.Shape() : height is null && width is null ? null : new Autofit.None();
    }

    private static void ReportApproximated(OdfPropertyReader properties, string key)
    {
        properties.Document.Scope.Diagnostics.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, properties.Location, deduplicationKey: key);
    }
}
