// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Rendering.Text;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Lint;

/// <summary>
/// PSL3402: an embedded font with all its characters, of which the deck uses fewer than half (spec 34 section 12.3, FR-LOW-201). The rule reads the font files, so it is in this package and
/// not with the other rules of the chapter. A font that forbids subsets or cannot be read is not reported, because the operation would leave it as it is.
/// </summary>
internal sealed class WholeFontRule : ILintRule
{
    private const string Most = "maxUsedShare";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL3402", LintRuleTarget.Deck, [new LintThreshold(Most, 0.5, 0, 1, "The share of the characters of a font from which it may stay whole.")]);

    public void Check(LintContext context)
    {
        PresentationFonts fonts = context.Presentation.FontsForReading;
        if (fonts.EmbeddedFonts.All(static font => font.IsSubset))
        {
            return;
        }

        double most = context.GetThreshold(Most);
        IReadOnlyDictionary<string, SortedSet<int>> used = fonts.GetUsedCharacters();
        foreach (IGrouping<EmbeddedFont, EmbeddedFace> font in DocumentFontLoader.Load(context.Presentation).GroupBy(static face => face.Font))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (font.Key.IsSubset)
            {
                continue;
            }

            var characters = new CodePointSetBuilder();
            bool any = false;
            foreach (EmbeddedFace style in font)
            {
                if (style.Face is { } face && EmbeddingPolicy.Decide(face.EmbeddingPermissions, EmbeddingTarget.Pptx).Action == EmbeddingAction.EmbedSubset)
                {
                    face.AddCoverage(characters);
                    any = true;
                }
            }

            CoverageIndex all = characters.Build();
            int needed = EmbeddedFontEncoder.GetCharacters(used, font.Key.Typeface).Count(all.Contains);
            if (any && needed < most * all.Count)
            {
                context.Report(
                    ElementRef.Deck,
                    "The deck uses {used} of the {characters} characters of the embedded font {font}.",
                    [new LintValue("used", needed), new LintValue("characters", all.Count), new LintValue("font", font.Key.Typeface)],
                    [new CompressEmbeddedFontsOperation()]);
            }
        }
    }
}
