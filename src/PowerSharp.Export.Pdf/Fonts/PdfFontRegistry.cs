// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Fonts;

/// <summary>
/// Writes the objects of one Type 0 font at <c>EndDocument</c>, when the glyphs that every page shows are known: the Type 0 font object
/// itself under <see cref="PdfFont.ObjectNumber"/>, its descendant CIDFont, the descriptor, the font program and the <c>ToUnicode</c> map. The
/// embedders of S27.09 implement it.
/// </summary>
internal interface IPdfFontBodyWriter
{
    /// <summary>Writes the objects of a font; the object <see cref="PdfFont.ObjectNumber"/> must be written when the call returns.</summary>
    /// <param name="font">The font, with every glyph that the document shows.</param>
    /// <param name="objects">The object layer; no object is open.</param>
    void WriteFont(PdfFont font, PdfObjectWriter objects);
}

/// <summary>
/// The fonts of a PDF document (spec 27 section 3.5, FR-PDF-186, FR-PDF-212): it interns Type 0 fonts, so that one face is one font for the
/// whole document, collects the glyphs that the pages show, and has the body of every font written at <c>EndDocument</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Identity.</b> A font is named by the SHA-256 hash of the font program, the index of the face in it, the variation coordinates of the
/// instance and the embedding mode, never by the family name: two files with the same family are two fonts, and the same file found under two
/// names, or reached through two <see cref="IFontFaceRef"/> objects with equal content, is one. The same face in the modes
/// <see cref="PdfFontEmbedding.Subset"/> and <see cref="PdfFontEmbedding.Full"/> is two fonts, because the programs differ.
/// </para>
/// <para>
/// <b>Variable faces (FR-PDF-211, FR-LYT-364).</b> A use of a variable face at coordinates other than the default makes the static instance of
/// the face at those coordinates (<see cref="StaticInstancer.Instantiate"/>) and the font is the instance: <see cref="PdfFont.Face"/> is the
/// instance read back as a face, so the embedder that the outline format of the instance needs (TrueType for a face with <c>gvar</c>, a CID-keyed
/// CFF font for a face with <c>CFF2</c>), the widths, the descriptor (<c>/StemV</c> from the weight of the instance, the metrics at the
/// coordinates) and the <c>ToUnicode</c> map all read the instance, never the variable face. <see cref="PdfFont.Variation"/> keeps the coordinates,
/// limited to the axes of the face. Instances are cached per face (program hash and face index) and coordinates, so a face at one location is
/// made once however many runs and pages use it. Coordinates that the face does not vary on (a static face, or locations beyond its axes) are the
/// default, and the face is embedded as before. When the instancer cannot make an instance, the font stays the variable face at the coordinates,
/// and the embedder that handles it reports <c>PS2718</c> and falls back (FR-PDF-208).
/// </para>
/// <para>
/// <b>Numbering and writing.</b> <see cref="Use(IFontFaceRef, PdfFontEmbedding, ReadOnlySpan{uint}, VariationCoordinates)"/> allocates the object
/// number of a font the first time that the font is used (FR-PDF-022) and returns the same <see cref="PdfFont"/> afterwards, adding the glyphs
/// of the call to its set; pages name the object number in their resources through <see cref="NameIn"/>. Nothing of a font is written while
/// pages stream in. <see cref="Schedule"/> queues one writer in the <see cref="PdfDeferredPhase.Fonts"/> phase; it hands every font, in the order of first
/// use, to the <see cref="IPdfFontBodyWriter"/> and fails if the writer leaves the object of the font unwritten. Once the bodies are written the registry accepts no more
/// uses.
/// </para>
/// <para>An instance is not thread-safe.</para>
/// </remarks>
internal sealed class PdfFontRegistry
{
    // CIDs are 16-bit (Identity-H with two-byte codes), so a face may have at most 2^16 glyphs.
    private const int MaxGlyphCount = 65536;

    private readonly PdfObjectWriter _objects;
    private readonly Func<FontFace, VariationCoordinates, FontFace> _instancer;
    private readonly Dictionary<FontKey, PdfFont> _byKey = [];
    private readonly Dictionary<InstanceKey, InstanceEntry> _instances = [];
    private readonly List<PdfFont> _fonts = [];
    private readonly Dictionary<FontKey, FontParts> _parts = [];
    private bool _written;

    /// <summary>Gets or sets the token that cancels <see cref="WriteBodies"/>, checked before every font (FR-PDF-433).</summary>
    public System.Threading.CancellationToken CancellationToken { get; set; }

    /// <summary>Creates an empty registry.</summary>
    /// <param name="objects">The object layer that numbers the fonts.</param>
    /// <param name="instancer">Makes the static instance of a variable face at coordinates (the coordinates are limited to the axes of the face and not the default); <see langword="null"/> for <see cref="StaticInstancer.Instantiate"/>. A seam for tests of the failure path.</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> is <see langword="null"/>.</exception>
    public PdfFontRegistry(PdfObjectWriter objects, Func<FontFace, VariationCoordinates, FontFace>? instancer = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        _objects = objects;
        _instancer = instancer ?? DefaultInstancer;
    }

    /// <summary>Gets or sets the writer of the font bodies; it must be set before the bodies are written when any font was used (the embedders of S27.09 set it).</summary>
    public IPdfFontBodyWriter? BodyWriter { get; set; }

    /// <summary>Gets the number of fonts used so far.</summary>
    public int FontCount => _fonts.Count;

    /// <summary>Gets the fonts in the order of their first use.</summary>
    public IReadOnlyList<PdfFont> Fonts => _fonts;

    /// <summary>Gets a value that tells whether the bodies were written, after which <see cref="Use(IFontFaceRef, PdfFontEmbedding, ReadOnlySpan{uint}, VariationCoordinates)"/> is refused.</summary>
    public bool IsWritten => _written;

    /// <summary>
    /// Gets the face that a run at coordinates is embedded with: the face itself at the default coordinates and for a face that the coordinates do not
    /// vary, else the static instance of the face (made now if it is not cached yet). The run writer asks the embedders (<see cref="PdfFontBodyRouter.CanEmbed"/>)
    /// about this face before it names a font, because a variable face that cannot be instanced stays variable and may have outlines that no embedder takes.
    /// </summary>
    /// <param name="face">The face of a glyph run.</param>
    /// <param name="variation">The variation coordinates of the run; the default for a static face.</param>
    /// <returns>The face that <see cref="Use(IFontFaceRef, PdfFontEmbedding, ReadOnlySpan{uint}, VariationCoordinates)"/> gives the font.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The face has more than 65,536 glyphs, which 16-bit CIDs cannot address.</exception>
    public IFontFaceRef Resolve(IFontFaceRef face, VariationCoordinates variation = default)
    {
        ArgumentNullException.ThrowIfNull(face);
        return variation.IsDefault ? face : GetInstance(face, variation).Face ?? face;
    }

    /// <summary>Interns the font of a face and adds the glyphs that a page shows with it.</summary>
    /// <param name="face">The face of a glyph run.</param>
    /// <param name="embedding">The embedding mode.</param>
    /// <param name="glyphIds">The glyph IDs that the page shows; may be empty, which only interns the font.</param>
    /// <param name="variation">The variation coordinates of the instance; the default for a static face.</param>
    /// <returns>The font; the same object for every use of an equal face and mode.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="embedding"/> is not a defined value, or a glyph ID is not below the glyph count of the face; no glyph is added then.</exception>
    /// <exception cref="ArgumentException">The face has more than 65,536 glyphs, which 16-bit CIDs cannot address.</exception>
    /// <exception cref="InvalidOperationException">The font bodies were written already.</exception>
    public PdfFont Use(IFontFaceRef face, PdfFontEmbedding embedding, ReadOnlySpan<uint> glyphIds, VariationCoordinates variation = default)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (!Enum.IsDefined(embedding))
        {
            throw new ArgumentOutOfRangeException(nameof(embedding), embedding, "The embedding mode is not defined.");
        }

        if (_written)
        {
            throw new InvalidOperationException("The font bodies were written; no font can be used any more.");
        }

        if (!variation.IsDefault)
        {
            // FR-PDF-211: a run at other coordinates is shown with the static instance of the face, made once and cached.
            InstanceEntry instance = GetInstance(face, variation);
            face = instance.Face ?? face;
            variation = instance.Variation;
        }

        FontFaceIdentity identity = face.Identity;
        FontKey key = new(identity, variation, embedding);
        if (!_byKey.TryGetValue(key, out PdfFont? font))
        {
            CheckGlyphCount(face);
            ValidateGlyphs(face, glyphIds);

            // FR-PDF-022: numbered at first reference, which is now; the objects of the body get later numbers.
            font = new PdfFont(_fonts.Count, _objects.AllocateObjectNumber(), face, variation, embedding);
            _byKey.Add(key, font);
            _fonts.Add(font);
        }
        else
        {
            ValidateGlyphs(font.Face, glyphIds);
        }

        foreach (uint glyphId in glyphIds)
        {
            font.AddGlyph(glyphId);
        }

        return font;
    }

    /// <summary>Interns the font of a glyph run and adds the glyphs of the run.</summary>
    /// <param name="run">The glyph run.</param>
    /// <param name="embedding">The embedding mode.</param>
    /// <param name="variation">The variation coordinates of the instance; the default for a static face.</param>
    /// <returns>The font.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="embedding"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">The face has more than 65,536 glyphs.</exception>
    /// <exception cref="InvalidOperationException">The font bodies were written already.</exception>
    public PdfFont Use(GlyphRun run, PdfFontEmbedding embedding, VariationCoordinates variation = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        return Use(run.Face, embedding, run.GlyphIds, variation);
    }

    /// <summary>Gets the resource name of a font in the resources of a page or Form XObject, listing the font there on its first use.</summary>
    /// <param name="resources">The resource scope of the content that shows the font.</param>
    /// <param name="font">A font of this registry.</param>
    /// <returns>The name without the solidus, for example <c>F1</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static string NameIn(PdfResourceScope resources, PdfFont font)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(font);
        return resources.Use(PdfResourceKind.Font, font.ObjectNumber);
    }

    /// <summary>Queues the writer of the font bodies in the <see cref="PdfDeferredPhase.Fonts"/> phase, which runs at <c>EndDocument</c> after the last page.</summary>
    /// <param name="queue">The queue of <c>EndDocument</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="queue"/> is <see langword="null"/>.</exception>
    public void Schedule(DeferredObjectQueue queue)
    {
        ArgumentNullException.ThrowIfNull(queue);
        queue.Add(PdfDeferredPhase.Fonts, WriteBodies);
    }

    /// <summary>Hands every font, in the order of first use, to <see cref="BodyWriter"/> and closes the registry. <see cref="Schedule"/> calls it at <c>EndDocument</c>.</summary>
    /// <exception cref="InvalidOperationException">Fonts were used and <see cref="BodyWriter"/> is <see langword="null"/>, an object is open, the bodies were written already, or the writer left the object of a font unwritten.</exception>
    public void WriteBodies()
    {
        if (_written)
        {
            throw new InvalidOperationException("The font bodies were written already.");
        }

        _written = true;
        if (_fonts.Count == 0)
        {
            return;
        }

        IPdfFontBodyWriter writer = BodyWriter
            ?? throw new InvalidOperationException("The document uses fonts but no font body writer is set.");
        foreach (PdfFont font in _fonts)
        {
            CancellationToken.ThrowIfCancellationRequested();
            if (_objects.OpenObjectNumber != 0)
            {
                throw new InvalidOperationException("Object " + _objects.OpenObjectNumber.ToString(CultureInfo.InvariantCulture) + " is open; the fonts are written at the top level.");
            }

            writer.WriteFont(font, _objects);
            if (!_objects.IsWritten(font.ObjectNumber))
            {
                throw new InvalidOperationException("The font body writer did not write object " + font.ObjectNumber.ToString(CultureInfo.InvariantCulture) + " of font " + font.Index.ToString(CultureInfo.InvariantCulture) + ".");
            }
        }
    }

    /// <summary>
    /// Gets or sets the most elements that the <c>/W</c> array of one font may have, or <see langword="null"/> for no limit. PDF/A-1 allows
    /// <see cref="WidthArrayBuilder.MaxPdfA1ArrayElements"/> (FR-PDF-210).
    /// </summary>
    public int? MaxWidthElements { get; set; }

    /// <summary>
    /// Registers glyphs of a face and gets the font of each. There is one font unless its <c>/W</c> array would exceed <see cref="MaxWidthElements"/>;
    /// then glyphs go to the last font of the face while they fit and to a new one after that. The pages are written before all glyphs are known, so
    /// the parts follow the order of first use.
    /// </summary>
    /// <param name="face">The face.</param>
    /// <param name="embedding">The embedding mode.</param>
    /// <param name="glyphIds">The glyphs.</param>
    /// <returns>One font for all glyphs, or one for each glyph.</returns>
    public PdfFont[] UseParts(IFontFaceRef face, PdfFontEmbedding embedding, ReadOnlySpan<uint> glyphIds)
    {
        if (MaxWidthElements is not { } limit)
        {
            return [Use(face, embedding, glyphIds)];
        }

        FontKey key = new(face.Identity, default, embedding);
        if (!_parts.TryGetValue(key, out FontParts? parts))
        {
            parts = new FontParts(Use(face, embedding, []));
            _parts.Add(key, parts);
        }

        ValidateGlyphs(face, glyphIds);
        var result = new PdfFont[glyphIds.Length];
        for (int i = 0; i < result.Length; i++)
        {
            ushort glyph = (ushort)glyphIds[i];
            if (!parts.ByGlyph.TryGetValue(glyph, out PdfFont? font))
            {
                font = parts.Last;
                if (!Fits(font, glyph, limit))
                {
                    font = new PdfFont(_fonts.Count, _objects.AllocateObjectNumber(), face, default, embedding);
                    _fonts.Add(font);
                    parts.Last = font;
                }

                font.AddGlyph(glyph);
                parts.ByGlyph.Add(glyph, font);
            }

            result[i] = font;
        }

        return result;
    }

    // A glyph takes at most three elements, and glyph 0 is always there.
    private static bool Fits(PdfFont font, ushort glyph, int limit)
    {
        if ((font.UsedGlyphCount + 2) * 3 <= limit)
        {
            return true;
        }

        FontFace? face = font.Face as FontFace ?? Load(font.Face);
        if (face is null)
        {
            return true;
        }

        ushort[] glyphs = [.. new SortedSet<ushort>(font.GetUsedGlyphs()) { 0, glyph }];
        return WidthArrayBuilder.Build(glyphs, WidthArrayBuilder.MeasureAdvances(face, glyphs, default)).ElementCount <= limit;
    }

    private static FontFace DefaultInstancer(FontFace face, VariationCoordinates coordinates)
    {
        return StaticInstancer.Instantiate(face, coordinates).Face;
    }

    private static void CheckGlyphCount(IFontFaceRef face)
    {
        if (face.GlyphCount > MaxGlyphCount)
        {
            throw new ArgumentException(
                "The face has " + face.GlyphCount.ToString(CultureInfo.InvariantCulture) + " glyphs; a CID font has at most 65,536.",
                nameof(face));
        }
    }

    // The face to show at non-default coordinates, from the cache or made now: the static instance, or the unchanged face with the coordinates
    // that the face varies on (default for none), or, when the instance cannot be made, the face and the requested coordinates.
    private InstanceEntry GetInstance(IFontFaceRef face, VariationCoordinates variation)
    {
        InstanceKey key = new(face.Identity, variation);
        if (!_instances.TryGetValue(key, out InstanceEntry? entry))
        {
            CheckGlyphCount(face);
            entry = CreateInstance(face, variation);
            _instances.Add(key, entry);
        }

        return entry;
    }

    private InstanceEntry CreateInstance(IFontFaceRef face, VariationCoordinates variation)
    {
        FontFace? source = face as FontFace ?? Load(face);

        // A glyph ID that the registry accepts must exist in the program that is instanced; a face that does not read is the embedder's to refuse (PS2719).
        if (source is null || source.GlyphCount < face.GlyphCount)
        {
            return new InstanceEntry(null, variation);
        }

        ReadOnlySpan<int> normalized = variation.Normalized;
        var onAxes = VariationCoordinates.FromNormalized(normalized[..Math.Min(normalized.Length, source.Axes.Count)]);
        if (onAxes.IsDefault)
        {
            return new InstanceEntry(face, default);
        }

        try
        {
            return new InstanceEntry(_instancer(source, onAxes), onAxes);
        }
        catch (Exception e) when (IsInstancingFailure(e))
        {
            return new InstanceEntry(null, variation);
        }
    }

    private static FontFace? Load(IFontFaceRef face)
    {
        try
        {
            IReadOnlyList<FontFace> faces = FontFace.Load(face.Program.Bytes, new FontLoadOptions { FaceIndex = face.Identity.FaceIndex });
            return faces.Count == 1 ? faces[0] : null;
        }
        catch (Exception e) when (IsInstancingFailure(e))
        {
            return null;
        }
    }

    private static bool IsInstancingFailure(Exception e)
    {
        return e is NotSupportedException or InvalidOperationException or ArgumentException or CorruptDocumentException or OverflowException or IndexOutOfRangeException;
    }

    private static void ValidateGlyphs(IFontFaceRef face, ReadOnlySpan<uint> glyphIds)
    {
        uint count = (uint)Math.Max(face.GlyphCount, 0);
        foreach (uint glyphId in glyphIds)
        {
            if (glyphId >= count)
            {
                throw new ArgumentOutOfRangeException(nameof(glyphIds), glyphId, "The glyph ID is not below the glyph count of the face (" + count.ToString(CultureInfo.InvariantCulture) + ").");
            }
        }
    }

    private sealed class FontParts(PdfFont first)
    {
        public Dictionary<ushort, PdfFont> ByGlyph { get; } = [];

        public PdfFont Last { get; set; } = first;
    }

    // What the cache of instances holds for a face at coordinates: the face to embed (the instance; the unchanged face when the face has no axis
    // among the coordinates; null when no instance could be made) and the coordinates of the font.
    private sealed record InstanceEntry(IFontFaceRef? Face, VariationCoordinates Variation);

    // The face (program hash and face index) and the coordinates as the run asked for them.
    private readonly struct InstanceKey : IEquatable<InstanceKey>
    {
        private readonly FontFaceIdentity _identity;
        private readonly VariationCoordinates _variation;

        public InstanceKey(FontFaceIdentity identity, VariationCoordinates variation)
        {
            _identity = identity;
            _variation = variation;
        }

        public bool Equals(InstanceKey other)
        {
            return _identity.FaceIndex == other._identity.FaceIndex
                && _variation.Equals(other._variation)
                && _identity.ContentHash.SequenceEqual(other._identity.ContentHash);
        }

        public override bool Equals(object? obj)
        {
            return obj is InstanceKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            HashCode hash = default;
            hash.AddBytes(_identity.ContentHash);
            hash.Add(_identity.FaceIndex);
            hash.Add(_variation);
            return hash.ToHashCode();
        }
    }

    // FR-PDF-212: the font program hash, the face index, the variation coordinates and the embedding mode; the family name, weight and style of the
    // identity are derived from the program and take no part.
    private readonly struct FontKey : IEquatable<FontKey>
    {
        private readonly FontFaceIdentity _identity;
        private readonly VariationCoordinates _variation;
        private readonly PdfFontEmbedding _embedding;

        public FontKey(FontFaceIdentity identity, VariationCoordinates variation, PdfFontEmbedding embedding)
        {
            _identity = identity;
            _variation = variation;
            _embedding = embedding;
        }

        public bool Equals(FontKey other)
        {
            return _identity.FaceIndex == other._identity.FaceIndex
                && _embedding == other._embedding
                && _variation.Equals(other._variation)
                && _identity.ContentHash.SequenceEqual(other._identity.ContentHash);
        }

        public override bool Equals(object? obj)
        {
            return obj is FontKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            HashCode hash = default;
            hash.AddBytes(_identity.ContentHash);
            hash.Add(_identity.FaceIndex);
            hash.Add(_variation);
            hash.Add(_embedding);
            return hash.ToHashCode();
        }
    }
}
