// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paths;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Content;

// Fills and strokes painted with a tiling pattern (T27.07.02, spec 27 FR-PDF-130, SR-PDF-045; ISO 32000-2 section 8.7.3 and
// section 8.6.6.2): the Pattern color space with cs or CS, the pattern name with scn or SCN, and then the path. The color space is not
// among the parameters that the tracker follows, so each operation sits in a q and Q of its own: the color that was in effect before it
// is in effect after it again, and the next rg or RG is never left out as redundant.
internal sealed partial class PdfContentWriter
{
    /// <summary>
    /// Fills a path with a tiling pattern: <c>q /Pattern cs /Pn scn path f Q</c>. The fill opacity in effect is set back to 1 inside the
    /// <c>q</c> when the writer applies opacities, because a pattern paint has no alpha of its own. An empty path draws nothing.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="fillRule">The fill rule.</param>
    /// <param name="pattern">The resource name of the pattern, such as <c>P1</c>, which the caller listed in the resources.</param>
    /// <returns><see langword="false"/>, with nothing written, when the <c>q</c> would exceed the depth limit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="pattern"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="pattern"/> is not a valid PDF name.</exception>
    public bool TryFillPathWithPattern(Path path, FillRule fillRule, string pattern)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(pattern);
        Span<byte> name = stackalloc byte[PdfName.MaxLength];
        name = name[..PdfName.Encode(pattern, name)];
        if (path.IsEmpty)
        {
            return true;
        }

        if (!TrySaveState())
        {
            return false;
        }

        EnsureOpaque(stroke: false);
        SelectPattern(name, stroke: false);
        PathWriter.Write(this, path, forStroke: false);
        EmitOperator(fillRule == FillRule.EvenOdd ? "f*"u8 : "f"u8);
        RestoreState();
        return true;
    }

    /// <summary>
    /// Strokes a path with a tiling pattern: <c>q stroke state /Pattern CS /Pn SCN path S Q</c>; a stroke that has to be drawn as its
    /// outline (<see cref="NeedsOutline"/>) is filled with the pattern instead. An empty path draws nothing.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="style">The stroke style.</param>
    /// <param name="pattern">The resource name of the pattern, such as <c>P1</c>, which the caller listed in the resources.</param>
    /// <returns><see langword="false"/>, with nothing written, when the <c>q</c> would exceed the depth limit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/>, <paramref name="style"/> or <paramref name="pattern"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="pattern"/> is not a valid PDF name.</exception>
    public bool TryStrokePathWithPattern(Path path, StrokeStyle style, string pattern)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(pattern);
        Span<byte> name = stackalloc byte[PdfName.MaxLength];
        name = name[..PdfName.Encode(pattern, name)];
        if (path.IsEmpty)
        {
            return true;
        }

        if (NeedsOutline(path, style) && TryCreateStrokeOutline(path, style, out Path outline))
        {
            return TryFillPathWithPattern(outline, FillRule.NonZero, pattern);
        }

        if (!TrySaveState())
        {
            return false;
        }

        SetStrokeStyle(style);
        EnsureOpaque(stroke: true);
        SelectPattern(name, stroke: true);
        PathWriter.Write(this, path, forStroke: true);
        EmitOperator("S"u8);
        RestoreState();
        return true;
    }

    private void SelectPattern(ReadOnlySpan<byte> name, bool stroke)
    {
        EmitName("Pattern"u8);
        EmitOperator(stroke ? "CS"u8 : "cs"u8);
        EmitName(name);
        EmitOperator(stroke ? "SCN"u8 : "scn"u8);
    }

    // The opacity in effect stays in effect for the pattern, so it is set to 1 first when it is not known to be 1; without an opacity
    // source every alpha is ignored and there is nothing to reset.
    private void EnsureOpaque(bool stroke)
    {
        OpacityStateBinding? states = _settings.OpacityStates;
        long opaque = GraphicsStateTracker.OpaqueAlphaUnits;
        if (states is null || !(stroke ? _tracker.NeedsStrokeAlpha(opaque) : _tracker.NeedsFillAlpha(opaque)))
        {
            return;
        }

        string state = stroke ? states.GetName(opaque, null) : states.GetName(null, opaque);
        Span<byte> utf8 = stackalloc byte[PdfName.MaxLength];
        EmitName(utf8[..PdfName.Encode(state, utf8)]);
        EmitOperator("gs"u8);
        _tracker.SetOpacityState(state, stroke ? opaque : null, stroke ? null : opaque);
    }
}
