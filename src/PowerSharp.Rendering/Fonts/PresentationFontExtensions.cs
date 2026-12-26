// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Fonts;
using PowerSharp.RichText;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using TextDescriptors = PowerSharp.Text.Diagnostics.DiagnosticDescriptors;

namespace PowerSharp.Rendering.Text;

/// <content>Fonts that are added to a presentation.</content>
public static partial class PresentationFontExtensions
{
    extension(PresentationFonts fonts)
    {
        /// <summary>
        /// Embeds an installed typeface with every style that it has (FR-LYT-393). An entry of the typeface that is there is replaced. The presentation is set
        /// to embed fonts (<see cref="PresentationFonts.EmbedTrueTypeFonts"/>) with <paramref name="scope"/> (<see cref="PresentationFonts.EmbedScope"/>).
        /// </summary>
        /// <remarks>
        /// With <see cref="FontEmbeddingScope.UsedCharacters"/> a save with <see cref="RenderingLayoutServices"/> brings the characters up to date; a save without
        /// these services refuses the font. A font that forbids subsets (<c>fsType</c>) is embedded whole.
        /// </remarks>
        /// <param name="typeface">The name of the typeface.</param>
        /// <param name="scope">Whether the font has the characters that the presentation uses or all.</param>
        /// <returns>The entry.</returns>
        /// <exception cref="ArgumentException"><paramref name="typeface"/> is empty, or the system has no font of this name.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="scope"/> is not a member of the enumeration.</exception>
        /// <exception cref="FeatureNotSupportedException">The font does not allow embedding (PS1205).</exception>
        public EmbeddedFont AddEmbeddedFont(string typeface, FontEmbeddingScope scope)
        {
            return fonts.AddEmbeddedFont(typeface, scope, provider: null, diagnostics: null);
        }

        /// <summary>Embeds a typeface of a provider, as <see cref="AddEmbeddedFont(PresentationFonts, string, FontEmbeddingScope)"/> does.</summary>
        /// <param name="typeface">The name of the typeface.</param>
        /// <param name="scope">Whether the font has the characters that the presentation uses or all.</param>
        /// <param name="provider">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
        /// <param name="diagnostics">Receives what is reported, or <see langword="null"/>.</param>
        /// <returns>The entry.</returns>
        /// <exception cref="ArgumentException"><paramref name="typeface"/> is empty, or no font of the provider has this name.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="scope"/> is not a member of the enumeration.</exception>
        /// <exception cref="FeatureNotSupportedException">The font does not allow embedding (PS1205).</exception>
        public EmbeddedFont AddEmbeddedFont(string typeface, FontEmbeddingScope scope, IFontProvider? provider, IDiagnosticsSink? diagnostics)
        {
            ArgumentNullException.ThrowIfNull(fonts);
            ArgumentException.ThrowIfNullOrWhiteSpace(typeface);
            FontFace?[] faces = FontFamilyStyles.Find(typeface, provider ?? SharedFonts.Of(fonts.Presentation));
            if (Array.TrueForAll(faces, static face => face is null))
            {
                throw new ArgumentException("The provider has no font with the name \"" + MessageText.Sanitize(typeface) + "\".", nameof(typeface));
            }

            return Embed(fonts, typeface, faces, scope, diagnostics);
        }

        /// <summary>
        /// Embeds a font file (FR-LYT-393) as the style that it has. The other styles of an entry of the same typeface stay, so that a family is added file by file. The
        /// presentation is set to embed fonts with <paramref name="scope"/>, as for an installed typeface.
        /// </summary>
        /// <param name="fontData">The font: TTF, OTF, WOFF, WOFF 2.0 or a collection, of which the first font counts.</param>
        /// <param name="scope">Whether the font has the characters that the presentation uses or all.</param>
        /// <returns>The entry, whose typeface is the family name of the font.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="scope"/> is not a member of the enumeration.</exception>
        /// <exception cref="CorruptDocumentException">The data is no font that can be read (PS1201).</exception>
        /// <exception cref="FeatureNotSupportedException">The font does not allow embedding (PS1205).</exception>
        public EmbeddedFont AddEmbeddedFont(ReadOnlyMemory<byte> fontData, FontEmbeddingScope scope)
        {
            return fonts.AddEmbeddedFont(fontData, scope, faceIndex: 0, diagnostics: null);
        }

        /// <summary>Embeds one font of a file, as <see cref="AddEmbeddedFont(PresentationFonts, ReadOnlyMemory{byte}, FontEmbeddingScope)"/> does.</summary>
        /// <param name="fontData">The font: TTF, OTF, WOFF, WOFF 2.0 or a collection.</param>
        /// <param name="scope">Whether the font has the characters that the presentation uses or all.</param>
        /// <param name="faceIndex">The index of the font in a collection.</param>
        /// <param name="diagnostics">Receives what is reported, or <see langword="null"/>.</param>
        /// <returns>The entry, whose typeface is the family name of the font.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="scope"/> is not a member of the enumeration, or <paramref name="faceIndex"/> is negative.</exception>
        /// <exception cref="CorruptDocumentException">The data is no font that can be read, or has no such face (PS1201).</exception>
        /// <exception cref="FeatureNotSupportedException">The font does not allow embedding (PS1205).</exception>
        public EmbeddedFont AddEmbeddedFont(ReadOnlyMemory<byte> fontData, FontEmbeddingScope scope, int faceIndex, IDiagnosticsSink? diagnostics)
        {
            ArgumentNullException.ThrowIfNull(fonts);
            ArgumentOutOfRangeException.ThrowIfNegative(faceIndex);
            if (FontFace.Load(fontData, new FontLoadOptions { FaceIndex = faceIndex, Diagnostics = diagnostics }) is not [var face, ..])
            {
                new DiagnosticsReporter(diagnostics ?? DiagnosticsSinks.Null).ReportAndThrow(
                    TextDescriptors.FontFileOrFaceUnusable,
                    new CorruptDocumentException(TextDescriptors.FontFileOrFaceUnusable.Code, "The data is no TrueType or OpenType font, collection, WOFF or WOFF 2.0 file that can be read, or it has no face of this index."));
                throw new InvalidOperationException("The reporter returned.");
            }

            var faces = new FontFace?[DocumentFontLoader.StyleCount];
            faces[FontFamilyStyles.GetStyle(face)] = face;
            return Embed(fonts, face.FamilyName, faces, scope, diagnostics);
        }
    }

    internal static EmbeddedFont Embed(PresentationFonts fonts, string typeface, FontFace?[] faces, FontEmbeddingScope scope, IDiagnosticsSink? diagnostics)
    {
        if (scope is not (FontEmbeddingScope.UsedCharacters or FontEmbeddingScope.AllCharacters))
        {
            throw new ArgumentOutOfRangeException(nameof(scope), scope, "The scope is not a member of the enumeration.");
        }

        var reporter = new DiagnosticsReporter(diagnostics ?? DiagnosticsSinks.Null);
        foreach (FontFace face in faces.OfType<FontFace>())
        {
            EmbeddingDecision decision = EmbeddingPolicy.Decide(face.EmbeddingPermissions, EmbeddingTarget.Pptx);
            if (!decision.CanEmbed)
            {
                reporter.ReportAndThrow(
                    TextDescriptors.FontNotEmbeddedBecause,
                    new FeatureNotSupportedException(
                        TextDescriptors.FontNotEmbeddedBecause.Code,
                        "The font \"" + MessageText.Sanitize(face.FullName) + "\" does not allow embedding (fsType " + (decision.IsBitmapOnly ? "BitmapOnly" : decision.Usage.ToString()) + ")."));
            }
        }

        Presentation presentation = fonts.Presentation;
        EmbeddedFont? known = fonts.EmbeddedFonts.FirstOrDefault(font => string.Equals(font.Typeface, typeface, StringComparison.OrdinalIgnoreCase));
        IReadOnlySet<int>? characters = scope == FontEmbeddingScope.UsedCharacters ? EmbeddedFontEncoder.GetCharacters(fonts.GetUsedCharacters(), typeface) : null;
        FontFace described = faces.OfType<FontFace>().First();
        EmbeddedFont added = EmbeddedFontEncoder.Encode(presentation, known?.Font ?? EmbeddedFontEncoder.Describe(typeface, described), faces, characters, reporter);
        added = known is null ? added : EmbeddedFontEncoder.Merge(known, added);
        fonts.SetEmbeddedFont(added);
        fonts.EmbedTrueTypeFonts = true;
        fonts.EmbedScope = scope;

        return added;
    }
}

/// <summary>The four styles of a font family, as an embedded font has them.</summary>
internal static class FontFamilyStyles
{
    /// <summary>Gets the style of a face: 0 for regular, 1 for bold, 2 for italic, 3 for bold italic.</summary>
    internal static int GetStyle(FontFace face)
    {
        return (face.IsBold ? 1 : 0) + (face.IsItalic ? 2 : 0);
    }

    /// <summary>Finds the styles that a typeface really has. A style that layout would make from another one is <see langword="null"/>.</summary>
    internal static FontFace?[] Find(string typeface, IFontProvider provider)
    {
        var faces = new FontFace?[DocumentFontLoader.StyleCount];
        for (int style = 0; style < faces.Length; style++)
        {
            FontResolution found = provider.Resolve(new FontRequest(typeface, Bold: (style & 1) != 0, Italic: (style & 2) != 0));
            if (found.Face is { } face)
            {
                faces[GetStyle(face)] ??= face;
            }
        }

        return faces;
    }
}
