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
/// <item><description>Mirror: in a right-to-left item, mirrored characters take the glyph of their Bidi_Mirroring_Glyph; those without one the face maps are left to the face's <c>rtlm</c>.</description></item>
/// <item><description>Script-shaper preprocessing, GSUB features and GPOS features: the <see cref="FeaturePlan"/> of the item chooses the language system of the font for the request's script and language and collects the lookups of each stage; the GSUB stages apply them (<see cref="GsubApplier"/>), then the GPOS stages (<see cref="GposApplier"/>).</description></item>
/// <item><description>Position: every glyph starts with its <c>hmtx</c> advance, or for vertical text its <c>vmtx</c> advance height downwards; GPOS adjusts them; when GPOS has no <c>kern</c> feature for the item, the legacy <c>kern</c> table does (<see cref="LegacyKern"/>); default-ignorable characters get zero advances, the advances of marks become zero (<see cref="MarkAdvances"/> has the scripts whose marks keep theirs) and attached glyphs take the offsets of the glyphs they attach to; marks GPOS left unpositioned are placed by their combining class (<see cref="FallbackMarkPositioning"/>).</description></item>
/// <item><description>Finish: default-ignorable characters become invisible glyphs (<see cref="DefaultIgnorables"/>), the clusters are made monotonic, the safe-to-break flags are set per cluster (<see cref="SafeToBreak"/>), and the glyphs are put in visual order.</description></item>
/// </list>
/// <para>
/// When substitution or positioning passes a shaping limit (<c>Shaping.MaxOperationsFactor</c>, <c>Shaping.MaxBufferFactor</c>), the
/// shaper reports PS1220 to the reporter of the face's load and shapes the item again without layout features (<see cref="ShapingLimits"/>,
/// FR-LYT-153). A substitution that produced a glyph ID the face does not have gives <c>.notdef</c> and PS1202.
/// </para>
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

        var buffer = new ShapingBuffer(start, length, request.Direction, request.Vertical) { Coordinates = request.Coordinates };
        if (length > 0)
        {
            // Stage 1. The buffer limit cannot be reached here: canonical decomposition at most quadruples the text.
            ReadOnlySpan<char> item = context.Slice(start, length);
            NormalizationStage.Run(buffer, face, item, start);

            // The features of the item (FR-LYT-144, FR-LYT-145); every glyph starts with the global mask.
            ScriptTag script = request.Script.IsUnspecified ? DetectScript(item) : request.Script;
            var shaper = ScriptShaper.For(script);
            shaper.AfterNormalization(buffer, face);
            // The settings of the run (ligatures, small caps, kerning threshold: T12.04.06) are applied to the default plan.
            FeaturePlan plan = request.Features.CreatePlan(face, script, request.Language, request.Direction, request.Vertical, request.EmSize, shaper.AddFeatures, request.Coordinates);

            // Stages 2 and 3.
            MappingStage.Map(buffer, face);
            foreach (ref GlyphInfo info in buffer.Info)
            {
                info.Mask = FeaturePlan.GlobalMask;
            }

            MappingStage.Mirror(buffer, face, plan.GetMask(FeatureTags.Rtlm));

            // Stage 4: the masks of the script shaper's features; a shaper may look at the text around the item (Arabic joining).
            shaper.SetupMasks(buffer, face, plan, context);

            // Stage 5 (FR-LYT-142). A buffer that passes a shaping limit is shaped again without layout features (FR-LYT-153).
            GsubApplier.Substitute(buffer, face, plan);
            if (buffer.LimitExceeded)
            {
                return ShapeUnshaped(buffer, face, item, start, length, request, shaper);
            }

            // Stage 6, before any positioning feature: the default advances, of glyphs the face has.
            ShapingLimits.RepairGlyphIds(buffer, face);
            SetDefaultAdvances(buffer, face);
            if (shaper.MarkAdvances == MarkAdvances.ZeroBeforePositioning)
            {
                GposApplier.ZeroMarkAdvances(buffer);
            }

            // Stage 6, GPOS features (FR-LYT-143), then the legacy kern table where GPOS has no kern (FR-LYT-146).
            var positioning = GposApplier.Position(buffer, face, plan, buffer.Coordinates.Normalized);
            if (buffer.LimitExceeded)
            {
                return ShapeUnshaped(buffer, face, item, start, length, request, shaper);
            }

            if (LegacyKern.Applies(face, plan, request))
            {
                LegacyKern.Apply(buffer, face.Kern!);
            }

            // Attachments are resolved once every advance is final; then the marks GPOS left alone are placed (FR-LYT-147).
            DefaultIgnorables.ZeroAdvances(buffer);
            if (shaper.MarkAdvances == MarkAdvances.ZeroAfterPositioning)
            {
                GposApplier.ZeroMarkAdvances(buffer);
            }

            positioning.Finish();
            FallbackMarkPositioning.Position(buffer, face, positioning);
            EmojiShaping.PositionKeycaps(buffer, face, item, start);

            // Stage 7.
            DefaultIgnorables.Hide(buffer, face);
            buffer.MakeClustersMonotonic();
            SafeToBreak.Finish(buffer);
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

    /// <summary>Shapes an item that passed a shaping limit again without layout features, after reporting PS1220 (FR-LYT-153).</summary>
    private static ShapedText ShapeUnshaped(ShapingBuffer exceeded, FontFace face, ReadOnlySpan<char> item, int start, int length, in ShapingRequest request, ScriptShaper shaper)
    {
        ShapingLimits.Report(face, exceeded);
        var buffer = new ShapingBuffer(start, length, request.Direction, request.Vertical) { Coordinates = request.Coordinates };
        NormalizationStage.Run(buffer, face, item, start);
        shaper.AfterNormalization(buffer, face);
        MappingStage.Map(buffer, face);
        foreach (ref GlyphInfo info in buffer.Info)
        {
            info.Mask = FeaturePlan.GlobalMask;
        }

        MappingStage.Mirror(buffer, face, 0);
        GsubApplier.SetGlyphClasses(buffer, face.Gdef);
        ShapingLimits.RepairGlyphIds(buffer, face);
        SetDefaultAdvances(buffer, face);
        var positioning = new GposApplier(buffer, null, face.Gdef);
        DefaultIgnorables.ZeroAdvances(buffer);
        if (shaper.MarkAdvances != MarkAdvances.Keep)
        {
            GposApplier.ZeroMarkAdvances(buffer);
        }

        positioning.Finish();
        FallbackMarkPositioning.Position(buffer, face, positioning);
        EmojiShaping.PositionKeycaps(buffer, face, item, start);
        DefaultIgnorables.Hide(buffer, face);
        buffer.MakeClustersMonotonic();
        SafeToBreak.MarkAll(buffer);
        return buffer.ToShapedText(face);
    }

    private static void SetDefaultAdvances(ShapingBuffer buffer, FontFace face)
    {
        Span<GlyphInfo> infos = buffer.Info;
        Span<GlyphPosition> positions = buffer.Positions;
        bool vertical = buffer.IsVertical;
        for (int i = 0; i < infos.Length; i++)
        {
            int advance = face.GetAdvance(infos[i].GlyphId, vertical, buffer.Coordinates);
            positions[i] = vertical ? new GlyphPosition(0, -advance, 0, 0) : new GlyphPosition(advance, 0, 0, 0);
        }
    }
}
