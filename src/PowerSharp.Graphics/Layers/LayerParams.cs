// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Layers;

/// <summary>
/// The parameters of an offscreen group, the payload of a <see cref="Commands.Opcode.PushLayer"/> command (spec 03 section 4.5,
/// FR-DLS-040): opacity, blend mode, isolation, clip, soft mask, effect stack and a bounds hint.
/// </summary>
/// <remarks>
/// <para>
/// The constructor validates its arguments, and there is no way to change a value afterwards. <c>default(LayerParams)</c>
/// is a fully transparent <see cref="BlendMode.Normal"/> layer (opacity 0); use <see cref="Default"/> or the constructor for
/// the plain layer of opacity 1.
/// </para>
/// <para>
/// The layer result is blended with <see cref="Blend"/> and then composited with <see cref="Composite"/> (FR-DLS-047), the
/// default being <see cref="CompositeOperator.SourceOver"/>. The compositing operator comes last in the constructor so that
/// existing positional calls keep their meaning.
/// </para>
/// </remarks>
public readonly record struct LayerParams
{
    /// <summary>Creates layer parameters.</summary>
    /// <param name="opacity">The opacity of the group result in [0, 1].</param>
    /// <param name="blend">The blend mode that combines the group result with its backdrop.</param>
    /// <param name="isolated">Whether the group is composited as a unit against a transparent backdrop (isolated) or sees the page backdrop.</param>
    /// <param name="clipPathId">The path of a clip applied around the group (not inside it), or <see langword="null"/> for none.</param>
    /// <param name="mask">The soft mask that multiplies the group result, or <see langword="null"/> for none.</param>
    /// <param name="effects">The ordered image-space effects, or <see langword="null"/> for none.</param>
    /// <param name="bounds">A conservative bounds hint of the group content in page space, or <see langword="null"/> when unknown.</param>
    /// <param name="composite">The operator that composites the blended group result with its backdrop (FR-DLS-047).</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="opacity"/> is NaN or outside [0, 1]; <paramref name="blend"/> or <paramref name="composite"/> is not defined; <paramref name="clipPathId"/>
    /// has a negative index; <paramref name="bounds"/> has a NaN or infinite component or a negative size.
    /// </exception>
    public LayerParams(
        float opacity,
        BlendMode blend = BlendMode.Normal,
        bool isolated = false,
        PathId? clipPathId = null,
        SoftMask? mask = null,
        EffectStack? effects = null,
        RectangleF? bounds = null,
        CompositeOperator composite = CompositeOperator.SourceOver)
    {
        if (!(opacity >= 0f && opacity <= 1f))
        {
            throw new ArgumentOutOfRangeException(nameof(opacity), opacity, "The opacity must be a number in [0, 1].");
        }

        if ((uint)blend > (uint)BlendMode.Luminosity)
        {
            throw new ArgumentOutOfRangeException(nameof(blend), blend, "The blend mode is not defined.");
        }

        if ((uint)composite > (uint)CompositeOperator.PlusLighter)
        {
            throw new ArgumentOutOfRangeException(nameof(composite), composite, "The composite operator is not defined.");
        }

        if (clipPathId is { Index: < 0 })
        {
            throw new ArgumentOutOfRangeException(nameof(clipPathId), clipPathId, "The clip path index must not be negative.");
        }

        if (bounds is { } rect && (!rect.IsFinite || rect.Width < 0f || rect.Height < 0f))
        {
            throw new ArgumentOutOfRangeException(nameof(bounds), bounds, "The bounds hint must be finite and have a non-negative size.");
        }

        Opacity = opacity;
        Blend = blend;
        Isolated = isolated;
        ClipPathId = clipPathId;
        Mask = mask;
        Effects = effects;
        Bounds = bounds;
        Composite = composite;
    }

    /// <summary>Gets the plain layer: opacity 1, <see cref="BlendMode.Normal"/>, <see cref="CompositeOperator.SourceOver"/>, not isolated, without clip, mask, effects or bounds hint.</summary>
    public static LayerParams Default { get; } = new LayerParams(1f);

    /// <summary>Gets the opacity of the group result, in [0, 1].</summary>
    public float Opacity { get; }

    /// <summary>Gets the blend mode that combines the group result with its backdrop.</summary>
    public BlendMode Blend { get; }

    /// <summary>Gets a value that tells whether the group is composited as a unit against a transparent backdrop.</summary>
    public bool Isolated { get; }

    /// <summary>Gets the path of the clip applied around the group, or <see langword="null"/> for none.</summary>
    /// <remarks>An index into the path table of the display list's resources, typed as in <see cref="Commands.PushClipView.Path"/> (IR-DLS-003).</remarks>
    public PathId? ClipPathId { get; }

    /// <summary>Gets the soft mask that multiplies the group result, or <see langword="null"/> for none.</summary>
    public SoftMask? Mask { get; }

    /// <summary>Gets the ordered image-space effects, or <see langword="null"/> for none.</summary>
    public EffectStack? Effects { get; }

    /// <summary>Gets the conservative bounds hint of the group content in page space, or <see langword="null"/> when unknown.</summary>
    public RectangleF? Bounds { get; }

    /// <summary>Gets the operator that composites the blended group result with its backdrop (FR-DLS-047); <see cref="CompositeOperator.SourceOver"/> by default.</summary>
    public CompositeOperator Composite { get; }

    /// <summary>
    /// Gets a value that tells whether the layer has no visible effect of its own, so that a backend may draw its content
    /// directly (FR-DLS-045): opacity 1, <see cref="BlendMode.Normal"/>, <see cref="CompositeOperator.SourceOver"/>, no mask, no clip and no effects.
    /// </summary>
    /// <remarks>
    /// An empty effect stack counts as no effects. <see cref="Isolated"/> and <see cref="Bounds"/> are not considered, as the specification defines.
    /// An operator other than source-over changes the backdrop where the content does not reach, so such a layer is never pass-through.
    /// </remarks>
    public bool IsPassThrough =>
        Opacity == 1f
        && Blend == BlendMode.Normal
        && Composite == CompositeOperator.SourceOver
        && Mask is null
        && ClipPathId is null
        && (Effects is null || Effects.IsEmpty);

    /// <summary>Deconstructs the parameters into their fields. <see cref="Composite"/> is not part of the deconstruction, which keeps its seven values; read the property.</summary>
    /// <param name="opacity">Receives <see cref="Opacity"/>.</param>
    /// <param name="blend">Receives <see cref="Blend"/>.</param>
    /// <param name="isolated">Receives <see cref="Isolated"/>.</param>
    /// <param name="clipPathId">Receives <see cref="ClipPathId"/>.</param>
    /// <param name="mask">Receives <see cref="Mask"/>.</param>
    /// <param name="effects">Receives <see cref="Effects"/>.</param>
    /// <param name="bounds">Receives <see cref="Bounds"/>.</param>
    public void Deconstruct(
        out float opacity,
        out BlendMode blend,
        out bool isolated,
        out PathId? clipPathId,
        out SoftMask? mask,
        out EffectStack? effects,
        out RectangleF? bounds)
    {
        opacity = Opacity;
        blend = Blend;
        isolated = Isolated;
        clipPathId = ClipPathId;
        mask = Mask;
        effects = Effects;
        bounds = Bounds;
    }

    /// <summary>Formats the parameters with the invariant culture.</summary>
    /// <returns>For example <c>PushLayer opacity 0.5 Multiply composite Xor isolated clip 2 mask SoftMask Alpha sub 1 effects 1 bounds (0 0 10 10)</c>.</returns>
    public override string ToString()
    {
        string text = string.Create(CultureInfo.InvariantCulture, $"PushLayer opacity {Opacity:R} {Blend}");
        if (Composite != CompositeOperator.SourceOver)
        {
            text += " composite " + Composite;
        }

        if (Isolated)
        {
            text += " isolated";
        }

        if (ClipPathId is { } clip)
        {
            text += string.Create(CultureInfo.InvariantCulture, $" clip {clip.Index}");
        }

        if (Mask is { } mask)
        {
            text += " mask " + mask;
        }

        if (Effects is { IsEmpty: false } effects)
        {
            text += string.Create(CultureInfo.InvariantCulture, $" effects {effects.Count}");
        }

        if (Bounds is { } rect)
        {
            text += string.Create(CultureInfo.InvariantCulture, $" bounds ({rect.X:R} {rect.Y:R} {rect.Width:R} {rect.Height:R})");
        }

        return text;
    }
}
