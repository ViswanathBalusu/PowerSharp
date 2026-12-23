// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Import.Pdf.Fonts.Type1;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>
/// The face of an embedded font program for the display list (T31.12.07, FR-IMP-199): the outlines, advances and file of the font engine, under the name of
/// the PDF font, with the ascent and descent of its descriptor.
/// </summary>
/// <remarks>
/// Faces of equal identity must agree in all their values, and the identity does not cover the descriptor, so a document makes its faces with one
/// <see cref="Cache"/>, which gives the first face again for the same name and program.
/// </remarks>
internal sealed class PdfFontFace : IFontFaceRef
{
    private static readonly Lazy<IFontFaceRef> s_blank = new(CreateBlank, LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly IFontFaceRef _face;

    private PdfFontFace(IFontFaceRef face, FontFaceIdentity identity, FontFaceMetrics metrics)
    {
        _face = face;
        Identity = identity;
        Metrics = metrics;
    }

    /// <summary>Gets a face whose only glyph draws nothing: for fonts without any program, and for Type 3 fonts, whose glyphs are content.</summary>
    public static IFontFaceRef Blank => s_blank.Value;

    /// <inheritdoc/>
    public FontFaceIdentity Identity { get; }

    /// <inheritdoc/>
    public int UnitsPerEm => _face.UnitsPerEm;

    /// <inheritdoc/>
    public int GlyphCount => _face.GlyphCount;

    /// <inheritdoc/>
    public FontFaceMetrics Metrics { get; }

    /// <inheritdoc/>
    public FontProgram Program => _face.Program;

    /// <inheritdoc/>
    public Path GetOutline(uint glyphId)
    {
        return _face.GetOutline(glyphId);
    }

    /// <inheritdoc/>
    public float GetHorizontalAdvance(uint glyphId)
    {
        return _face.GetHorizontalAdvance(glyphId);
    }

    /// <inheritdoc/>
    public float GetVerticalAdvance(uint glyphId)
    {
        return _face.GetVerticalAdvance(glyphId);
    }

    private static FontFace CreateBlank()
    {
        var program = new Type1Program
        {
            FontMatrix = [0.001, 0, 0, 0.001, 0, 0],
            Encoding = Encodings.Empty,
            GlyphNames = [],
            Charstrings = new Dictionary<string, ReadOnlyMemory<byte>>(),
            Subroutines = new Dictionary<int, ReadOnlyMemory<byte>>(),
        };
        return FontFace.LoadCff(Type1Converter.ToCff(program, new LimitGuard(new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None)));
    }

    /// <summary>The faces of one document.</summary>
    internal sealed class Cache
    {
        private readonly Dictionary<FontFaceIdentity, PdfFontFace> _faces = [];

        /// <summary>Gets the face of a program.</summary>
        /// <param name="program">The program.</param>
        /// <param name="descriptor">The descriptor of the font.</param>
        /// <returns>The face.</returns>
        public PdfFontFace Get(FontFace program, FontDescriptor descriptor)
        {
            ArgumentNullException.ThrowIfNull(program);
            ArgumentNullException.ThrowIfNull(descriptor);
            IFontFaceRef face = program;
            string family = descriptor.Names.PostScriptName;
            var identity = FontFaceIdentity.Create(
                family.Length > 0 ? family : "PDF font",
                Math.Clamp(descriptor.Weight, FontFaceIdentity.MinWeight, FontFaceIdentity.MaxWeight),
                face.Identity.Stretch,
                descriptor.IsItalic ? FontFaceStyle.Italic : FontFaceStyle.Normal,
                face.Identity.FaceIndex,
                face.Identity.ContentHash);
            if (!_faces.TryGetValue(identity, out PdfFontFace? known))
            {
                known = new PdfFontFace(face, identity, GetMetrics(face.Metrics, descriptor));
                _faces.Add(identity, known);
            }

            return known;
        }

        private static FontFaceMetrics GetMetrics(in FontFaceMetrics program, FontDescriptor descriptor)
        {
            // Both numbers or none: one of them alone says little about the line.
            return descriptor.Ascent > 0 && descriptor.Descent < 0
                ? new FontFaceMetrics(
                    (float)(descriptor.Ascent / 1000),
                    (float)(descriptor.Descent / 1000),
                    0,
                    program.VerticalAscender,
                    program.VerticalDescender,
                    program.VerticalLineGap)
                : program;
        }
    }
}
