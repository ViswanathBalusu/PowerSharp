// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Runtime.InteropServices;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Graphics.Text;

/// <summary>
/// A run of glyphs of one font face at one size, positioned in page space, with the text it was shaped from (spec 03
/// section 4.7, FR-DLS-060, FR-DLS-065): what a <c>DrawGlyphRun</c> command draws.
/// </summary>
/// <remarks>
/// <para>
/// <b>Contents.</b> The run holds the font face, the em size in points, the glyph IDs in visual order, their
/// <see cref="Positions"/> (advances and offsets in points), the baseline <see cref="Origin"/> of the first glyph, the
/// <see cref="Orientation"/>, the Unicode bidi embedding level, an optional BCP 47 language tag, the source text and, for every
/// glyph, the UTF-16 range of the source text it stands for. Fixed-layout backends write the font program and the clusters
/// as ToUnicode and ActualText; rasterizers draw the outlines of the face. Text decorations (underline, strikethrough,
/// highlight) are never part of a run; scene construction emits them as separate paths (FR-DLS-065).
/// </para>
/// <para>
/// <b>Vertical runs.</b> In a vertical run (FR-DLS-064) the glyphs advance down the column (+y). <see cref="Origin"/> lies on
/// the em-box center line of the column, which stays at <c>x = Origin.X</c> for every glyph until an offset moves it; each
/// glyph is <see cref="VerticalGlyphForm.Upright"/> or <see cref="VerticalGlyphForm.Rotated90"/>, as the text engine decided.
/// <see cref="GetGlyphOrigin"/> gives the pen position of each glyph for both orientations. The advances are the vertical
/// advances of the face (<see cref="IFontFaceRef.GetVerticalAdvance"/>) scaled to points, or whatever the text engine
/// computed after kerning and justification.
/// </para>
/// <para>
/// <b>Validation.</b> <see cref="Create(IFontFaceRef, float, ReadOnlySpan{uint}, GlyphPositions, PointF, GlyphOrientation, int, string, string, ReadOnlySpan{GlyphCluster}, ReadOnlySpan{VerticalGlyphForm})"/>
/// rejects a face that is <see langword="null"/>; an em size that is not finite and greater than 0; glyph IDs, positions,
/// clusters and glyph forms of different counts; a glyph form that is not defined, or not upright in a horizontal run; glyph IDs
/// the face does not have; NaN or infinite advances, offsets or origin; an orientation that is not defined; a bidi level above
/// <see cref="MaxBidiLevel"/>; a language tag that is not well-formed; and cluster ranges that leave the source text. The
/// structure of the cluster map (monotonic order, no split surrogate pairs, every character covered) is checked by
/// <see cref="ClusterMap"/> (T03.07.03), not here.
/// </para>
/// <para>
/// <b>Equality.</b> Two runs are equal when their faces have equal <see cref="FontFaceIdentity"/> (the faces need not be the
/// same object), and the size, glyph IDs, positions, origin, orientation, bidi level, language (ordinal), source text
/// (ordinal), clusters, glyph forms and synthetic style are all equal, so resource interning (FR-DLS-011) stores equal runs once. The run owns
/// private copies of every array it is created from and has no mutating member, so it is safe to share between threads.
/// </para>
/// <para>
/// <b>Synthetic style.</b> A run carries the <see cref="Text.SyntheticStyle"/> the text engine chose when the family lacks a bold or
/// an italic face (spec 03 section 4.7, FR-DLS-063): a bold stroke width in em units and an oblique skew angle in radians. Every
/// backend derives the bold outline and the skew from these two numbers with the helpers of <see cref="Text.SyntheticStyle"/>, so
/// <see cref="GlyphRunGeometry"/>, the glyph clips, the rasterizer, the binary encoding and the text form all read them from the run
/// and no caller passes them on the side. The constructor of <see cref="Text.SyntheticStyle"/> validates both numbers, and
/// <c>Create</c> checks them again; a run created without a style has <see cref="Text.SyntheticStyle.None"/>.
/// </para>
/// </remarks>
public sealed class GlyphRun : IEquatable<GlyphRun>
{
    /// <summary>The largest bidi level, 125 (the maximum explicit depth of the Unicode Bidirectional Algorithm, UAX #9, plus one).</summary>
    public const int MaxBidiLevel = 125;

    // The forms of nearly every run: all upright. The array is never written, and longer runs have one of their own.
    private static readonly VerticalGlyphForm[] s_upright = new VerticalGlyphForm[1024];

    // The clusters of nearly every run: one character for each glyph, in their order. The array is never written, and other runs have one of their own.
    private static readonly GlyphCluster[] s_characters = CreateCharacters(1024);

    private readonly uint[] _glyphIds;
    private readonly GlyphCluster[] _clusters;
    private readonly VerticalGlyphForm[] _forms;

    // The caller hands over validated arrays that nothing else refers to.
    private GlyphRun(
        IFontFaceRef face,
        float emSize,
        uint[] glyphIds,
        GlyphPositions positions,
        PointF origin,
        GlyphOrientation orientation,
        int bidiLevel,
        string? language,
        string sourceText,
        GlyphCluster[] clusters,
        VerticalGlyphForm[] forms,
        SyntheticStyle syntheticStyle)
    {
        Face = face;
        EmSize = emSize;
        _glyphIds = glyphIds;
        Positions = positions;
        Origin = origin;
        Orientation = orientation;
        BidiLevel = bidiLevel;
        Language = language;
        SourceText = sourceText;
        _clusters = clusters;
        _forms = forms;
        SyntheticStyle = syntheticStyle;
    }

    /// <summary>Gets the font face of every glyph of the run.</summary>
    public IFontFaceRef Face { get; }

    /// <summary>Gets the size of one em in points; it is finite and greater than 0.</summary>
    public float EmSize { get; }

    /// <summary>Gets the number of glyphs.</summary>
    public int GlyphCount => _glyphIds.Length;

    /// <summary>Gets the glyph IDs in visual order as a read-only view of the private storage.</summary>
    public ReadOnlySpan<uint> GlyphIds => _glyphIds;

    /// <summary>Gets the advances and offsets of the glyphs in points, in visual order; it has <see cref="GlyphCount"/> entries.</summary>
    public GlyphPositions Positions { get; }

    /// <summary>Gets the baseline origin of the first glyph in page space (points, +y downward), before its offset.</summary>
    public PointF Origin { get; }

    /// <summary>Gets the direction in which the glyphs advance.</summary>
    public GlyphOrientation Orientation { get; }

    /// <summary>Gets the Unicode bidi embedding level of the run, 0 to <see cref="MaxBidiLevel"/>: even levels read left to right, odd levels right to left.</summary>
    public int BidiLevel { get; }

    /// <summary>Gets a value that tells whether the bidi level is odd, so that the run reads right to left.</summary>
    public bool IsRightToLeft => (BidiLevel & 1) != 0;

    /// <summary>Gets the BCP 47 language tag of the text as given, or <see langword="null"/> when it is unknown.</summary>
    public string? Language { get; }

    /// <summary>Gets the text the run was shaped from, in logical order; the clusters index into it.</summary>
    public string SourceText { get; }

    /// <summary>Gets, for every glyph in visual order, the UTF-16 range of <see cref="SourceText"/> it stands for, as a read-only view of the private storage.</summary>
    public ReadOnlySpan<GlyphCluster> Clusters => _clusters.AsSpan(0, _glyphIds.Length);

    /// <summary>
    /// Gets, for every glyph in visual order, how it stands in its column, as a read-only view of the private storage. Every entry
    /// of a horizontal run is <see cref="VerticalGlyphForm.Upright"/>.
    /// </summary>
    public ReadOnlySpan<VerticalGlyphForm> GlyphForms => _forms.AsSpan(0, _glyphIds.Length);

    /// <summary>
    /// Gets the synthetic bold width (em units) and oblique angle (radians) that the backends apply to the glyph outlines of the run
    /// (FR-DLS-063); <see cref="Text.SyntheticStyle.None"/> when the face is used as it is.
    /// </summary>
    public SyntheticStyle SyntheticStyle { get; }

    /// <summary>Tells whether two runs are equal; see <see cref="Equals(GlyphRun)"/>.</summary>
    /// <param name="left">The first run, or <see langword="null"/>.</param>
    /// <param name="right">The second run, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or both are equal.</returns>
    public static bool operator ==(GlyphRun? left, GlyphRun? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two runs differ; see <see cref="Equals(GlyphRun)"/>.</summary>
    /// <param name="left">The first run, or <see langword="null"/>.</param>
    /// <param name="right">The second run, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when exactly one is <see langword="null"/> or they are not equal.</returns>
    public static bool operator !=(GlyphRun? left, GlyphRun? right)
    {
        return !(left == right);
    }

    /// <summary>Creates a glyph run after validating its contents; every glyph is <see cref="VerticalGlyphForm.Upright"/>.</summary>
    /// <param name="face">The font face of the glyphs.</param>
    /// <param name="emSize">The size of one em in points; finite and greater than 0.</param>
    /// <param name="glyphIds">The glyph IDs in visual order, each less than <see cref="IFontFaceRef.GlyphCount"/>; the run keeps a copy.</param>
    /// <param name="positions">The advances and offsets of the glyphs in points, as many as <paramref name="glyphIds"/>.</param>
    /// <param name="origin">The baseline origin of the first glyph in page space, in points; finite.</param>
    /// <param name="orientation">The direction in which the glyphs advance.</param>
    /// <param name="bidiLevel">The Unicode bidi embedding level, 0 to <see cref="MaxBidiLevel"/>.</param>
    /// <param name="language">The BCP 47 language tag of the text, or <see langword="null"/> when it is unknown.</param>
    /// <param name="sourceText">The text the run was shaped from, in logical order; empty for a run without text.</param>
    /// <param name="clusters">For each glyph in visual order, the UTF-16 range of <paramref name="sourceText"/> it stands for, as many as <paramref name="glyphIds"/>; the run keeps a copy.</param>
    /// <returns>The glyph run.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/>, <paramref name="positions"/> or <paramref name="sourceText"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="positions"/> or <paramref name="clusters"/> does not have as many entries as <paramref name="glyphIds"/>, or
    /// <paramref name="language"/> is not a well-formed BCP 47 tag.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="emSize"/> is not finite or not greater than 0, <paramref name="origin"/> has a NaN or infinite component,
    /// <paramref name="orientation"/> is not a defined value, <paramref name="bidiLevel"/> is outside 0 to <see cref="MaxBidiLevel"/>,
    /// a glyph ID is not less than <see cref="IFontFaceRef.GlyphCount"/>, or a cluster range is negative or leaves <paramref name="sourceText"/>.
    /// </exception>
    public static GlyphRun Create(
        IFontFaceRef face,
        float emSize,
        ReadOnlySpan<uint> glyphIds,
        GlyphPositions positions,
        PointF origin,
        GlyphOrientation orientation,
        int bidiLevel,
        string? language,
        string sourceText,
        ReadOnlySpan<GlyphCluster> clusters)
    {
        return Create(face, emSize, glyphIds, positions, origin, orientation, bidiLevel, language, sourceText, clusters, glyphIds.Length <= s_upright.Length ? s_upright.AsSpan(0, glyphIds.Length) : new VerticalGlyphForm[glyphIds.Length], default);
    }

    /// <summary>Creates a glyph run after validating its contents, with the form of every glyph in its column.</summary>
    /// <param name="face">The font face of the glyphs.</param>
    /// <param name="emSize">The size of one em in points; finite and greater than 0.</param>
    /// <param name="glyphIds">The glyph IDs in visual order, each less than <see cref="IFontFaceRef.GlyphCount"/>; the run keeps a copy.</param>
    /// <param name="positions">The advances and offsets of the glyphs in points, as many as <paramref name="glyphIds"/>.</param>
    /// <param name="origin">
    /// The origin of the first glyph in page space, in points; finite. For a horizontal run it lies on the baseline; for a vertical
    /// run it lies on the center line of the column (the em-box center line), where the pen of every glyph stays.
    /// </param>
    /// <param name="orientation">The direction in which the glyphs advance.</param>
    /// <param name="bidiLevel">The Unicode bidi embedding level, 0 to <see cref="MaxBidiLevel"/>.</param>
    /// <param name="language">The BCP 47 language tag of the text, or <see langword="null"/> when it is unknown.</param>
    /// <param name="sourceText">The text the run was shaped from, in logical order; empty for a run without text.</param>
    /// <param name="clusters">For each glyph in visual order, the UTF-16 range of <paramref name="sourceText"/> it stands for, as many as <paramref name="glyphIds"/>; the run keeps a copy.</param>
    /// <param name="forms">For each glyph in visual order, whether it is upright or turned a quarter turn, as many as <paramref name="glyphIds"/>; all must be <see cref="VerticalGlyphForm.Upright"/> when <paramref name="orientation"/> is horizontal; the run keeps a copy.</param>
    /// <returns>The glyph run.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/>, <paramref name="positions"/> or <paramref name="sourceText"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="positions"/>, <paramref name="clusters"/> or <paramref name="forms"/> does not have as many entries as
    /// <paramref name="glyphIds"/>, <paramref name="language"/> is not a well-formed BCP 47 tag, or a horizontal run has a glyph
    /// that is not <see cref="VerticalGlyphForm.Upright"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="emSize"/> is not finite or not greater than 0, <paramref name="origin"/> has a NaN or infinite component,
    /// <paramref name="orientation"/> or a form is not a defined value, <paramref name="bidiLevel"/> is outside 0 to
    /// <see cref="MaxBidiLevel"/>, a glyph ID is not less than <see cref="IFontFaceRef.GlyphCount"/>, or a cluster range is
    /// negative or leaves <paramref name="sourceText"/>.
    /// </exception>
    public static GlyphRun Create(
        IFontFaceRef face,
        float emSize,
        ReadOnlySpan<uint> glyphIds,
        GlyphPositions positions,
        PointF origin,
        GlyphOrientation orientation,
        int bidiLevel,
        string? language,
        string sourceText,
        ReadOnlySpan<GlyphCluster> clusters,
        ReadOnlySpan<VerticalGlyphForm> forms)
    {
        return Create(face, emSize, glyphIds, positions, origin, orientation, bidiLevel, language, sourceText, clusters, forms, default);
    }

    /// <summary>Creates a glyph run after validating its contents, with the form of every glyph in its column and a synthetic style.</summary>
    /// <param name="face">The font face of the glyphs.</param>
    /// <param name="emSize">The size of one em in points; finite and greater than 0.</param>
    /// <param name="glyphIds">The glyph IDs in visual order, each less than <see cref="IFontFaceRef.GlyphCount"/>; the run keeps a copy.</param>
    /// <param name="positions">The advances and offsets of the glyphs in points, as many as <paramref name="glyphIds"/>.</param>
    /// <param name="origin">The origin of the first glyph in page space, in points; finite; on the baseline of a horizontal run and on the center line of the column of a vertical one.</param>
    /// <param name="orientation">The direction in which the glyphs advance.</param>
    /// <param name="bidiLevel">The Unicode bidi embedding level, 0 to <see cref="MaxBidiLevel"/>.</param>
    /// <param name="language">The BCP 47 language tag of the text, or <see langword="null"/> when it is unknown.</param>
    /// <param name="sourceText">The text the run was shaped from, in logical order; empty for a run without text.</param>
    /// <param name="clusters">For each glyph in visual order, the UTF-16 range of <paramref name="sourceText"/> it stands for, as many as <paramref name="glyphIds"/>; the run keeps a copy.</param>
    /// <param name="forms">For each glyph in visual order, whether it is upright or turned a quarter turn, as many as <paramref name="glyphIds"/>; all must be <see cref="VerticalGlyphForm.Upright"/> when <paramref name="orientation"/> is horizontal; the run keeps a copy.</param>
    /// <param name="syntheticStyle">The synthetic bold width and oblique angle of the run; <see cref="Text.SyntheticStyle.None"/> for a face that is used as it is.</param>
    /// <returns>The glyph run.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/>, <paramref name="positions"/> or <paramref name="sourceText"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="positions"/>, <paramref name="clusters"/> or <paramref name="forms"/> does not have as many entries as
    /// <paramref name="glyphIds"/>, <paramref name="language"/> is not a well-formed BCP 47 tag, or a horizontal run has a glyph
    /// that is not <see cref="VerticalGlyphForm.Upright"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="emSize"/> is not finite or not greater than 0, <paramref name="origin"/> has a NaN or infinite component,
    /// <paramref name="orientation"/> or a form is not a defined value, <paramref name="bidiLevel"/> is outside 0 to
    /// <see cref="MaxBidiLevel"/>, a glyph ID is not less than <see cref="IFontFaceRef.GlyphCount"/>, a cluster range is negative or
    /// leaves <paramref name="sourceText"/>, or <paramref name="syntheticStyle"/> does not hold a finite bold width of at least 0 and
    /// a finite oblique angle strictly between -π/2 and π/2 (only a value that did not come from its constructor can fail this).
    /// </exception>
    public static GlyphRun Create(
        IFontFaceRef face,
        float emSize,
        ReadOnlySpan<uint> glyphIds,
        GlyphPositions positions,
        PointF origin,
        GlyphOrientation orientation,
        int bidiLevel,
        string? language,
        string sourceText,
        ReadOnlySpan<GlyphCluster> clusters,
        ReadOnlySpan<VerticalGlyphForm> forms,
        SyntheticStyle syntheticStyle)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(sourceText);
        if (!(float.IsFinite(emSize) && emSize > 0f))
        {
            throw new ArgumentOutOfRangeException(nameof(emSize), emSize, "The em size must be a finite number greater than 0.");
        }

        if (positions.Count != glyphIds.Length)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"There are {glyphIds.Length} glyph IDs but {positions.Count} positions; each glyph needs one advance and one offset."),
                nameof(positions));
        }

        if (clusters.Length != glyphIds.Length)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"There are {glyphIds.Length} glyph IDs but {clusters.Length} clusters; each glyph needs one cluster."),
                nameof(clusters));
        }

        if (forms.Length != glyphIds.Length)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"There are {glyphIds.Length} glyph IDs but {forms.Length} glyph forms; each glyph needs one form."),
                nameof(forms));
        }

        if (!origin.IsFinite)
        {
            throw new ArgumentOutOfRangeException(nameof(origin), origin, "The origin must have finite coordinates.");
        }

        // The constructor of SyntheticStyle validates both numbers; this guards a value that was not built through it.
        if (!(float.IsFinite(syntheticStyle.BoldWidth) && syntheticStyle.BoldWidth >= 0f))
        {
            throw new ArgumentOutOfRangeException(nameof(syntheticStyle), syntheticStyle, "The synthetic bold width must be a finite number of em units that is not negative.");
        }

        if (!(float.IsFinite(syntheticStyle.ObliqueAngle) && Math.Abs((double)syntheticStyle.ObliqueAngle) < Math.PI / 2d))
        {
            throw new ArgumentOutOfRangeException(nameof(syntheticStyle), syntheticStyle, "The synthetic oblique angle must be a finite number of radians strictly between -π/2 and π/2.");
        }

        if (!Enum.IsDefined(orientation))
        {
            throw new ArgumentOutOfRangeException(nameof(orientation), orientation, "The orientation must be a defined GlyphOrientation value.");
        }

        if (bidiLevel < 0 || bidiLevel > MaxBidiLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(bidiLevel), bidiLevel, "The bidi level must be in 0 to 125.");
        }

        if (language is not null && !LanguageTag.IsWellFormed(language))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"'{language}' is not a well-formed BCP 47 language tag; pass null when the language is unknown."),
                nameof(language));
        }

        long faceGlyphCount = face.GlyphCount;
        for (int i = 0; i < glyphIds.Length; i++)
        {
            if (glyphIds[i] >= faceGlyphCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(glyphIds),
                    glyphIds[i],
                    string.Create(CultureInfo.InvariantCulture, $"Glyph {i} has ID {glyphIds[i]}, but the face has {faceGlyphCount} glyphs."));
            }

            VerticalGlyphForm form = forms[i];
            if (!Enum.IsDefined(form))
            {
                throw new ArgumentOutOfRangeException(nameof(forms), form, string.Create(CultureInfo.InvariantCulture, $"The form of glyph {i} is not a defined VerticalGlyphForm value."));
            }

            if (form != VerticalGlyphForm.Upright && orientation == GlyphOrientation.Horizontal)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"Glyph {i} is {form}, but only the glyphs of a vertical run can be turned."),
                    nameof(forms));
            }

            GlyphCluster cluster = clusters[i];
            if (cluster.Start < 0 || cluster.Length < 0 || cluster.Start > sourceText.Length || cluster.Length > sourceText.Length - cluster.Start)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(clusters),
                    string.Create(CultureInfo.InvariantCulture, $"The cluster of glyph {i} (start {cluster.Start}, length {cluster.Length}) is not inside the source text of {sourceText.Length} UTF-16 code units."));
            }
        }

        // Adding +0 turns -0 into +0 and leaves every other value unchanged, so that equal origins have equal bit patterns.
        return new GlyphRun(
            face,
            emSize,
            glyphIds.ToArray(),
            positions,
            new PointF(origin.X + 0f, origin.Y + 0f),
            orientation,
            bidiLevel,
            language,
            sourceText,
            clusters.Length <= s_characters.Length && clusters.SequenceEqual(s_characters.AsSpan(0, clusters.Length)) ? s_characters : clusters.ToArray(),
            glyphIds.Length <= s_upright.Length && !forms.ContainsAnyExcept(VerticalGlyphForm.Upright) ? s_upright : forms.ToArray(),
            syntheticStyle);
    }

    /// <summary>Gets the glyph ID of a glyph.</summary>
    /// <param name="index">The zero-based index of the glyph in visual order.</param>
    /// <returns>The glyph ID in the font file of <see cref="Face"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="GlyphCount"/>.</exception>
    public uint GetGlyphId(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _glyphIds.Length);
        return _glyphIds[index];
    }

    /// <summary>Gets the range of the source text that a glyph stands for.</summary>
    /// <param name="index">The zero-based index of the glyph in visual order.</param>
    /// <returns>The UTF-16 range of <see cref="SourceText"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="GlyphCount"/>.</exception>
    public GlyphCluster GetCluster(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _glyphIds.Length);
        return _clusters[index];
    }

    /// <summary>Gets how a glyph stands in its column.</summary>
    /// <param name="index">The zero-based index of the glyph in visual order.</param>
    /// <returns>The form; always <see cref="VerticalGlyphForm.Upright"/> in a horizontal run.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="GlyphCount"/>.</exception>
    public VerticalGlyphForm GetGlyphForm(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _glyphIds.Length);
        return _forms[index];
    }

    /// <summary>
    /// Gets the page-space origin of a glyph: the point where its pen stands after the advances of the glyphs before it, moved by
    /// its own offset (FR-DLS-064).
    /// </summary>
    /// <param name="index">The zero-based index of the glyph in visual order.</param>
    /// <returns>
    /// For a horizontal run, <see cref="Origin"/> plus the advances of the preceding glyphs along +x plus the offset of the glyph;
    /// for a vertical run, <see cref="Origin"/> plus the advances of the preceding glyphs down +y plus the offset of the glyph,
    /// so that without offsets every glyph stays on the em-box center line <c>x = Origin.X</c>. The sum is accumulated in
    /// double precision from the first glyph on and rounded once, so <see cref="CopyGlyphOrigins"/> returns the same values.
    /// </returns>
    /// <remarks>The cost is proportional to <paramref name="index"/>; use <see cref="CopyGlyphOrigins"/> to get every origin of a run.</remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="GlyphCount"/>.</exception>
    public PointF GetGlyphOrigin(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _glyphIds.Length);
        ReadOnlySpan<float> advances = Positions.Advances;
        double pen = 0d;
        for (int i = 0; i < index; i++)
        {
            pen += advances[i];
        }

        return PlaceGlyph(pen, Positions.GetOffset(index));
    }

    /// <summary>Writes the page-space origin of every glyph, as <see cref="GetGlyphOrigin"/> defines it.</summary>
    /// <param name="destination">The span that receives one origin per glyph in visual order; it may be longer than <see cref="GlyphCount"/>, and the rest is not touched.</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <see cref="GlyphCount"/>.</exception>
    public void CopyGlyphOrigins(Span<PointF> destination)
    {
        if (destination.Length < _glyphIds.Length)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The destination has room for {destination.Length} origins but the run has {_glyphIds.Length} glyphs."),
                nameof(destination));
        }

        ReadOnlySpan<float> advances = Positions.Advances;
        ReadOnlySpan<PointF> offsets = Positions.Offsets;
        double pen = 0d;
        for (int i = 0; i < _glyphIds.Length; i++)
        {
            destination[i] = PlaceGlyph(pen, offsets[i]);
            pen += advances[i];
        }
    }

    /// <summary>
    /// Tells whether another run has an equal face identity, em size, glyph IDs, positions, origin, orientation, bidi level,
    /// language, source text, clusters, glyph forms and synthetic style.
    /// </summary>
    /// <param name="other">The run to compare with.</param>
    /// <returns><see langword="true"/> when <paramref name="other"/> is not <see langword="null"/> and every field is equal; strings compare ordinally.</returns>
    public bool Equals(GlyphRun? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return other is not null
            && EmSize == other.EmSize
            && Origin == other.Origin
            && Orientation == other.Orientation
            && BidiLevel == other.BidiLevel
            && string.Equals(Language, other.Language, StringComparison.Ordinal)
            && string.Equals(SourceText, other.SourceText, StringComparison.Ordinal)
            && _glyphIds.AsSpan().SequenceEqual(other._glyphIds)
            && Clusters.SequenceEqual(other.Clusters)
            && GlyphForms.SequenceEqual(other.GlyphForms)
            && SyntheticStyle.Equals(other.SyntheticStyle)
            && Positions.Equals(other.Positions)
            && Face.Identity.Equals(other.Face.Identity);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as GlyphRun);
    }

    /// <summary>Returns a hash code over every field, consistent with <see cref="Equals(GlyphRun)"/>.</summary>
    /// <returns>The hash code. Like every <see cref="HashCode"/> value it differs between processes.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(Face.Identity);
        hash.Add(EmSize);
        hash.Add(Origin);
        hash.Add((int)Orientation);
        hash.Add(BidiLevel);
        hash.Add(Language, StringComparer.Ordinal);
        hash.Add(SourceText, StringComparer.Ordinal);
        hash.Add(_glyphIds.Length);
        hash.AddBytes(MemoryMarshal.AsBytes(_glyphIds.AsSpan()));
        hash.AddBytes(MemoryMarshal.AsBytes(Clusters));
        hash.AddBytes(MemoryMarshal.AsBytes(GlyphForms));
        hash.Add(Positions);
        hash.Add(SyntheticStyle);
        return hash.ToHashCode();
    }

    /// <summary>Formats a summary of the run with the invariant culture, for diagnostics.</summary>
    /// <returns>
    /// For example <c>GlyphRun(3 glyphs, Calibri 400 Normal Normal #0 sha256:9f86d081, 12pt, Horizontal, level 0, en-US, 3 chars at (72, 100))</c>;
    /// a run with a synthetic style ends with it before the closing parenthesis, for example <c>, bold 0.04 oblique 0.2</c>.
    /// </returns>
    public override string ToString()
    {
        string language = Language ?? "und";
        string style = SyntheticStyle.IsNone ? string.Empty : string.Create(CultureInfo.InvariantCulture, $", {SyntheticStyle}");
        return string.Create(
            CultureInfo.InvariantCulture,
            $"GlyphRun({GlyphCount} glyphs, {Face.Identity}, {EmSize}pt, {Orientation}, level {BidiLevel}, {language}, {SourceText.Length} chars at ({Origin.X}, {Origin.Y}){style})");
    }

    // The origin of a glyph whose pen is "pen" points along the run from Origin: along +x when horizontal, down +y when vertical.
    private PointF PlaceGlyph(double pen, PointF offset)
    {
        return Orientation == GlyphOrientation.Vertical
            ? new PointF((float)(Origin.X + (double)offset.X), (float)(Origin.Y + pen + offset.Y))
            : new PointF((float)(Origin.X + pen + offset.X), (float)(Origin.Y + (double)offset.Y));
    }

    private static GlyphCluster[] CreateCharacters(int count)
    {
        var result = new GlyphCluster[count];
        for (int i = 0; i < count; i++)
        {
            result[i] = new GlyphCluster(i, 1);
        }

        return result;
    }
}
