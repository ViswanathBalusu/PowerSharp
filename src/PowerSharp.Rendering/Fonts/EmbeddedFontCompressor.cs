// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using TextDescriptors = PowerSharp.Text.Diagnostics.DiagnosticDescriptors;

namespace PowerSharp.Rendering.Text;

/// <content>Smaller embedded fonts.</content>
public static partial class PresentationFontExtensions
{
    extension(Presentation presentation)
    {
        /// <summary>
        /// Leaves only the characters that the presentation uses in its embedded fonts (FR-LYT-400) and sets <see cref="PresentationFonts.EmbedScope"/> to
        /// <see cref="FontEmbeddingScope.UsedCharacters"/>. A font that is a subset already and whose whole font is not known stays as it is (PS1217), and so does one that
        /// cannot be read (PS1206) or that forbids subsets.
        /// </summary>
        /// <param name="diagnostics">Receives what is reported, or <see langword="null"/>.</param>
        /// <returns>The number of fonts that got new data.</returns>
        public int CompressEmbeddedFonts(IDiagnosticsSink? diagnostics = null)
        {
            ArgumentNullException.ThrowIfNull(presentation);
            return EmbeddedFontCompressor.Compress(presentation, new DiagnosticsReporter(diagnostics ?? DiagnosticsSinks.Null));
        }
    }
}

/// <summary>Makes subsets of the embedded fonts whose whole fonts are known (FR-LYT-400).</summary>
internal static class EmbeddedFontCompressor
{
    internal static int Compress(Presentation presentation, DiagnosticsReporter reporter)
    {
        PresentationFonts fonts = presentation.FontsForReading;
        if (fonts.EmbeddedFonts.Count == 0)
        {
            return 0;
        }

        ILookup<EmbeddedFont, EmbeddedFace> loaded = DocumentFontLoader.Load(presentation, reporter).ToLookup(static face => face.Font);
        IReadOnlyDictionary<string, SortedSet<int>> used = fonts.GetUsedCharacters();
        var changes = new List<EmbeddedFont>();
        foreach (EmbeddedFont font in fonts.EmbeddedFonts)
        {
            FontFace?[] faces = EmbeddedFontEncoder.LoadOriginals(font);
            bool isKept = false;
            foreach (EmbeddedFace face in loaded[font])
            {
                if (faces[face.Style] is not null)
                {
                    continue;
                }

                // An embedded font that is not a subset is the whole font.
                faces[face.Style] = font.IsSubset ? null : face.Face;
                isKept |= font.IsSubset;
            }

            for (int style = 0; style < faces.Length; style++)
            {
                if (faces[style] is { } face && EmbeddingPolicy.Decide(face.EmbeddingPermissions, EmbeddingTarget.Pptx).Action != EmbeddingAction.EmbedSubset)
                {
                    faces[style] = null;
                }
            }

            if (isKept)
            {
                reporter.Report(TextDescriptors.EmbeddedFontSubsetNotRefreshedBecause, arguments: [new("font", MessageText.Sanitize(font.Typeface))], deduplicationKey: "embeddedFont:" + font.Typeface);
            }

            ImmutableSortedSet<int> characters = EmbeddedFontEncoder.GetCharacters(used, font.Typeface);
            if (Array.Exists(faces, static face => face is not null) && !(font.HasOriginals && font.Characters?.SetEquals(characters) == true))
            {
                changes.Add(EmbeddedFontEncoder.Merge(font, EmbeddedFontEncoder.Encode(presentation, font.Font, faces, characters, reporter)));
            }
        }

        foreach (EmbeddedFont change in changes)
        {
            fonts.SetEmbeddedFont(change);
        }

        fonts.EmbedScope = FontEmbeddingScope.UsedCharacters;

        return changes.Count;
    }
}
