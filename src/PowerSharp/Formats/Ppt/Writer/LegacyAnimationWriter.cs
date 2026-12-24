// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Formats.Ppt.Timing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Makes the <c>AnimationInfoAtom</c> of the shapes of a page ([MS-PPT] 2.8.3), which PowerPoint 97 and 2000 play (FR-PPT-327). It is the inverse of
/// <see cref="LegacyAnimationConverter"/>.
/// </summary>
/// <remarks>
/// A shape has one atom, for its first entrance in the main sequence that the legacy effect table has. Exits, emphasis, motion paths, triggers and later entrances of a shape are in the
/// extended timing only.
/// </remarks>
internal static class LegacyAnimationWriter
{
    private const byte OneBuild = 1;
    private const byte FirstLevelBuild = 2;
    private const int LevelCount = 5;
    private const byte FirstChartBuild = 7;
    private const uint NoDimColor = 0x07000000;

    /// <summary>Makes the atoms.</summary>
    /// <param name="timing">The timing of the page.</param>
    /// <param name="findShape">Finds a shape of the page.</param>
    /// <param name="addSound">Adds a sound to the file and gives its number, or 0.</param>
    /// <param name="toColor">Gives the form of a color in the atom.</param>
    /// <returns>The body of the atom of each shape that has one.</returns>
    internal static Dictionary<Shape, byte[]> Create(SlideTiming timing, Func<uint, Shape?> findShape, Func<string?, BlobId?, uint> addSound, Func<ColorSpec, ColorIndexStruct> toColor)
    {
        ArgumentNullException.ThrowIfNull(timing);
        ArgumentNullException.ThrowIfNull(findShape);
        ArgumentNullException.ThrowIfNull(addSound);
        ArgumentNullException.ThrowIfNull(toColor);
        var atoms = new Dictionary<Shape, byte[]>(ReferenceEqualityComparer.Instance);
        if (timing.IsReadOnly || !timing.HasRoot)
        {
            return atoms;
        }

        foreach (AnimationEffect effect in timing.MainSequence.Effects)
        {
            if (effect.Preset is not { Class: EffectClass.Entrance } preset
                || effect.Target is not ShapeTarget { ShapeId: var id }
                || findShape(id) is not { } shape
                || atoms.ContainsKey(shape)
                || !LegacyEffectTable.TryFind(preset.PresetId, preset.Subtype, (int?)effect.Timing.Duration?.TotalMilliseconds, out byte kind, out byte direction))
            {
                continue;
            }

            byte[] atom = new byte[LegacyAnimationAtom.Length];
            LegacyAnimationAtom.AtomFlags flags = LegacyAnimationAtom.AtomFlags.None;
            if (effect.Trigger != EffectTrigger.OnClick)
            {
                flags |= LegacyAnimationAtom.AtomFlags.Automatic;
                BinaryPrimitives.WriteInt32LittleEndian(atom.AsSpan(12), (int)Math.Clamp(effect.Timing.Delay.TotalMilliseconds, 0, int.MaxValue));
            }

            BinaryPrimitives.WriteUInt32LittleEndian(atom, NoDimColor);
            switch (effect.AfterAnimation)
            {
                case { Kind: AfterAnimationKind.Dim, Color: { } color }:
                    ColorIndexStruct dim = toColor(color);
                    (atom[0], atom[1], atom[2], atom[3]) = (dim.Red, dim.Green, dim.Blue, dim.Index);
                    atom[23] = 1;
                    break;
                case { Kind: AfterAnimationKind.HideOnNextClick }:
                    atom[23] = 2;
                    break;
                case { Kind: AfterAnimationKind.HideAfterAnimation }:
                    atom[23] = 3;
                    break;
                default:
                    break;
            }

            if (effect.Sound is StartEffectSound sound && addSound(sound.Name, sound.Audio) is not 0 and var soundId)
            {
                flags |= LegacyAnimationAtom.AtomFlags.Sound;
                BinaryPrimitives.WriteUInt32LittleEndian(atom.AsSpan(8), soundId);
            }
            else if (effect.Sound is StopPreviousEffectSound)
            {
                flags |= LegacyAnimationAtom.AtomFlags.StopSound;
            }

            (atom[20], bool isReverse, bool hasBackground) = GetBuild(timing, shape, effect);
            flags |= (isReverse ? LegacyAnimationAtom.AtomFlags.Reverse : 0) | (hasBackground ? LegacyAnimationAtom.AtomFlags.AnimateBackground : 0);
            BinaryPrimitives.WriteUInt32LittleEndian(atom.AsSpan(4), (uint)flags);
            BinaryPrimitives.WriteInt16LittleEndian(atom.AsSpan(16), (short)Math.Min(atoms.Count + 1, short.MaxValue));
            BinaryPrimitives.WriteUInt16LittleEndian(atom.AsSpan(18), 1);
            atom[21] = kind;
            atom[22] = direction;
            atom[24] = effect.TextIteration?.Unit switch { IterationUnit.Word => 1, IterationUnit.Letter => 2, _ => 0 };
            atoms.Add(shape, atom);
        }

        return atoms;
    }

    private static (byte Build, bool IsReverse, bool HasBackground) GetBuild(SlideTiming timing, Shape shape, AnimationEffect effect)
    {
        foreach (BuildEntry build in timing.BuildsOrNull ?? (IEnumerable<BuildEntry>)[])
        {
            if (build.ShapeId != shape.Id || build.GroupId != (effect.Node.Timing.GroupId ?? 0))
            {
                continue;
            }

            switch (build)
            {
                case ParagraphBuild { Build: ParagraphBuildKind.Paragraph } text:
                    return ((byte)(FirstLevelBuild + Math.Clamp((int)(text.Level ?? 1), 1, LevelCount) - 1), text.Reverse == true, text.AnimateBackground == true);
                case ParagraphBuild text:
                    return (OneBuild, false, text.AnimateBackground == true);
                case GraphicBuild { Chart.Build: { } chart } when shape is ChartFrame && chart != ChartBuildKind.AllAtOnce:
                    return ((byte)(FirstChartBuild + (chart - ChartBuildKind.Series)), false, true);
                default:
                    break;
            }
        }

        return (OneBuild, false, shape is not AutoShape);
    }
}
