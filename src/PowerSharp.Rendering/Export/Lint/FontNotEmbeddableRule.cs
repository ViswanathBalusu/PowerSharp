// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Rendering.Text;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Lint;

/// <summary>PSL2701: text in a font that may not be embedded, which an exporter draws as outlines or pixels (spec 27 section 12.5, FR-PDF-488).</summary>
internal sealed class FontNotEmbeddableRule(ILayoutMeasurement measurement) : ILintRule
{
    private const string Body = "+mn-lt";
    private const string Heading = "+mj-lt";

    public LintRuleDescriptor Descriptor { get; } = new("PSL2701", LintRuleTarget.Slide, requiresLayout: true);

    public void Check(LintContext context)
    {
        if (!ExportLintSettings.Of(context).Exports(context.Slide))
        {
            return;
        }

        IFontProvider fonts = FontResolutionRules.GetFonts(context, measurement);
        var order = new List<string>();
        var places = new Dictionary<string, RefList>(StringComparer.OrdinalIgnoreCase);
        foreach (DeckFontUse use in FontResolutionRules.GetUses(context, fonts))
        {
            if (use.Use.Item.Face is not { } face || CanEmbed(face))
            {
                continue;
            }

            if (!places.TryGetValue(face.FamilyName, out RefList? refs))
            {
                places.Add(face.FamilyName, refs = new RefList());
                order.Add(face.FamilyName);
            }

            refs.Add(use.Ref);
        }

        if (order.Count == 0)
        {
            return;
        }

        string? themeFont = FindThemeFont(context, fonts);
        foreach (string font in order)
        {
            if (places[font].Refs is [var first, ..] refs)
            {
                context.Report(
                    first,
                    "The license of {font} does not allow embedding; {places} places use it.",
                    [new LintValue("font", font), new LintValue("places", refs.Count)],
                    themeFont is null ? [] : [new FormatTextOperation { Targets = [.. refs.Select(static item => item.ToString())], Format = new RunFormatJson { Font = themeFont } }]);
            }
        }
    }

    /// <summary>Tells whether the license bits of a font let a page format embed it. All page formats have the same rules.</summary>
    internal static bool CanEmbed(FontFace face)
    {
        return EmbeddingPolicy.Decide(face.EmbeddingPermissions, EmbeddingTarget.Pdf).CanEmbed;
    }

    // The font of the theme for text, or else that for titles, if it is there and may be embedded.
    private static string? FindThemeFont(LintContext context, IFontProvider fonts)
    {
        EffectiveTheme theme = context.Slide.GetEffectiveTheme();
        foreach ((string token, string family) in new[] { (Body, theme.Fonts.Minor.Latin.Typeface), (Heading, theme.Fonts.Major.Latin.Typeface) })
        {
            if (fonts.Resolve(new FontRequest(family, false, false)) is { Face: { } face } && string.Equals(face.FamilyName, family, StringComparison.OrdinalIgnoreCase) && CanEmbed(face))
            {
                return token;
            }
        }

        return null;
    }
}
