// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>How the records show a layer.</summary>
internal enum EmfLayerTreatment
{
    /// <summary>Its content is drawn in place, with the opacity of the layer when it is one operation.</summary>
    Plain,

    /// <summary>Nothing of it can be seen.</summary>
    Invisible,

    /// <summary>It is a picture.</summary>
    Island,

    /// <summary>It is a picture that includes what lies under it.</summary>
    Backdrop,
}

/// <summary>
/// Decides how layers are written (spec 29 FR-SVG-128). Neither record set has groups, so the opacity of a layer goes into its only operation; a layer with more operations,
/// a mask, effects or a blend mode is a picture. The scan of the layers and the blend modes are those of the SVG export under SVG 1.1 (<see cref="SvgLayerWriter"/>).
/// </summary>
internal sealed class EmfLayerWriter
{
    private readonly SvgLayerWriter _layers = new(SvgProfile.Svg11);

    /// <summary>Finds the end of every layer of a command stream.</summary>
    public Dictionary<int, SvgLayerExtent> Scan(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads, CancellationToken ct)
    {
        return _layers.Scan(page, commands, payloads, ct);
    }

    /// <summary>Finds the commands that one picture replaces, because a composite operator acts on what lies under it.</summary>
    public SvgPageReplacement? FindReplacement(DisplayList page, CancellationToken ct)
    {
        return SvgPageReplacement.Find(_layers, page, ct);
    }

    /// <summary>Decides how a layer is written.</summary>
    /// <param name="page">The page.</param>
    /// <param name="layer">The layer.</param>
    /// <param name="extent">What the scan found.</param>
    /// <param name="content">The commands inside the layer.</param>
    /// <param name="payloads">Their payloads.</param>
    /// <param name="opacity">The opacity that the layers around it give to its content.</param>
    /// <returns>The treatment.</returns>
    public EmfLayerTreatment Classify(DisplayList page, in LayerParams layer, SvgLayerExtent extent, ReadOnlySpan<Command> content, CommandPayloads payloads, float opacity)
    {
        if (!extent.Paints && layer.Effects is not { IsEmpty: false })
        {
            return EmfLayerTreatment.Invisible;
        }

        if (_layers.NeedsBackdrop(layer, extent))
        {
            return EmfLayerTreatment.Backdrop;
        }

        if (layer.Opacity * opacity * 255f < 0.5f)
        {
            return EmfLayerTreatment.Invisible;
        }

        if (layer.Effects is { IsEmpty: false } || layer.Mask is not null || _layers.Classify(layer, extent) == SvgLayerTreatment.Island)
        {
            return EmfLayerTreatment.Island;
        }

        return layer.Opacity >= 1f || IsOneOperation(page, content, payloads) ? EmfLayerTreatment.Plain : EmfLayerTreatment.Island;
    }

    /// <summary>Tells whether commands paint every point once at most, so that an opacity of all of them is one of their paint.</summary>
    internal static bool IsOneOperation(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads)
    {
        int operations = 0;
        foreach (Command command in commands)
        {
            switch (command.Opcode)
            {
                case Opcode.FillPath:
                    operations += IsSimple(page, command.AsFillPath().Paint) ? 1 : 2;
                    break;
                case Opcode.StrokePath:
                    operations += IsSimple(page, command.AsStrokePath().Paint) ? 1 : 2;
                    break;
                case Opcode.DrawImage:
                    operations += page.Resources[command.AsDrawImage(payloads).Image] is ImageResource { IsVector: false } ? 1 : 2;
                    break;
                case Opcode.DrawGlyphRun:
                    DrawGlyphRunView run = command.AsDrawGlyphRun(payloads);
                    operations += run.FillPaint is { } fill && run.StrokePaint is null && IsSimple(page, fill) ? 1 : 2;
                    break;
                case Opcode.DrawList or Opcode.PushLayer:
                    return false;
                default:
                    break;
            }

            if (operations > 1)
            {
                return false;
            }
        }

        return true;
    }

    // Paints whose alpha the emitter multiplies.
    private static bool IsSimple(DisplayList page, PaintId paint)
    {
        return page.Resources[paint].Kind is PaintKind.Solid or PaintKind.LinearGradient or PaintKind.RadialGradient or PaintKind.RectGradient;
    }
}
