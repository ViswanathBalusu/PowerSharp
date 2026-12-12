// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The OpenType shaping engine (chapter 12 sections 3.4, 4.5 and 6.10): turns one item of text, a run with one face, size, direction
/// and writing mode, into positioned glyphs.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Shape"/> runs the stages of chapter 12 section 6.10.1 in order (FR-LYT-141) on a buffer of glyph infos and positions in
/// logical order:
/// </para>
/// <list type="number">
/// <item><description>Normalize: each grapheme cluster is decomposed canonically and recomposed as far as the face maps the composites.</description></item>
/// <item><description>Map characters to glyphs with the <c>cmap</c>, variation sequences through its format 14 subtable.</description></item>
/// <item><description>Mirror: in a right-to-left item, mirrored characters take the glyph of their Bidi_Mirroring_Glyph unless the feature plan has the face's <c>rtlm</c>, which then gets them.</description></item>
/// <item><description>Script-shaper preprocessing, GSUB features and GPOS features: the <see cref="FeaturePlan"/> of the item chooses the language system of the font for the request's script and language and collects the lookups of each stage; the GSUB stages apply them (<see cref="GsubApplier"/>), then the GPOS stages (<see cref="GposApplier"/>).</description></item>
/// <item><description>Position: every glyph starts with its <c>hmtx</c> advance, or for vertical text its <c>vmtx</c> advance height downwards; GPOS adjusts them, the advances of marks become zero and attached glyphs take the offsets of the glyphs they attach to.</description></item>
/// <item><description>Finish: the clusters are made monotonic, and the glyphs are put in visual order.</description></item>
/// </list>
/// <para>
/// The result depends only on the text, the request and the font data (FR-LYT-153): no platform service, culture or system font is
/// consulted. The shaper is stateless and thread-safe.
/// </para>
/// </remarks>
public sealed class TextShaper
{
    private TextShaper()
    {
    }

    /// <summary>Gets the shared shaper.</summary>
    public static TextShaper Shared { get; } = new();

#pragma warning disable CA1822 // An instance member of the shared shaper (spec 12 section 3.4), so that options and caches can join it without an API change.
    /// <summary>Shapes an item of text (FR-LYT-140).</summary>
    /// <param name="context">The text around the item, usually the whole paragraph; clusters are UTF-16 indexes in it.</param>
    /// <param name="start">The UTF-16 index of the first code unit of the item in <paramref name="context"/>.</param>
    /// <param name="length">The number of UTF-16 code units of the item.</param>
    /// <param name="request">The face, size, direction and writing mode.</param>
    /// <returns>The glyphs of the item in visual order, with clusters, positions in font units and flags.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="start"/> or <paramref name="length"/> is negative or the item does not lie inside <paramref name="context"/>; or
    /// the em size of <paramref name="request"/> is not positive and finite; or its direction is not defined.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="request"/> has no face.</exception>
    public ShapedText Shape(ReadOnlySpan<char> context, int start, int length, in ShapingRequest request)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, context.Length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, context.Length - start);
        FontFace face = request.Face ?? throw new ArgumentException("The request has no font face.", nameof(request));
        if (!float.IsFinite(request.EmSize) || request.EmSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request), request.EmSize, "The em size must be positive and finite.");
        }

        if (!Enum.IsDefined(request.Direction))
        {
            throw new ArgumentOutOfRangeException(nameof(request), request.Direction, "The direction is not defined.");
        }

        var buffer = new ShapingBuffer(start, length, request.Direction, request.Vertical);
        if (length > 0)
        {
            // Stage 1. The buffer limit cannot be reached here: canonical decomposition at most quadruples the text.
            ReadOnlySpan<char> item = context.Slice(start, length);
            NormalizationStage.Run(buffer, face, item, start);

            // The features of the item (FR-LYT-144, FR-LYT-145); every glyph starts with the global mask.
            ScriptTag script = request.Script.IsUnspecified ? DetectScript(item) : request.Script;
            // The settings of the run (ligatures, small caps, kerning threshold: T12.04.06) are applied to the default plan.
            FeaturePlan plan = request.Features.CreatePlan(face, script, request.Language, request.Direction, request.Vertical, request.EmSize);

            // Stages 2 and 3.
            MappingStage.Map(buffer, face);
            foreach (ref GlyphInfo info in buffer.Info)
            {
                info.Mask = FeaturePlan.GlobalMask;
            }

            MappingStage.Mirror(buffer, face, plan.GetMask(FeatureTags.Rtlm));

            // Stage 5 (FR-LYT-142). A buffer that exceeds a shaping limit keeps the glyphs substitution had reached; reporting PS1220 and
            // the unshaped fallback are T12.04.07.
            GsubApplier.Substitute(buffer, face, plan);

            // Stage 6, before any positioning feature: the default advances.
            SetDefaultAdvances(buffer, face);

            // Stage 6, GPOS features (FR-LYT-143); attachments are resolved once every advance is final.
            GposApplier.Position(buffer, face, plan).Finish();

            // Stage 7.
            buffer.MakeClustersMonotonic();
        }

        return buffer.ToShapedText(face);
    }
#pragma warning restore CA1822

    /// <summary>Gets the script of the first character of a text whose Script is not Common, Inherited or Unknown; Common when there is none.</summary>
    /// <param name="text">The text of the item.</param>
    /// <returns>The script.</returns>
    internal static ScriptTag DetectScript(ReadOnlySpan<char> text)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            UcdScript script = UnicodeData.GetScript(rune.Value);
            if (script is not (UcdScript.Common or UcdScript.Inherited or UcdScript.Unknown))
            {
                return ScriptTag.FromScript((UnicodeScript)(byte)script);
            }
        }

        return ScriptTag.FromScript(UnicodeScript.Common);
    }

    private static void SetDefaultAdvances(ShapingBuffer buffer, FontFace face)
    {
        Span<GlyphInfo> infos = buffer.Info;
        Span<GlyphPosition> positions = buffer.Positions;
        bool vertical = buffer.IsVertical;
        for (int i = 0; i < infos.Length; i++)
        {
            int advance = face.GetAdvance(infos[i].GlyphId, vertical);
            positions[i] = vertical ? new GlyphPosition(0, -advance, 0, 0) : new GlyphPosition(advance, 0, 0, 0);
        }
    }
}
