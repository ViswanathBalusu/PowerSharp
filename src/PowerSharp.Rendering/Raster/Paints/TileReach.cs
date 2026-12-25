// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Rendering.Raster.Effects;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// Finds, before a pattern tile is drawn, how many pixels around a part of it the effects of its layers need, so that a part has the
/// pixels of the whole tile (<see cref="TileCoverage.WithReach"/>).
/// </summary>
internal static class TileReach
{
    // A sub-list that is drawn from many places is walked once for each; past this many walks the tile is drawn whole.
    private const int MaxWalks = 4_096;

    /// <summary>Gives the reach of the effects of all the layers that a sub-list draws; the reaches of nested layers add up.</summary>
    /// <param name="page">The page.</param>
    /// <param name="subList">The index of the sub-list.</param>
    /// <param name="transform">The transform that the sub-list is entered with.</param>
    /// <param name="maxRadius">The largest radius of an effect.</param>
    /// <returns>
    /// The pixels, 0 without effects; infinity when the sub-list has to be drawn whole: a layer has effects that are not local
    /// (<see cref="EffectReach.IsLocal"/>), or is not isolated and needs its backdrop as far as they reach, or lies in a vector image.
    /// </returns>
    internal static double Of(DisplayList page, int subList, Matrix3x2 transform, float maxRadius)
    {
        ArgumentNullException.ThrowIfNull(page);
        double most = 0.0;
        int walks = 0;
        var open = new Stack<Walk>();
        open.Push(new Walk(subList, transform, 0.0, InImage: false));
        var transforms = new Stack<Matrix3x2>();
        var reaches = new Stack<double>();
        while (open.TryPop(out Walk walk))
        {
            if (++walks > MaxWalks)
            {
                return double.PositiveInfinity;
            }

            if (!page.Resources.SubLists.TryGet(new SubListId(walk.SubList), out SubList? list) || list is null)
            {
                continue;
            }

            Matrix3x2 current = walk.Transform;
            double reach = walk.Reach;
            transforms.Clear();
            reaches.Clear();
            foreach (Command command in list.Commands)
            {
                switch (command.Opcode)
                {
                    case Opcode.PushTransform:
                        transforms.Push(current);
                        current = command.AsPushTransform(list.Payloads).Transform * current;
                        break;
                    case Opcode.PopTransform:
                        current = transforms.Pop();
                        break;
                    case Opcode.PushLayer:
                        LayerParams layer = command.AsPushLayer(list.Payloads).Parameters;
                        reaches.Push(reach);
                        if (layer.Effects is { IsEmpty: false } effects)
                        {
                            if (walk.InImage || !layer.Isolated || !EffectReach.IsLocal(in layer))
                            {
                                return double.PositiveInfinity;
                            }

                            reach += EffectReach.Of(current, maxRadius, effects);
                            most = Math.Max(most, reach);
                        }

                        if (layer.Mask is { } mask)
                        {
                            open.Push(new Walk(mask.SubList.Index, current, reach, walk.InImage));
                        }

                        break;
                    case Opcode.PopLayer:
                        reach = reaches.Pop();
                        break;
                    case Opcode.DrawList:
                        DrawListView nested = command.AsDrawList(list.Payloads);
                        open.Push(new Walk(nested.SubList.Index, nested.Transform * current, reach, walk.InImage));
                        break;
                    case Opcode.DrawImage:
                        if (page.Resources.Images.TryGet(command.AsDrawImage(list.Payloads).Image, out object? resource)
                            && resource is ImageResource { VectorContent: { } content })
                        {
                            open.Push(new Walk(content.Index, current, reach, InImage: true));
                        }

                        break;
                    default:
                        break;
                }
            }
        }

        return most;
    }

    // A sub-list to look at: the transform it is entered with, the reach of the layers around it, and whether a vector image maps it.
    private readonly record struct Walk(int SubList, Matrix3x2 Transform, double Reach, bool InImage);
}
