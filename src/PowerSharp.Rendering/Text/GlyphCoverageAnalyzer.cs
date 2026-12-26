// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Text;

/// <summary>A character that no available font has.</summary>
/// <param name="Character">The character.</param>
/// <param name="Refs">The runs, and the paragraphs for their bullets, in the order met.</param>
public sealed record MissingGlyph(Rune Character, IReadOnlyList<ElementRef> Refs);

/// <summary>A font that draws text of a script.</summary>
/// <param name="Script">The script. Characters that several scripts share count for the text around them; <see cref="UnicodeScript.Common"/> is left for text that has only such characters.</param>
/// <param name="Family">The family name of the font.</param>
/// <param name="Face">The face.</param>
/// <param name="CharacterCount">The number of characters (code points) that it draws.</param>
public sealed record ScriptFont(UnicodeScript Script, string Family, FontFaceId Face, int CharacterCount);

/// <summary>Which characters of a presentation can be drawn, and with which fonts (FR-LYT-075).</summary>
/// <param name="Missing">The characters that no available font has, by code point.</param>
/// <param name="Fonts">The fonts of each script, by script in the order of <see cref="UnicodeScript"/> and then by the number of characters, the most first.</param>
public sealed record GlyphCoverageReport(IReadOnlyList<MissingGlyph> Missing, IReadOnlyList<ScriptFont> Fonts);

public static partial class PresentationFontExtensions
{
    extension(Presentation presentation)
    {
        /// <summary>Lists the characters of the slides that no available font has, and the fonts that draw each script (FR-LYT-075).</summary>
        /// <remarks>The text of shapes and table cells counts, and that of the layouts and masters that the slides show. The model does not change.</remarks>
        /// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
        /// <param name="cancellationToken">Cancels the analysis.</param>
        /// <returns>The report.</returns>
        /// <exception cref="ArgumentNullException">The presentation is <see langword="null"/>.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public GlyphCoverageReport AnalyzeGlyphCoverage(IFontProvider? fonts = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(presentation);
            return GlyphCoverageAnalyzer.Analyze(DeckFontUse.Of(presentation.Slides, SharedFonts.For(presentation, fonts), cancellationToken));
        }
    }
}

/// <summary>Collects what <see cref="GlyphCoverageReport"/> tells.</summary>
internal static class GlyphCoverageAnalyzer
{
    internal static GlyphCoverageReport Analyze(IEnumerable<DeckFontUse> uses)
    {
        var missing = new SortedDictionary<int, RefList>();
        var counts = new Dictionary<(UnicodeScript Script, FontFaceId Face), (string Family, int Count)>();
        foreach (DeckFontUse use in uses)
        {
            LayoutItem item = use.Use.Item;
            int characters = 0;
            foreach (Rune _ in use.Use.Text.EnumerateRunes())
            {
                characters++;
            }

            if (use.Use.IsMissing)
            {
                foreach (Rune rune in LayoutExplanation.MissingCharacters(use.Use))
                {
                    if (!missing.TryGetValue(rune.Value, out RefList? refs))
                    {
                        missing.Add(rune.Value, refs = new RefList());
                    }

                    refs.Add(use.Ref);
                }
            }
            else if (item.Face is { } face)
            {
                int before = counts.TryGetValue((item.Script, face.Id), out (string Family, int Count) entry) ? entry.Count : 0;
                counts[(item.Script, face.Id)] = (face.FamilyName, before + characters);
            }
        }

        var glyphs = new List<MissingGlyph>(missing.Count);
        foreach ((int codePoint, RefList refs) in missing)
        {
            glyphs.Add(new MissingGlyph(new Rune(codePoint), refs.Refs));
        }

        var fonts = new List<ScriptFont>(counts.Count);
        foreach (((UnicodeScript script, FontFaceId face), (string family, int count)) in counts)
        {
            fonts.Add(new ScriptFont(script, family, face, count));
        }

        fonts.Sort(static (first, second) =>
        {
            int order = first.Script.CompareTo(second.Script);
            order = order != 0 ? order : second.CharacterCount.CompareTo(first.CharacterCount);
            order = order != 0 ? order : string.CompareOrdinal(first.Family, second.Family);
            return order != 0 ? order : string.CompareOrdinal(first.Face.ToString(), second.Face.ToString());
        });
        return new GlyphCoverageReport(glyphs.AsReadOnly(), fonts.AsReadOnly());
    }
}
