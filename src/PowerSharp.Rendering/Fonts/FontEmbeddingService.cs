// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Equations;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Text;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using TextDescriptors = PowerSharp.Text.Diagnostics.DiagnosticDescriptors;

namespace PowerSharp.Rendering.Fonts;

/// <summary>Keeps the subsets of embedded fonts current at save (FR-LYT-394, spec 12 section 6.18.6).</summary>
internal sealed class FontEmbeddingService(IFontProvider? provider = null) : IFontEmbeddingService, IFontEmbedder
{
    private const int MostNearNames = 5;

    private static readonly string[] s_styles = ["regular", "bold", "italic", "boldItalic"];

    /// <inheritdoc/>
    public FontSource Find(Presentation presentation, string typeface)
    {
        IFontProvider fonts = provider ?? SharedFonts.Of(presentation);
        FontFace?[] faces = FontFamilyStyles.Find(typeface, fonts);
        return Array.TrueForAll(faces, static face => face is null)
            ? new FontSource(FontSourceStatus.NotFound, typeface, null, GetNear(typeface, fonts), [], null)
            : Check(typeface, faces);
    }

    /// <inheritdoc/>
    public FontSource Read(ReadOnlyMemory<byte> data)
    {
        if (FontFace.Load(data, new FontLoadOptions { FaceIndex = 0 }) is not [var face, ..])
        {
            return new FontSource(FontSourceStatus.Unreadable, string.Empty, null, [], [], null);
        }

        var faces = new FontFace?[DocumentFontLoader.StyleCount];
        faces[FontFamilyStyles.GetStyle(face)] = face;
        return Check(face.FamilyName, faces);
    }

    /// <inheritdoc/>
    public EmbeddedFont Embed(Presentation presentation, FontSource source, FontEmbeddingScope scope)
    {
        return PresentationFontExtensions.Embed(presentation.FontsForReading, source.Typeface, (FontFace?[])source.Handle!, scope, null);
    }

    /// <inheritdoc/>
    public (IReadOnlyList<string> Compressed, IReadOnlyList<string> Kept) Compress(Presentation presentation)
    {
        IReadOnlyList<EmbeddedFont> before = presentation.FontsForReading.EmbeddedFonts;
        _ = EmbeddedFontCompressor.Compress(presentation, new DiagnosticsReporter(DiagnosticsSinks.Null));
        var unchanged = before.Intersect(presentation.FontsForReading.EmbeddedFonts).ToHashSet();
        return ([.. before.Where(font => !unchanged.Contains(font)).Select(static font => font.Typeface)], [.. before.Where(unchanged.Contains).Select(static font => font.Typeface)]);
    }

    /// <inheritdoc />
    public byte[]?[]? EncodeAsEot(Presentation presentation, EmbeddedFont font)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(font);
        byte[]?[]? result = null;
        foreach (EmbeddedFace embedded in DocumentFontLoader.Load(presentation))
        {
            if (!ReferenceEquals(embedded.Font, font) || embedded.Face is not { } face)
            {
                continue;
            }

            if (!EmbeddingPolicy.Decide(face.EmbeddingPermissions, EmbeddingTarget.Pptx).CanEmbed)
            {
                return null;
            }

            result ??= new byte[]?[DocumentFontLoader.StyleCount];
            result[embedded.Style] = EotCodec.Encode(face.GetFontProgram().Span);
        }

        return result;
    }

    private static FontSource Check(string typeface, FontFace?[] faces)
    {
        foreach (FontFace face in faces.OfType<FontFace>())
        {
            EmbeddingDecision decision = EmbeddingPolicy.Decide(face.EmbeddingPermissions, EmbeddingTarget.Pptx);
            if (!decision.CanEmbed)
            {
                return new FontSource(FontSourceStatus.Forbidden, face.FullName, decision.IsBitmapOnly ? "BitmapOnly" : decision.Usage.ToString(), [], [], null);
            }
        }

        return new FontSource(FontSourceStatus.Ready, typeface, null, [], [.. s_styles.Where((_, style) => faces[style] is not null)], faces);
    }

    private static string[] GetNear(string typeface, IFontProvider fonts)
    {
        string wanted = typeface.ToUpperInvariant();
        return
        [
            .. fonts.GetFamilies()
                .Select(family => (family.Name, Distance: GetDistance(wanted, family.Name.ToUpperInvariant())))
                .Where(near => near.Distance <= Math.Max(2, wanted.Length / 3))
                .OrderBy(static near => near.Distance).ThenBy(static near => near.Name, StringComparer.Ordinal)
                .Select(static near => near.Name)
                .Take(MostNearNames),
        ];
    }

    // A name that starts with the wanted one, or the other way round, is near whatever its length is.
    private static int GetDistance(string wanted, string name)
    {
        return name.StartsWith(wanted, StringComparison.Ordinal) || wanted.StartsWith(name + " ", StringComparison.Ordinal)
            ? 1
            : LatexDiagnostics.EditDistance(wanted.AsSpan(0, Math.Min(wanted.Length, 128)), name.AsSpan(0, Math.Min(name.Length, 128)));
    }

    /// <inheritdoc/>
    public int Refresh(Presentation presentation, DiagnosticsReporter reporter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(reporter);
        cancellationToken.ThrowIfCancellationRequested();
        PresentationFonts fonts = presentation.FontsForReading;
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
