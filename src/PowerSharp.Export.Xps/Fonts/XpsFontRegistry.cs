// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using PowerSharp.Export.Xps.Diagnostics;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Xps.Fonts;

/// <summary>
/// How the program of an embedded font is made (spec 28 FR-XPS-068): it stands in for <c>XpsFontOptions.Embedding</c>, whose public enum
/// <c>XpsFontEmbedding</c> comes with the options of T28.02.01, as <c>PdfFontEmbedding</c> does for the PDF exporter.
/// </summary>
internal enum XpsFontMode
{
    /// <summary>The program holds the glyphs that the document shows, with glyph IDs kept (the glyphs that are not shown are empty placeholders).</summary>
    Subset = 0,

    /// <summary>The complete program of the face: <c>Embedding = Full</c>, or an <c>fsType</c> that forbids subsetting (bit 0x0100).</summary>
    Full = 1,
}

/// <summary>
/// The font program of an <see cref="XpsFont"/>, as <see cref="XpsFontRegistry.Build"/> makes it: the plain bytes of an sfnt font (TrueType, or
/// OpenType with a <c>CFF </c> table), before the obfuscation of section 6.4 is applied (T28.07.02).
/// </summary>
/// <param name="Bytes">The font file; it must not be changed.</param>
/// <param name="IsSubset"><see langword="true"/> when the program holds only the used glyphs; <see langword="false"/> for a complete face, which is also what a failed subset becomes (PS2810).</param>
/// <param name="KeptGlyphs">The glyph IDs that the subset holds, ascending, with glyph 0 first; empty for a complete face.</param>
internal readonly record struct XpsFontProgram(ReadOnlyMemory<byte> Bytes, bool IsSubset, ushort[] KeptGlyphs);

/// <summary>
/// One font of an XPS package (spec 28 FR-XPS-068, FR-XPS-072, FR-XPS-073): a face at one set of variation coordinates in one embedding mode, and
/// the glyphs that the pages have shown with it so far. <see cref="XpsFontRegistry"/> creates it at the first use of the face; the part name and
/// the GUID that obfuscates the font exist once the registry is sealed.
/// </summary>
/// <remarks>The set of used glyphs only grows, until the registry is sealed. An instance is not thread-safe.</remarks>
internal sealed class XpsFont
{
    // Glyph IDs are 16-bit, so the bit set is at most 1,024 words.
    private ulong[]? _bits;
    private int _usedCount;
    private string? _partName;
    private Guid _guid;

    internal XpsFont(int index, IFontFaceRef source, FontFace face, VariationCoordinates variation, XpsFontMode mode, bool obfuscated, bool previewAndPrint)
    {
        Index = index;
        Source = source;
        Face = face;
        Variation = variation;
        Mode = mode;
        IsObfuscated = obfuscated;
        IsPreviewAndPrint = previewAndPrint;
    }

    /// <summary>Gets the position of the font in the order of first use, from 0.</summary>
    public int Index { get; }

    /// <summary>Gets the face of the first use; later uses of an equal face (same font program hash, face index and coordinates) share this font.</summary>
    public IFontFaceRef Source { get; }

    /// <summary>
    /// Gets the face that the program is made from, as the font engine reads it: the face itself for a static face, a single face of a collection
    /// as one face, and for a variable face that is embedded at its coordinates the static instance (FR-XPS-073).
    /// </summary>
    public FontFace Face { get; }

    /// <summary>Gets the identity of <see cref="Source"/>; with <see cref="Variation"/> and the glyph set it names the part.</summary>
    public FontFaceIdentity Identity => Source.Identity;

    /// <summary>Gets the location of the instance in the design space of a variable face, limited to its axes; the default for a static face.</summary>
    public VariationCoordinates Variation { get; }

    /// <summary>Gets the embedding mode that applies: <see cref="XpsFontMode.Full"/> for a face whose <c>fsType</c> forbids subsetting, whatever was asked for.</summary>
    public XpsFontMode Mode { get; }

    /// <summary>Gets a value that tells whether the part is obfuscated (<c>.odttf</c>): the option is on, or the face is licensed for preview and print only (FR-XPS-069).</summary>
    public bool IsObfuscated { get; }

    /// <summary>Gets a value that tells whether the face is licensed for preview and print only (<c>fsType</c> 0x0004 without the editable bit), which needs the restricted-font relationship of FR-XPS-070.</summary>
    public bool IsPreviewAndPrint { get; }

    /// <summary>Gets a value that tells whether <see cref="PartName"/> and <see cref="Guid"/> are known, which they are once the registry is sealed.</summary>
    public bool IsNamed => _partName is not null;

    /// <summary>Gets the name of the font part, for example <c>/Documents/1/Resources/Fonts/0A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.odttf</c>.</summary>
    /// <exception cref="InvalidOperationException">The registry is not sealed yet: the name depends on the glyphs that every page shows.</exception>
    public string PartName => _partName ?? throw NotSealed();

    /// <summary>Gets the GUID of the part name, which is also the obfuscation key of section 6.4.</summary>
    /// <exception cref="InvalidOperationException">The registry is not sealed yet.</exception>
    public Guid Guid => _partName is null ? throw NotSealed() : _guid;

    /// <summary>Gets the number of different glyphs shown so far.</summary>
    public int UsedGlyphCount => _usedCount;

    /// <summary>Tells whether a glyph has been shown with this font.</summary>
    /// <param name="glyphId">The glyph ID in the font program.</param>
    /// <returns><see langword="true"/> when a page shows the glyph.</returns>
    public bool IsUsed(uint glyphId)
    {
        ulong[]? bits = _bits;
        if (bits is null)
        {
            return false;
        }

        uint word = glyphId >> 6;
        return word < (uint)bits.Length && (bits[word] & (1UL << (int)(glyphId & 63))) != 0;
    }

    /// <summary>Gets the glyphs shown so far.</summary>
    /// <returns>The glyph IDs in ascending order, each once; empty when none was shown. Glyph 0 is in the list only if a page shows it.</returns>
    public ushort[] GetUsedGlyphs()
    {
        ulong[]? bits = _bits;
        if (bits is null || _usedCount == 0)
        {
            return [];
        }

        ushort[] glyphs = new ushort[_usedCount];
        int count = 0;
        for (int word = 0; word < bits.Length; word++)
        {
            ulong value = bits[word];
            while (value != 0)
            {
                int bit = BitOperations.TrailingZeroCount(value);
                glyphs[count++] = (ushort)((word << 6) | bit);
                value &= value - 1;
            }
        }

        return glyphs;
    }

    // The caller has checked that the glyph ID is below the glyph count of the face.
    internal void AddGlyph(uint glyphId)
    {
        _bits ??= new ulong[(Source.GlyphCount + 63) >> 6];
        uint word = glyphId >> 6;
        ulong mask = 1UL << (int)(glyphId & 63);
        if ((_bits[word] & mask) == 0)
        {
            _bits[word] |= mask;
            _usedCount++;
        }
    }

    internal void Name(string partName, Guid guid)
    {
        _partName = partName;
        _guid = guid;
    }

    private static InvalidOperationException NotSealed()
    {
        return new InvalidOperationException("The font registry is not sealed: a font part is named by the glyphs that every page shows.");
    }
}

/// <summary>
/// The fonts of an XPS package (spec 28 section 6.2 step 3 and 4, FR-XPS-068, FR-XPS-072, FR-XPS-073, FR-XPS-077): it interns fonts, so that one
/// face is one font part for the whole document, collects the glyphs that the pages show, names every font by a deterministic GUID once the
/// glyph sets are known, and makes the program of each font from the shared subsetter of chapter 12.
/// </summary>
/// <remarks>
/// <para>
/// <b>Identity.</b> A font is named by the SHA-256 hash of the font program, the index of the face in it, the coordinates of the instance and the
/// embedding mode, never by the family name: the same file reached through two <see cref="IFontFaceRef"/> objects with equal content is one font,
/// and the same face in the modes <see cref="XpsFontMode.Subset"/> and <see cref="XpsFontMode.Full"/> is two fonts, because the programs differ.
/// A face whose <c>fsType</c> forbids subsetting (bit 0x0100) is embedded in full whatever mode was asked for, so both requests are one font.
/// </para>
/// <para>
/// <b>Programs.</b> A subset keeps the glyph IDs, so the <c>Indices</c> of the <c>Glyphs</c> elements stay the glyph IDs of the source face: the
/// glyphs that are shown and the components of composite glyphs are kept and the others are empty placeholders, without layout tables or
/// hinting. A face with CFF outlines stays an OpenType font with a <c>CFF </c> table; a face of a collection is embedded as the standalone font of
/// that face; a variable face is embedded as the static instance at the coordinates of the run (the default instance for a face used at its
/// defaults), never with <c>fvar</c> or <c>CFF2</c> data, which XPS consumers do not read (FR-XPS-073). When the subsetter fails the font is
/// embedded in full and PS2810 is reported (FR-XPS-077).
/// </para>
/// <para>
/// <b>Names.</b> The GUID of a subset is the name-based UUID (<see cref="XpsPartNames.Font"/>) of the identity, the coordinates and the sorted
/// glyph set; that of a complete face of the identity and the coordinates only, with the mode folded into the identity so that a subset of every
/// glyph and the complete face never share a name. The glyph set is final only after the last page, so <see cref="Seal"/> assigns the names and
/// <see cref="XpsFont.PartName"/> is not available before; a caller that needs the name while it writes the pages (the <c>FontUri</c> of a
/// <c>Glyphs</c> element) must know the glyph sets first.
/// </para>
/// <para>
/// <b>Obfuscation.</b> The registry only says whether a part is obfuscated (<see cref="XpsFont.IsObfuscated"/>) and gives the plain program; the
/// exclusive or of section 6.4 is applied when the part is written (T28.07.02). Whether a face may be embedded at all is the policy of T28.07.03;
/// a face that the policy sends to outlines is not given to <see cref="TryUse"/>.
/// </para>
/// <para>An instance is not thread-safe.</para>
/// </remarks>
internal sealed class XpsFontRegistry
{
    private static readonly byte[] s_fullSuffix = "xps:full"u8.ToArray();

    private readonly XpsPartNames _names;
    private readonly bool _obfuscate;
    private readonly DiagnosticsReporter? _diagnostics;
    private readonly Func<FontFace, SubsetRequest, FontSubset> _subsetter;
    private readonly Func<FontFace, VariationCoordinates, FontFace> _instancer;
    private readonly Dictionary<FontKey, XpsFont> _byKey = [];
    private readonly HashSet<FontKey> _unusable = [];
    private readonly Dictionary<FontKey, FontFace?> _loaded = [];
    private readonly List<XpsFont> _fonts = [];
    private readonly HashSet<int> _reported = [];
    private bool _sealed;

    /// <summary>Creates an empty registry.</summary>
    /// <param name="names">The part names of the package; the registry takes the names of its font parts from it.</param>
    /// <param name="obfuscate"><c>XpsFontOptions.Obfuscate</c>: whether fonts are obfuscated (<c>.odttf</c>). A face licensed for preview and print only is obfuscated whatever this says (FR-XPS-069).</param>
    /// <param name="diagnostics">Receives PS2810; <see langword="null"/> to report nothing.</param>
    /// <param name="subsetter">Makes the subsets; <see langword="null"/> for <see cref="FontSubsetter.Subset"/>. A seam for tests of the failure path.</param>
    /// <param name="instancer">Makes the static instance of a variable face at coordinates (limited to the axes of the face); <see langword="null"/> for <see cref="StaticInstancer.Instantiate"/>. A seam for tests of the failure path.</param>
    /// <exception cref="ArgumentNullException"><paramref name="names"/> is <see langword="null"/>.</exception>
    public XpsFontRegistry(
        XpsPartNames names,
        bool obfuscate = true,
        DiagnosticsReporter? diagnostics = null,
        Func<FontFace, SubsetRequest, FontSubset>? subsetter = null,
        Func<FontFace, VariationCoordinates, FontFace>? instancer = null)
    {
        ArgumentNullException.ThrowIfNull(names);
        _names = names;
        _obfuscate = obfuscate;
        _diagnostics = diagnostics;
        _subsetter = subsetter ?? FontSubsetter.Subset;
        _instancer = instancer ?? DefaultInstancer;
    }

    /// <summary>Gets the number of fonts used so far.</summary>
    public int FontCount => _fonts.Count;

    /// <summary>Gets the fonts in the order of their first use.</summary>
    public IReadOnlyList<XpsFont> Fonts => _fonts;

    /// <summary>Gets a value that tells whether the registry was sealed, after which no font can be used any more and every font has its name.</summary>
    public bool IsSealed => _sealed;

    /// <summary>Interns the font of a face and adds the glyphs that a page shows with it.</summary>
    /// <param name="face">The face of a glyph run.</param>
    /// <param name="mode">The embedding mode that the options ask for.</param>
    /// <param name="glyphIds">The glyph IDs that the page shows; may be empty, which only interns the font.</param>
    /// <param name="font">The font; the same object for every use of an equal face and mode. <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <param name="variation">The coordinates of the instance of a variable face; the default for a static face. Coordinates beyond the axes of the face are ignored.</param>
    /// <returns>
    /// <see langword="true"/> when the face can be embedded. <see langword="false"/> when its program cannot be read, has bitmap outlines only, or is a
    /// variable face that no static instance can be made of (FR-XPS-077): the run is then drawn as outlines.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value, or a glyph ID is not below the glyph count of the face; no glyph is added then.</exception>
    /// <exception cref="InvalidOperationException">The registry was sealed.</exception>
    public bool TryUse(IFontFaceRef face, XpsFontMode mode, ReadOnlySpan<uint> glyphIds, [NotNullWhen(true)] out XpsFont? font, VariationCoordinates variation = default)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "The embedding mode is not defined.");
        }

        if (_sealed)
        {
            throw new InvalidOperationException("The font registry was sealed; no font can be used any more.");
        }

        ValidateGlyphs(face, glyphIds);
        FontFace? engine = Engine(face);
        font = null;
        if (engine is null || engine.OutlineFormat == FontOutlineFormat.BitmapOnly)
        {
            return false;
        }

        // FR-XPS-068: an fsType that forbids subsetting makes the font a complete one, so that a Subset and a Full request are the same font.
        FontEmbeddingPermissions permissions = engine.EmbeddingPermissions;
        XpsFontMode effective = mode == XpsFontMode.Subset && (permissions & FontEmbeddingPermissions.NoSubsetting) != 0 ? XpsFontMode.Full : mode;
        VariationCoordinates onAxes = OnAxes(engine, variation);
        FontKey key = new(face.Identity, onAxes, (int)effective);
        if (!_byKey.TryGetValue(key, out XpsFont? known))
        {
            if (_unusable.Contains(key))
            {
                return false;
            }

            FontFace? embedded = EmbeddedFace(engine, onAxes, effective);
            if (embedded is null)
            {
                _ = _unusable.Add(key);
                return false;
            }

            bool previewAndPrint = (permissions & (FontEmbeddingPermissions.PreviewAndPrint | FontEmbeddingPermissions.Editable)) == FontEmbeddingPermissions.PreviewAndPrint;
            known = new XpsFont(_fonts.Count, face, embedded, onAxes, effective, _obfuscate || previewAndPrint, previewAndPrint);
            _byKey.Add(key, known);
            _fonts.Add(known);
        }

        foreach (uint glyphId in glyphIds)
        {
            known.AddGlyph(glyphId);
        }

        font = known;
        return true;
    }

    /// <summary>
    /// Closes the registry for new uses and names every font part, in the order of first use (FR-XPS-072): the name-based UUID of the identity, the
    /// coordinates and the glyph set, with the extension <c>.odttf</c> or <c>.ttf</c>. Call it after the last page, when every glyph set is final.
    /// </summary>
    /// <exception cref="InvalidOperationException">The registry was sealed already.</exception>
    public void Seal()
    {
        if (_sealed)
        {
            throw new InvalidOperationException("The font registry was sealed already.");
        }

        _sealed = true;
        foreach (XpsFont font in _fonts)
        {
            // A complete face does not depend on the glyphs that were shown, so its name does not either; the mode is part of its identity.
            bool full = font.Mode == XpsFontMode.Full;
            ReadOnlySpan<ushort> glyphs = full ? default : font.GetUsedGlyphs();
            string name = _names.Font(full ? FullIdentity(font.Identity) : font.Identity, font.Variation, glyphs, font.IsObfuscated, out Guid guid);
            font.Name(name, guid);
        }
    }

    /// <summary>Makes the program of a font: the subset of its glyphs with glyph IDs kept, or the complete face; a failed subset becomes the complete face with PS2810 (FR-XPS-077).</summary>
    /// <param name="font">A font of this registry.</param>
    /// <returns>The plain program, to be obfuscated when <see cref="XpsFont.IsObfuscated"/> says so.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="font"/> is not a font of this registry.</exception>
    /// <exception cref="InvalidOperationException">The registry is not sealed yet: the glyph set of a subset is not final.</exception>
    public XpsFontProgram Build(XpsFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        if (font.Index >= _fonts.Count || !ReferenceEquals(_fonts[font.Index], font))
        {
            throw new ArgumentException("The font does not belong to this registry.", nameof(font));
        }

        if (!_sealed)
        {
            throw new InvalidOperationException("The font registry is not sealed: the glyphs of the subset are not final.");
        }

        if (font.Mode == XpsFontMode.Full)
        {
            return new XpsFontProgram(font.Face.GetFontProgram(), IsSubset: false, []);
        }

        try
        {
            // The glyph IDs are the content: no code points, and no closure over the layout tables, because the glyphs are already the result of
            // shaping. Layout tables and hinting are not needed to show a glyph by its index.
            SubsetRequest request = new(
                new HashSet<int>(),
                new HashSet<ushort>(font.GetUsedGlyphs()),
                LayoutClosure: false,
                RetainGlyphIds: true,
                KeepHinting: false,
                KeepLayoutTables: false,
                Names: SubsetNameTable.Minimal);
            FontSubset subset = _subsetter(font.Face, request);
            return new XpsFontProgram(subset.FontProgram, IsSubset: true, [.. subset.KeptGlyphs]);
        }
        catch (Exception e) when (IsFontFailure(e))
        {
            Report(font);
            return new XpsFontProgram(font.Face.GetFontProgram(), IsSubset: false, []);
        }
    }

    private static FontFace DefaultInstancer(FontFace face, VariationCoordinates coordinates)
    {
        return StaticInstancer.Instantiate(face, coordinates).Face;
    }

    // The identity that names a complete face: the same face with a content hash that also says "complete", so that it never equals the identity of a subset.
    private static FontFaceIdentity FullIdentity(FontFaceIdentity identity)
    {
        byte[] input = new byte[identity.ContentHash.Length + s_fullSuffix.Length];
        identity.ContentHash.CopyTo(input);
        s_fullSuffix.CopyTo(input, identity.ContentHash.Length);
        return FontFaceIdentity.Create(identity.Family, identity.Weight, identity.Stretch, identity.Style, identity.FaceIndex, SHA256.HashData(input));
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

    // The coordinates of the axes that the face has; the default for a face without axes.
    private static VariationCoordinates OnAxes(FontFace face, VariationCoordinates variation)
    {
        int axes = face.Axes.Count;
        if (axes == 0 || variation.IsDefault)
        {
            return default;
        }

        ReadOnlySpan<int> normalized = variation.Normalized;
        return VariationCoordinates.FromNormalized(normalized[..Math.Min(normalized.Length, axes)]);
    }

    // The face that the program of a font is made from: the face itself, or for a variable face its static instance. A subset of a face with TrueType
    // or CFF outlines at the default coordinates needs no instance, because the subsetter drops the variation tables and so makes the default
    // instance; CFF2 outlines and every other location need one. Null when no usable face results.
    private FontFace? EmbeddedFace(FontFace engine, VariationCoordinates onAxes, XpsFontMode mode)
    {
        FontFace result = engine;
        if (engine.Axes.Count > 0 && (!onAxes.IsDefault || mode == XpsFontMode.Full || engine.OutlineFormat == FontOutlineFormat.Cff2))
        {
            try
            {
                result = _instancer(engine, onAxes);
            }
            catch (Exception e) when (IsFontFailure(e))
            {
                return null;
            }
        }

        return result.OutlineFormat is FontOutlineFormat.TrueType or FontOutlineFormat.Cff && result.GlyphCount >= engine.GlyphCount ? result : null;
    }

    // The face as the font engine reads it, once per program hash and face index; null when the program does not read, or holds fewer glyphs than the
    // reference says (a glyph ID that was accepted must exist in the program that is subset).
    private FontFace? Engine(IFontFaceRef face)
    {
        FontKey key = new(face.Identity, default, -1);
        if (_loaded.TryGetValue(key, out FontFace? known))
        {
            return known;
        }

        FontFace? loaded = face as FontFace ?? Load(face);
        if (loaded is not null && loaded.GlyphCount < face.GlyphCount)
        {
            loaded = null;
        }

        _loaded.Add(key, loaded);
        return loaded;
    }

    private static FontFace? Load(IFontFaceRef face)
    {
        try
        {
            IReadOnlyList<FontFace> faces = FontFace.Load(face.Program.Bytes, new FontLoadOptions { FaceIndex = face.Identity.FaceIndex });
            return faces.Count == 1 ? faces[0] : null;
        }
        catch (Exception e) when (IsFontFailure(e))
        {
            return null;
        }
    }

    private static bool IsFontFailure(Exception e)
    {
        return e is NotSupportedException or InvalidOperationException or ArgumentException or CorruptDocumentException or OverflowException or IndexOutOfRangeException;
    }

    // PS2810, once per font.
    private void Report(XpsFont font)
    {
        DiagnosticsReporter? reporter = _diagnostics;
        if (reporter is null || !_reported.Add(font.Index))
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.SubsettingFailed2;
        if (reporter.IsEnabled(descriptor))
        {
            reporter.Report(descriptor, deduplicationKey: "PS2810|" + font.Index.ToString(CultureInfo.InvariantCulture));
        }

        reporter.ThrowIfAborted();
    }

    // The face (program hash and face index), the coordinates and the mode (-1 for the face as the engine reads it).
    private readonly struct FontKey : IEquatable<FontKey>
    {
        private readonly FontFaceIdentity _identity;
        private readonly VariationCoordinates _variation;
        private readonly int _mode;

        public FontKey(FontFaceIdentity identity, VariationCoordinates variation, int mode)
        {
            _identity = identity;
            _variation = variation;
            _mode = mode;
        }

        public bool Equals(FontKey other)
        {
            return _identity.FaceIndex == other._identity.FaceIndex
                && _mode == other._mode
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
            hash.Add(_mode);
            return hash.ToHashCode();
        }
    }
}
