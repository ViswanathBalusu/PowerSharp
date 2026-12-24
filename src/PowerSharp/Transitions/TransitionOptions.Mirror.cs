// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Animation;

namespace PowerSharp.Transitions;

// The options of the transition of a mirrored slide (T20.13.07, FR-ANI-237).
public abstract partial record TransitionOptions
{
    /// <summary>
    /// Gets the options with which the transition looks the same on a mirrored slide. Options without a direction on the axis are given back as they are: an orientation, in and out, spokes, and what
    /// the library does not know. The turn of a wheel is a kind of transition and no option, so that it stays.
    /// </summary>
    /// <param name="axis">The axis.</param>
    /// <returns>The mirrored options. Mirroring them again gives equal options to these.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="axis"/> is not a member of the enumeration.</exception>
    public TransitionOptions Mirror(MirrorAxis axis)
    {
        ModelProperty.ThrowIfUndefined(axis, nameof(axis));
        bool isHorizontal = axis == MirrorAxis.Horizontal;
        return this switch
        {
            EightDirectionOptions options => options with { Direction = isHorizontal ? MirrorX(options.Direction) : MirrorY(options.Direction) },
            SideDirectionOptions options => options with { Direction = Mirror(options.Direction, isHorizontal) },
            CornerDirectionOptions options => options with { Direction = Mirror(options.Direction, isHorizontal) },
            LeftRightOptions options when isHorizontal => options with { Direction = Mirror(options.Direction) },
            RevealOptions options when isHorizontal => options with { Direction = Mirror(options.Direction) },
            RippleOptions { Origin: not RippleOrigin.Center } options => options with { Origin = Mirror(options.Origin, isHorizontal) },
            GlitterOptions options => options with { Direction = Mirror(options.Direction, isHorizontal) },
            PresetTransitionOptions options => isHorizontal ? options with { InvertX = !options.InvertX } : options with { InvertY = !options.InvertY },
            _ => this,
        };
    }

    private static SideDirection Mirror(SideDirection direction, bool isHorizontal)
    {
        return (direction, isHorizontal) switch
        {
            (SideDirection.Left, true) => SideDirection.Right,
            (SideDirection.Right, true) => SideDirection.Left,
            (SideDirection.Up, false) => SideDirection.Down,
            (SideDirection.Down, false) => SideDirection.Up,
            _ => direction,
        };
    }

    private static EightDirection MirrorX(EightDirection direction)
    {
        return direction switch
        {
            EightDirection.Left => EightDirection.Right,
            EightDirection.Right => EightDirection.Left,
            EightDirection.LeftUp => EightDirection.RightUp,
            EightDirection.RightUp => EightDirection.LeftUp,
            EightDirection.LeftDown => EightDirection.RightDown,
            EightDirection.RightDown => EightDirection.LeftDown,
            _ => direction,
        };
    }

    private static EightDirection MirrorY(EightDirection direction)
    {
        return direction switch
        {
            EightDirection.Up => EightDirection.Down,
            EightDirection.Down => EightDirection.Up,
            EightDirection.LeftUp => EightDirection.LeftDown,
            EightDirection.LeftDown => EightDirection.LeftUp,
            EightDirection.RightUp => EightDirection.RightDown,
            EightDirection.RightDown => EightDirection.RightUp,
            _ => direction,
        };
    }

    private static CornerDirection Mirror(CornerDirection direction, bool isHorizontal)
    {
        return direction switch
        {
            CornerDirection.LeftUp => isHorizontal ? CornerDirection.RightUp : CornerDirection.LeftDown,
            CornerDirection.RightUp => isHorizontal ? CornerDirection.LeftUp : CornerDirection.RightDown,
            CornerDirection.LeftDown => isHorizontal ? CornerDirection.RightDown : CornerDirection.LeftUp,
            _ => isHorizontal ? CornerDirection.LeftDown : CornerDirection.RightUp,
        };
    }

    private static LeftRightDirection Mirror(LeftRightDirection direction)
    {
        return direction == LeftRightDirection.Left ? LeftRightDirection.Right : LeftRightDirection.Left;
    }

    private static RippleOrigin Mirror(RippleOrigin origin, bool isHorizontal)
    {
        return origin switch
        {
            RippleOrigin.LeftUp => isHorizontal ? RippleOrigin.RightUp : RippleOrigin.LeftDown,
            RippleOrigin.RightUp => isHorizontal ? RippleOrigin.LeftUp : RippleOrigin.RightDown,
            RippleOrigin.LeftDown => isHorizontal ? RippleOrigin.RightDown : RippleOrigin.LeftUp,
            _ => isHorizontal ? RippleOrigin.LeftDown : RippleOrigin.RightUp,
        };
    }
}
