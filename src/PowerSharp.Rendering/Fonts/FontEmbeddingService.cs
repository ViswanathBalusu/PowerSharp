// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;
using TextDescriptors = PowerSharp.Text.Diagnostics.DiagnosticDescriptors;

namespace PowerSharp.Rendering.Fonts;

/// <summary>Keeps the subsets of embedded fonts current at save (FR-LYT-394, spec 12 section 6.18.6).</summary>
internal sealed class FontEmbeddingService : IFontEmbeddingService
{
    /// <inheritdoc/>
    public int Refresh(Presentation presentation, DiagnosticsReporter reporter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(reporter);
        cancellationToken.ThrowIfCancellationRequested();
        PresentationFonts fonts = presentation.Fonts;
        if (fonts.EmbeddedFonts.Count == 0)
        {
            return 0;
        }

        // Nothing is out of date in a presentation that was only read.
        bool isChanged = presentation.LoadedVersion != presentation.Version;
        if (!isChanged && !fonts.EmbeddedFonts.Any(static font => font.HasOriginals))
        {
            return 0;
        }

        bool whole = fonts.EmbedScope == FontEmbeddingScope.AllCharacters;
        IReadOnlyDictionary<string, SortedSet<int>> used = fonts.GetUsedCharacters();
        int updated = 0;
        foreach (EmbeddedFont font in fonts.EmbeddedFonts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (font.HasOriginals)
            {
                IReadOnlySet<int>? characters = whole ? null : EmbeddedFontEncoder.GetCharacters(used, font.Typeface);
                if (characters is null ? font.Characters is not null : font.Characters?.SetEquals(characters) != true)
                {
                    EmbeddedFont fresh = EmbeddedFontEncoder.Encode(presentation, font.Font, EmbeddedFontEncoder.LoadOriginals(font), characters, reporter);
                    fonts.SetEmbeddedFont(EmbeddedFontEncoder.Merge(font, fresh));
                    updated++;
                }
            }

            if (isChanged && used.TryGetValue(font.Typeface, out SortedSet<int>? needed) && IsMissing(presentation, font, needed))
            {
                reporter.Report(TextDescriptors.EmbeddedFontSubsetNotRefreshedBecause, arguments: [new("font", MessageText.Sanitize(font.Typeface))], deduplicationKey: "embeddedFont:" + font.Typeface);
            }
        }

        return updated;
    }

    // Whether a style whose whole font is not known lacks characters of the text.
    private static bool IsMissing(Presentation presentation, EmbeddedFont font, SortedSet<int> needed)
    {
        if (!font.IsSubset)
        {
            return false;
        }

        foreach (EmbeddedFace face in DocumentFontLoader.Load(presentation))
        {
            if (ReferenceEquals(face.Font, font) && face.Face is { } known && !(face.Style < font.Originals.Length && font.Originals[face.Style] is not null)
                && needed.Any(character => character > ' ' && !known.TryGetGlyph(character, out _)))
            {
                return true;
            }
        }

        return false;
    }
}
