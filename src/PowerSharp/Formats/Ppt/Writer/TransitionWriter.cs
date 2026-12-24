// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Transitions;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>Writes a transition into <c>SlideShowSlideInfoAtom</c> ([MS-PPT] 2.4.22.3), the inverse of <see cref="Timing.TransitionReader"/> (FR-PPT-201, FR-PPT-361).</summary>
/// <remarks>[MS-PPT] has no other place for a transition (FR-PPT-206), so later ones have the nearest effect only. The format has three speeds and no duration.</remarks>
internal static class TransitionWriter
{
    private const int SoundOffset = 4;
    private const int DirectionOffset = 8;
    private const int EffectOffset = 9;
    private const int FlagsOffset = 10;
    private const int SpeedOffset = 12;
    private const ushort ManualAdvance = 1;
    private const ushort HasSound = 1 << 4;
    private const ushort LoopSound = 1 << 6;
    private const ushort StopSound = 1 << 8;
    private const ushort AutoAdvance = 1 << 10;

    /// <summary>Fills the atom.</summary>
    /// <param name="body">The body of 16 bytes, with the flags for advancing at a click and for a hidden slide.</param>
    /// <param name="transition">The transition.</param>
    /// <param name="addSound">Adds a sound to the file and gives its number, or 0 when the file cannot hold it.</param>
    internal static void Fill(Span<byte> body, SlideTransition transition, Func<string?, BlobId?, uint> addSound)
    {
        ArgumentNullException.ThrowIfNull(transition);
        ArgumentNullException.ThrowIfNull(addSound);
        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(body[FlagsOffset..]);
        LegacyTransition effect = TransitionDowngradeTable.Find(transition.Kind, transition.Options);
        body[DirectionOffset] = effect.Direction;
        body[EffectOffset] = effect.EffectType;
        body[SpeedOffset] = (byte)GetSpeed(transition);
        if (transition.AdvanceOnClick == false)
        {
            flags &= unchecked((ushort)~ManualAdvance);
        }

        if (transition.AdvanceAfter is { } time)
        {
            flags |= AutoAdvance;
            BinaryPrimitives.WriteInt32LittleEndian(body, (int)Math.Clamp(time.TotalMilliseconds, 0, SlideTransition.MaxAdvanceAfter.TotalMilliseconds));
        }

        switch (transition.Sound)
        {
            case StartTransitionSound start when addSound(start.Name, start.Audio) is not 0 and var id:
                flags |= (ushort)(HasSound | (start.Loop ? LoopSound : 0));
                BinaryPrimitives.WriteUInt32LittleEndian(body[SoundOffset..], id);
                break;
            case StopPreviousSound:
                flags |= StopSound;
                break;
            default:
                break;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(body[FlagsOffset..], flags);
    }

    /// <summary>Gets the speed that is nearest to the duration of a transition. The speeds take 1, 0.75 and 0.5 seconds.</summary>
    /// <param name="transition">The transition.</param>
    /// <returns>The speed.</returns>
    internal static TransitionSpeed GetSpeed(SlideTransition transition)
    {
        ArgumentNullException.ThrowIfNull(transition);
        if (transition.Speed is { } speed)
        {
            return speed;
        }

        return transition.Duration is not { } duration || duration.TotalMilliseconds <= 625 ? TransitionSpeed.Fast
            : duration.TotalMilliseconds <= 875 ? TransitionSpeed.Medium
            : TransitionSpeed.Slow;
    }
}
