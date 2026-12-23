// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts.Cid;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>
/// A Type 3 font (ISO 32000-2 section 9.6.4, T31.12.06, FR-IMP-191): its glyphs are content streams, which the content interpreter runs under
/// <see cref="FontMatrix"/>. Its face has no outlines.
/// </summary>
internal sealed class Type3Font : PdfFont
{
    private readonly PdfObjectStore _store;
    private readonly PdfDictionary? _procedures;
    private readonly SimpleEncoding _encoding;
    private readonly FontMetrics _metrics;
    private readonly UnicodeMapper _mapper;

    /// <summary>Initializes a new instance of the <see cref="Type3Font"/> class.</summary>
    /// <param name="store">The objects of the file.</param>
    /// <param name="font">The font dictionary.</param>
    /// <param name="descriptor">The font descriptor.</param>
    /// <param name="encoding">The glyph names of the codes.</param>
    /// <param name="toUnicode">The ToUnicode CMap.</param>
    public Type3Font(PdfObjectStore store, PdfDictionary font, FontDescriptor descriptor, SimpleEncoding encoding, CMap? toUnicode)
        : base(descriptor, PdfFontFace.Blank, null, store.Guard)
    {
        _store = store;
        _encoding = encoding;
        _mapper = new UnicodeMapper(toUnicode, null, null);
        _procedures = store.Resolve(font.Get("CharProcs"u8)).AsDictionary();
        FontMatrix = PdfMatrix.Read(font.Get("FontMatrix"u8), store.Resolve) is { } matrix ? matrix : new PdfMatrix(0.001, 0, 0, 0.001, 0, 0);
        Resources = store.Resolve(font.Get("Resources"u8)).AsDictionary();
        _metrics = FontMetrics.Read(store, font, descriptor, PdfFontFace.Blank, FontMatrix.A);
    }

    /// <summary>Gets the matrix from glyph space to text space.</summary>
    public PdfMatrix FontMatrix { get; }

    /// <summary>Gets the resources of the glyphs, or <see langword="null"/> when they use those of the page.</summary>
    public PdfDictionary? Resources { get; }

    /// <summary>Finds the content stream of a glyph.</summary>
    /// <param name="code">The code.</param>
    /// <param name="procedure">The stream.</param>
    /// <returns><see langword="false"/> when the font has no glyph for the code; nothing is drawn then.</returns>
    public bool TryGetProcedure(in PdfCode code, [NotNullWhen(true)] out PdfStream? procedure)
    {
        procedure = _encoding[(int)(code.Value & 0xFF)] is { } name && _procedures is not null
            ? _store.Resolve(_procedures.Get(System.Text.Encoding.UTF8.GetBytes(name))).AsStream()
            : null;
        return procedure is not null;
    }

    /// <summary>Interprets the content stream of a glyph.</summary>
    /// <param name="code">The code.</param>
    /// <param name="interpreter">The interpreter of the page.</param>
    /// <param name="nesting">The glyphs that are being drawn.</param>
    /// <param name="state">The graphics state of the text, whose matrix leads from text space to the space of the page. It is not changed.</param>
    /// <param name="pageResources">The resources of the page, for a font without its own.</param>
    /// <returns>What the glyph paints, or <see langword="null"/> when there is no such glyph or it must not be drawn inside of itself (PS3119).</returns>
    /// <remarks>
    /// Before <c>d1</c>, both paints are those of the text. After it the glyph has one color, that of areas, so its lines take the fill of the text too.
    /// </remarks>
    public PageContent? Interpret(in PdfCode code, ContentInterpreter interpreter, Type3Nesting nesting, GraphicsState state, PdfDictionary pageResources)
    {
        ArgumentNullException.ThrowIfNull(interpreter);
        ArgumentNullException.ThrowIfNull(nesting);
        ArgumentNullException.ThrowIfNull(state);
        if (!TryGetProcedure(code, out PdfStream? procedure) || !nesting.TryEnter(procedure))
        {
            return null;
        }

        try
        {
            GraphicsState start = state.Clone();
            start.Matrix = FontMatrix * state.Matrix;
            return interpreter.InterpretNested(procedure, Resources ?? pageResources, start);
        }
        finally
        {
            nesting.Leave(procedure);
        }
    }

    /// <inheritdoc/>
    protected override PdfGlyph Map(in PdfCode code)
    {
        int value = (int)(code.Value & 0xFF);
        string? text = _mapper.MapSimple(value, _encoding[value], 0);
        return new PdfGlyph(0, _metrics.GetWidth(value, 0), text ?? UnknownText, text is not null);
    }
}

/// <summary>
/// Keeps the glyphs of Type 3 fonts from drawing themselves (FR-IMP-191, FR-IMP-503): a glyph procedure that is already being drawn is not entered again, and
/// not more than <see cref="PdfImportLimits.MaxType3Depth"/> are nested (PS3119).
/// </summary>
/// <param name="guard">Receives PS3119.</param>
/// <param name="limits">The limits.</param>
internal sealed class Type3Nesting(LimitGuard guard, PdfImportLimits limits)
{
    // The references of streams: the object store may read a stream again. A stream without one is an object of its own.
    private readonly HashSet<object> _open = [];

    /// <summary>Enters a glyph procedure.</summary>
    /// <param name="procedure">The procedure.</param>
    /// <returns><see langword="false"/> when it must not be drawn; <see cref="Leave"/> is not called then.</returns>
    public bool TryEnter(PdfStream procedure)
    {
        ArgumentNullException.ThrowIfNull(procedure);
        if (_open.Contains(Key(procedure)))
        {
            guard.Aggregator?.Report(Diagnostics.DiagnosticDescriptors.PdfLimitReached);
            return false;
        }

        return guard.Check(limits[PdfLimitKind.MaxType3Depth], _open.Count + 1) == LimitDecision.WithinLimit && _open.Add(Key(procedure));
    }

    /// <summary>Leaves a glyph procedure.</summary>
    /// <param name="procedure">The procedure.</param>
    public void Leave(PdfStream procedure)
    {
        ArgumentNullException.ThrowIfNull(procedure);
        _open.Remove(Key(procedure));
    }

    private static object Key(PdfStream procedure)
    {
        return procedure.Reference is { } reference ? reference : procedure;
    }
}
