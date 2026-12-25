// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Export.Web.Html;
using PowerSharp.Themes;

namespace PowerSharp.Export.Web.Assets;

// FR-WEB-033: the style sheet of an export. The rules of the slides and of the page (slide.css and page.css), the fonts of the deck's theme as custom
// properties, then the style sheet of the caller. It is written inline in one file and as assets/powersharp-<version>.css otherwise.
internal static class StylesheetProvider
{
    public static string GetStyles(HtmlExportSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        StringBuilder styles = new StringBuilder(HtmlAssets.SlideStyles).Append(HtmlAssets.PageStyles).Append(session.Player is null ? string.Empty : HtmlAssets.PlayerStyles);

        // FR-WEB-075: transcripts name the fonts of the theme and carry none.
        FontScheme fonts = session.Slides[0].Slide.GetEffectiveTheme().Fonts;
        _ = styles.Append(":root{--ps-font:").Append(FontList(fonts.Minor)).Append(";--ps-heading-font:").Append(FontList(fonts.Major)).Append("}\n");
        if (session.Options.Css is { } css && !string.IsNullOrWhiteSpace(css))
        {
            if (CssCheck.IsSafe(css))
            {
                _ = styles.Append(css.ReplaceLineEndings("\n")).Append('\n');
            }
            else
            {
                session.Reporter.Report(DiagnosticDescriptors.CustomCSSSanitized, deduplicationKey: "PS3003");
            }
        }

        return styles.ToString();
    }

    private static string FontList(ThemeFontCollection fonts)
    {
        string name = fonts.Latin.Typeface;
        return string.IsNullOrWhiteSpace(name) ? "sans-serif" : HtmlEscaper.CssString(name) + "," + SvgTextWriter.GenericFamily(name);
    }
}
