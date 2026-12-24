// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>What the page emitter does with one layer (spec 29 FR-SVG-040, FR-SVG-041, SR-SVG-003).</summary>
internal enum SvgLayerTreatment
{
    /// <summary>The layer changes nothing but the clip around it: its content is written in place, without a group.</summary>
    Inline,

    /// <summary>The content is a <c>&lt;g&gt;</c> with the opacity, the blend mode and the isolation of the layer.</summary>
    Group,

    /// <summary>Nothing of the layer is visible (its opacity is written as 0), so nothing is written.</summary>
    Invisible,

    /// <summary>The layer isolates content that SVG cannot composite: it is a raster island (FR-SVG-047).</summary>
    Island,
}

/// <summary>What the scan of a command stream knows about one <c>PushLayer</c> (the commands between it and its <c>PopLayer</c>).</summary>
/// <param name="End">The index of the <c>PopLayer</c> that closes the layer.</param>
/// <param name="Paints">Whether the content has a command that paints (a fill, a stroke, an image, a glyph run or a sub-list), directly or in a layer inside.</param>
/// <param name="ContainsBlend">Whether the content has a layer with a blend mode other than Normal that paints, directly or in a sub-list that it draws.</param>
/// <param name="ContainsComposite">The same for composite operators other than source-over.</param>
/// <param name="ExposesComposite">Whether such an operator, of the layer or of one inside that no layer inside isolates, acts on what lies under the layer.</param>
internal readonly record struct SvgLayerExtent(int End, bool Paints, bool ContainsBlend, bool ContainsComposite = false, bool ExposesComposite = false);

/// <summary>
/// Writes the layers of a display list (spec 29 FR-SVG-040, FR-SVG-041, SR-SVG-003, SR-SVG-013): <see cref="Classify"/> decides how a layer is written and
/// <see cref="StartGroup"/> writes <c>&lt;g opacity="…" style="mix-blend-mode:…; isolation:isolate"&gt;</c>, which the page emitter ends when the layer closes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which layers are groups.</b> A layer whose opacity is written as <c>1</c> (three fractional digits, as for <c>fill-opacity</c>), with the Normal blend mode and without
/// a soft mask or effects does nothing of its own and is written in place, so is a layer without painting commands. The exception is an isolated layer under
/// <see cref="SvgProfile.Svg2"/> whose content has a blend: isolation then changes the result, so the layer keeps a group with <c>isolation:isolate</c>. Every other layer is one
/// <c>&lt;g&gt;</c>: <c>opacity</c> when it is not 1, and under Svg2 a <c>style</c> with <c>mix-blend-mode</c> when the blend mode is not Normal and <c>isolation:isolate</c> when the
/// layer is isolated, in that order (FR-SVG-041), then <c>mask="url(#mkN)"</c> when the layer has a soft mask (SR-SVG-003, <see cref="SvgMaskWriter"/>). A layer that is written as opacity 0
/// draws nothing and is not written, nor is its content.
/// </para>
/// <para>
/// <b>Raster islands.</b> SVG 1.1 has no <c>mix-blend-mode</c>, and no profile has composite operators (FR-DLS-079). An isolated layer that holds such a layer is an island: its backdrop is inside it. A blend
/// under Svg11 that nothing isolates is an island with the backdrop of the page (FR-SVG-041, FR-RAS-261), which the emitter asks <see cref="NeedsBackdrop"/> for before <see cref="Classify"/>. A picture
/// over the page cannot take away what lies under it, so a composite operator that nothing isolates makes the page up to it one picture (<see cref="SvgPageReplacement"/>). A sub-list with a blend or an
/// operator that no layer of it isolates, drawn where the page is not its backdrop (a tile, a mask), is a picture as a whole. Effects are routed by <see cref="Effects.SvgEffectRouter"/>.
/// </para>
/// <para>
/// <b>What SVG cannot say.</b> A group with <c>opacity</c> below 1 or a <c>mix-blend-mode</c> forms a stacking context and is therefore isolated, whatever the isolation flag of the layer says:
/// a layer that is not isolated, has such a group and holds a blend of its own sees an empty backdrop in a browser where PDF and the raster backend show it the page; so does a group with
/// a <c>mask</c>. The clip of the
/// layer (<see cref="LayerParams.ClipPathId"/>) is not written here: it wraps the group, and the emitter writes it with the clip groups. <see cref="LayerParams.Bounds"/> is a hint
/// for islands and filter regions and is not used by a plain group.
/// </para>
/// <para>
/// <b>Scanning.</b> <see cref="Scan"/> finds the end of every layer of a command stream in one pass, together with the facts <see cref="Classify"/> needs; sub-lists are looked at once
/// each, however often they are drawn. An instance belongs to one page emitter and is not thread-safe.
/// </para>
/// </remarks>
internal sealed class SvgLayerWriter
{
    /// <summary>The name of the attribute of the opacity of a layer.</summary>
    public const string OpacityAttribute = "opacity";

    /// <summary>The name of the attribute that holds the blend mode and the isolation of a layer under Svg2.</summary>
    public const string StyleAttribute = "style";

    // The same quantum as the alpha of a color: 1/1000, finer than the 8 bits of a pixel.
    private const int OpacityDecimals = 3;

    private const int MaxSubListDepth = SvgPageEmitter.MaxSubListDepth;

    private readonly SvgProfile _profile;
    private readonly Dictionary<SubListId, Compositing> _subListBlends = [];
    private DisplayList? _blendsPage;

    /// <summary>Creates a layer writer.</summary>
    /// <param name="profile">The profile of the document, which decides whether blend modes and isolation can be written.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="profile"/> is not defined.</exception>
    public SvgLayerWriter(SvgProfile profile)
    {
        if (profile is not (SvgProfile.Svg11 or SvgProfile.Svg2))
        {
            throw new ArgumentOutOfRangeException(nameof(profile), profile, "The profile is Svg11 or Svg2.");
        }

        _profile = profile;
    }

    /// <summary>Formats the opacity of a layer as the value of the <c>opacity</c> attribute (FR-SVG-040).</summary>
    /// <param name="opacity">The opacity, in [0, 1].</param>
    /// <returns>The opacity with at most three fractional digits and no trailing zeros: <c>1</c> for an opaque layer, <c>0</c> for one that draws nothing.</returns>
    public static string FormatOpacity(float opacity)
    {
        return opacity > 0f ? SvgNumberFormat.Format(Math.Min(opacity, 1f), OpacityDecimals) : "0";
    }

    /// <summary>Gets the CSS keyword of a blend mode (SR-SVG-013).</summary>
    /// <param name="blend">The blend mode.</param>
    /// <returns>The value of <c>mix-blend-mode</c>: <c>normal</c>, <c>multiply</c>, …, <c>luminosity</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="blend"/> is not defined.</exception>
    public static string BlendKeyword(BlendMode blend)
    {
        return blend switch
        {
            BlendMode.Normal => "normal",
            BlendMode.Multiply => "multiply",
            BlendMode.Screen => "screen",
            BlendMode.Overlay => "overlay",
            BlendMode.Darken => "darken",
            BlendMode.Lighten => "lighten",
            BlendMode.ColorDodge => "color-dodge",
            BlendMode.ColorBurn => "color-burn",
            BlendMode.HardLight => "hard-light",
            BlendMode.SoftLight => "soft-light",
            BlendMode.Difference => "difference",
            BlendMode.Exclusion => "exclusion",
            BlendMode.Hue => "hue",
            BlendMode.Saturation => "saturation",
            BlendMode.Color => "color",
            BlendMode.Luminosity => "luminosity",
            _ => throw new ArgumentOutOfRangeException(nameof(blend), blend, "The blend mode is not defined."),
        };
    }

    /// <summary>Finds the end of every layer in a command stream and what its content holds.</summary>
    /// <param name="page">The page that holds the sub-lists the commands draw.</param>
    /// <param name="commands">The commands of the page or of one sub-list.</param>
    /// <param name="payloads">The payloads of the commands.</param>
    /// <param name="ct">Checked before every command.</param>
    /// <returns>The extent of each layer, by the index of its <c>PushLayer</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A <c>PushLayer</c> is never closed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public Dictionary<int, SvgLayerExtent> Scan(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!ReferenceEquals(_blendsPage, page))
        {
            _subListBlends.Clear();
            _blendsPage = page;
        }

        var extents = new Dictionary<int, SvgLayerExtent>();
        var open = new List<Frame>();
        for (int index = 0; index < commands.Length; index++)
        {
            ct.ThrowIfCancellationRequested();
            Command command = commands[index];
            switch (command.Opcode)
            {
                case Opcode.PushLayer:
                    open.Add(new Frame(index, command.AsPushLayer(payloads).Parameters, false, Compositing.None, Exposes: false));
                    break;
                case Opcode.PopLayer:
                    if (open.Count > 0)
                    {
                        Frame closed = open[^1];
                        open.RemoveAt(open.Count - 1);
                        bool exposes = ActsOnBackdrop(closed.Layer, closed.Paints) || (closed.Exposes && !closed.Layer.Isolated);
                        extents[closed.Index] = new SvgLayerExtent(index, closed.Paints, (closed.Contains & Compositing.Blend) != 0, (closed.Contains & Compositing.Operator) != 0, exposes);
                        if (open.Count > 0)
                        {
                            Frame parent = open[^1];
                            open[^1] = parent with
                            {
                                Paints = parent.Paints || closed.Paints,
                                Contains = parent.Contains | (closed.Paints || exposes ? CompositingOf(closed.Layer) | closed.Contains : Compositing.None),
                                Exposes = parent.Exposes || exposes,
                            };
                        }
                    }

                    break;
                case Opcode.DrawImage:
                    MarkPaints(page, open, page.Resources[command.AsDrawImage(payloads).Image] is ImageResource { VectorContent: { } vector } ? vector : null, ct);
                    break;
                case Opcode.FillPath:
                case Opcode.StrokePath:
                case Opcode.DrawGlyphRun:
                    MarkPaints(page, open, null, ct);
                    break;
                case Opcode.DrawList:
                    MarkPaints(page, open, command.AsDrawList(payloads).SubList, ct);
                    break;
                default:
                    break;
            }
        }

        if (open.Count > 0)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The display list is not balanced: the PushLayer at command {open[^1].Index} is never closed."),
                nameof(commands));
        }

        return extents;
    }

    /// <summary>
    /// Gets whether a layer of the page is a raster island with what lies under it (FR-SVG-041): under Svg11, a layer with a blend mode, and a layer that is not isolated, forms a group of its own
    /// (which isolates in SVG) and holds a blend.
    /// </summary>
    /// <param name="layer">The parameters of the layer.</param>
    /// <param name="extent">What the scan found for the layer.</param>
    /// <returns>Whether the island includes the backdrop.</returns>
    public bool NeedsBackdrop(in LayerParams layer, SvgLayerExtent extent)
    {
        if (_profile != SvgProfile.Svg11 || layer.Composite != CompositeOperator.SourceOver || !extent.Paints || FormatOpacity(layer.Opacity) == "0")
        {
            return false;
        }

        return layer.Blend != BlendMode.Normal
            || (!layer.Isolated && extent.ContainsBlend && (FormatOpacity(layer.Opacity) != "1" || layer.Mask is not null || layer.Effects is { IsEmpty: false }));
    }

    /// <summary>Gets whether a sub-list has a layer with a blend mode that no isolated layer of the sub-list holds, so that the blend sees what was drawn before the sub-list.</summary>
    /// <param name="page">The page that holds the sub-list.</param>
    /// <param name="id">The sub-list.</param>
    /// <param name="ct">Checked before every command.</param>
    /// <returns>Whether there is one.</returns>
    public static bool HasExposedBlend(DisplayList page, SubListId id, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        return (Exposed(page, id, [], 0, ct) & Compositing.Blend) != 0;
    }

    /// <summary>Gets whether a sub-list has a layer with a composite operator that no isolated layer of the sub-list holds, so that the operator acts on what was drawn before the sub-list.</summary>
    /// <param name="page">The page that holds the sub-list.</param>
    /// <param name="id">The sub-list.</param>
    /// <param name="ct">Checked before every command.</param>
    /// <returns>Whether there is one.</returns>
    public static bool HasExposedOperator(DisplayList page, SubListId id, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        return (Exposed(page, id, [], 0, ct) & Compositing.Operator) != 0;
    }

    /// <summary>Gets whether a sub-list that is drawn without the page under it has to be a picture, because a blend or an operator among its layers has all of the sub-list as its backdrop.</summary>
    /// <param name="page">The page that holds the sub-list.</param>
    /// <param name="id">The sub-list.</param>
    /// <param name="ct">Checked before every command.</param>
    /// <returns>Whether it is a picture.</returns>
    public bool CompositesWithin(DisplayList page, SubListId id, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        return (Exposed(page, id, [], 0, ct) & (_profile == SvgProfile.Svg11 ? Compositing.Both : Compositing.Operator)) != 0;
    }

    /// <summary>Decides how a layer is written (see the remarks of the class).</summary>
    /// <param name="layer">The parameters of the layer.</param>
    /// <param name="extent">What the scan found for the layer.</param>
    /// <param name="ignoreMask">Whether to treat the soft mask of the layer as none, because it is 1 everywhere (<see cref="SvgMaskOutcome.Opaque"/>).</param>
    /// <returns>
    /// The treatment. A layer with a soft mask that paints is a <see cref="SvgLayerTreatment.Group"/>: the group carries the <c>mask</c> attribute. A layer with a composite operator that acts, or with a
    /// blend mode under Svg11, is an <see cref="SvgLayerTreatment.Island"/>; the emitter comes to one only when the picture of what lies under it did not take it (<see cref="SvgPageReplacement"/>,
    /// <see cref="NeedsBackdrop"/>).
    /// </returns>
    public SvgLayerTreatment Classify(in LayerParams layer, SvgLayerExtent extent, bool ignoreMask = false)
    {
        if (layer.Composite != CompositeOperator.SourceOver)
        {
            return ActsOnBackdrop(layer, extent.Paints) ? SvgLayerTreatment.Island : SvgLayerTreatment.Invisible;
        }

        string opacity = FormatOpacity(layer.Opacity);
        if (opacity == "0")
        {
            return SvgLayerTreatment.Invisible;
        }

        if (!extent.Paints)
        {
            return SvgLayerTreatment.Inline;
        }

        bool masked = layer.Mask is not null && !ignoreMask;
        bool blends = layer.Blend != BlendMode.Normal;
        if (blends && _profile == SvgProfile.Svg11)
        {
            return SvgLayerTreatment.Island;
        }

        if (layer.Isolated && (extent.ContainsComposite || (extent.ContainsBlend && _profile == SvgProfile.Svg11)))
        {
            return SvgLayerTreatment.Island;
        }

        bool keepsIsolation = layer.Isolated && _profile == SvgProfile.Svg2 && extent.ContainsBlend;
        return opacity != "1" || blends || masked || keepsIsolation ? SvgLayerTreatment.Group : SvgLayerTreatment.Inline;
    }

    /// <summary>Starts the <c>&lt;g&gt;</c> of a layer that <see cref="Classify"/> said is a group (FR-SVG-040, FR-SVG-041, SR-SVG-003); the caller ends it.</summary>
    /// <param name="body">The buffer of the page.</param>
    /// <param name="layer">The parameters of the layer.</param>
    /// <param name="maskId">The ID of the <c>&lt;mask&gt;</c> of the soft mask of the layer (<see cref="SvgMaskWriter"/>), or <see langword="null"/> for a layer without one.</param>
    /// <param name="filterId">The ID of the filter of the effects of the layer (<see cref="Effects.SvgFilterBuilder"/>), or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    public void StartGroup(SvgPageBuffer body, in LayerParams layer, string? maskId = null, string? filterId = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        _ = body.StartElement("g");
        string opacity = FormatOpacity(layer.Opacity);
        if (opacity != "1")
        {
            _ = body.Attribute(OpacityAttribute, opacity);
        }

        bool blends = layer.Blend != BlendMode.Normal;
        if (_profile == SvgProfile.Svg2 && (blends || layer.Isolated))
        {
            string style = blends ? "mix-blend-mode:" + BlendKeyword(layer.Blend) : string.Empty;
            if (layer.Isolated)
            {
                style = blends ? style + "; isolation:isolate" : "isolation:isolate";
            }

            _ = body.Attribute(StyleAttribute, style);
        }

        if (maskId is not null)
        {
            SvgMaskWriter.WriteReference(body, maskId);
        }

        if (filterId is not null)
        {
            // SVG applies the filter before the mask and the opacity, whatever the order of the attributes.
            _ = body.Attribute("filter", "url(#" + filterId + ")");
        }
    }

    [Flags]
    private enum Compositing : byte
    {
        None = 0,
        Blend = 1,
        Operator = 2,
        Both = Blend | Operator,
    }

    private static Compositing CompositingOf(in LayerParams layer)
    {
        return (layer.Blend != BlendMode.Normal ? Compositing.Blend : Compositing.None)
            | (layer.Composite != CompositeOperator.SourceOver ? Compositing.Operator : Compositing.None);
    }

    // Whether a layer with a composite operator changes the page: some operators take away what lies outside the layer, even when the layer is empty, the others need something to draw.
    private static bool ActsOnBackdrop(in LayerParams layer, bool paints)
    {
        return layer.Composite switch
        {
            CompositeOperator.SourceOver or CompositeOperator.Destination => false,
            CompositeOperator.Clear or CompositeOperator.Copy or CompositeOperator.SourceIn or CompositeOperator.DestinationIn or CompositeOperator.SourceOut or CompositeOperator.DestinationAtop => true,
            _ => paints && FormatOpacity(layer.Opacity) != "0",
        };
    }

    private void MarkPaints(DisplayList page, List<Frame> open, SubListId? drawn, CancellationToken ct)
    {
        if (open.Count > 0)
        {
            Frame top = open[^1];
            Compositing inside = drawn is { } id ? CompositingOf(page, id, 0, ct) : Compositing.None;
            open[^1] = top with
            {
                Paints = true,
                Contains = top.Contains | inside,
                Exposes = top.Exposes || ((inside & Compositing.Operator) != 0 && HasExposedOperator(page, drawn!.Value, ct)),
            };
        }
    }

    // What the layers of a sub-list that no layer of it isolates composite with.
    private static Compositing Exposed(DisplayList page, SubListId id, HashSet<SubListId> seen, int depth, CancellationToken ct)
    {
        if (depth > MaxSubListDepth || !seen.Add(id))
        {
            return Compositing.None;
        }

        SubList subList = page.Resources.SubLists[id];
        var isolated = new Stack<bool>();
        int held = 0;
        Compositing result = Compositing.None;
        foreach (Command command in subList.Commands)
        {
            ct.ThrowIfCancellationRequested();
            if (command.Opcode == Opcode.PushLayer)
            {
                LayerParams layer = command.AsPushLayer(subList.Payloads).Parameters;
                if (held == 0)
                {
                    result |= layer.Blend != BlendMode.Normal ? Compositing.Blend : Compositing.None;
                    result |= ActsOnBackdrop(layer, paints: true) ? Compositing.Operator : Compositing.None;
                }

                isolated.Push(layer.Isolated);
                held += layer.Isolated ? 1 : 0;
            }
            else if (command.Opcode == Opcode.PopLayer && isolated.Count > 0)
            {
                held -= isolated.Pop() ? 1 : 0;
            }
            else if (held == 0 && command.Opcode == Opcode.DrawList)
            {
                result |= Exposed(page, command.AsDrawList(subList.Payloads).SubList, seen, depth + 1, ct);
            }
            else if (held == 0 && command.Opcode == Opcode.DrawImage
                && page.Resources[command.AsDrawImage(subList.Payloads).Image] is ImageResource { VectorContent: { } vector })
            {
                result |= Exposed(page, vector, seen, depth + 1, ct);
            }

            if (result == Compositing.Both)
            {
                break;
            }
        }

        return result;
    }

    // What the layers of a sub-list, and of those that it draws, composite with. Each sub-list is looked at once; a cycle or a chain past the nesting limit answers with a blend, which keeps
    // the group of an isolated layer.
    private Compositing CompositingOf(DisplayList page, SubListId id, int depth, CancellationToken ct)
    {
        if (_subListBlends.TryGetValue(id, out Compositing known))
        {
            return known;
        }

        if (depth > MaxSubListDepth)
        {
            return Compositing.Blend;
        }

        _subListBlends[id] = Compositing.Blend;
        SubList subList = page.Resources.SubLists[id];
        ReadOnlySpan<Command> commands = subList.Commands;
        Compositing result = Compositing.None;
        for (int index = 0; index < commands.Length && result != Compositing.Both; index++)
        {
            ct.ThrowIfCancellationRequested();
            Command command = commands[index];
            if (command.Opcode == Opcode.PushLayer)
            {
                result |= CompositingOf(command.AsPushLayer(subList.Payloads).Parameters);
            }
            else if (command.Opcode == Opcode.DrawList)
            {
                result |= CompositingOf(page, command.AsDrawList(subList.Payloads).SubList, depth + 1, ct);
            }
            else if (command.Opcode == Opcode.DrawImage && page.Resources[command.AsDrawImage(subList.Payloads).Image] is ImageResource { VectorContent: { } vector })
            {
                result |= CompositingOf(page, vector, depth + 1, ct);
            }
        }

        _subListBlends[id] = result;
        return result;
    }

    private readonly record struct Frame(int Index, LayerParams Layer, bool Paints, Compositing Contains, bool Exposes);
}
