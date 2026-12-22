// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;

namespace PowerSharp.Transitions;

/// <summary>The default options of the kinds, which also name the family of each (spec 20 section 3.8, FR-ANI-301, FR-ANI-302).</summary>
/// <remarks>The defaults are what PowerPoint 16.0 (build 20625) reads from an element without attributes; for the kinds whose attribute it requires, they are those of the specification.</remarks>
internal static class TransitionFamilies
{
    private static readonly ImmutableArray<TransitionOptions> s_defaults = Create();

    public static NoTransitionOptions None { get; } = new();

    public static TransitionOptions DefaultOf(TransitionKind kind)
    {
        return s_defaults[(int)kind];
    }

    public static void Check(TransitionKind kind, TransitionOptions options)
    {
        Type expected = DefaultOf(kind).GetType();
        if (options.GetType() != expected)
        {
            throw new ArgumentException("The transition " + kind + " takes " + expected.Name + ", not " + options.GetType().Name + ".", nameof(options));
        }

        bool isDefined = options switch
        {
            OrientationOptions o => Enum.IsDefined(o.Orientation),
            EightDirectionOptions o => Enum.IsDefined(o.Direction),
            SideDirectionOptions o => Enum.IsDefined(o.Direction),
            CornerDirectionOptions o => Enum.IsDefined(o.Direction),
            LeftRightOptions o => Enum.IsDefined(o.Direction),
            InOutOptions o => Enum.IsDefined(o.Direction),
            SplitOptions o => Enum.IsDefined(o.Orientation) && Enum.IsDefined(o.Direction),
            RevealOptions o => Enum.IsDefined(o.Direction),
            RippleOptions o => Enum.IsDefined(o.Origin),
            GlitterOptions o => Enum.IsDefined(o.Direction) && Enum.IsDefined(o.Pattern),
            ShredOptions o => Enum.IsDefined(o.Direction) && Enum.IsDefined(o.Pattern),
            FlyThroughOptions o => Enum.IsDefined(o.Direction),
            MorphOptions o => Enum.IsDefined(o.Granularity),
            _ => true,
        };
        if (!isDefined)
        {
            throw new ArgumentException("An option of the transition is not a member of its enumeration.", nameof(options));
        }
    }

    private static ImmutableArray<TransitionOptions> Create()
    {
        var defaults = new TransitionOptions[(int)TransitionKind.Unknown + 1];
        Array.Fill(defaults, new NoTransitionOptions());
        Put(new OrientationOptions(TransitionOrientation.Horizontal), TransitionKind.Blinds, TransitionKind.Checker, TransitionKind.Comb, TransitionKind.RandomBar, TransitionKind.Doors, TransitionKind.Window);
        Put(new EightDirectionOptions(EightDirection.Left), TransitionKind.Cover, TransitionKind.Pull);
        Put(new ThroughBlackOptions(false), TransitionKind.Cut, TransitionKind.Fade);
        Put(
            new SideDirectionOptions(SideDirection.Left),
            TransitionKind.Push,
            TransitionKind.Wipe,
            TransitionKind.Vortex,
            TransitionKind.Pan,
            TransitionKind.Cube,
            TransitionKind.Box,
            TransitionKind.Rotate,
            TransitionKind.Orbit);
        Put(new SplitOptions(TransitionOrientation.Horizontal, InOutDirection.Out), TransitionKind.Split);
        Put(new CornerDirectionOptions(CornerDirection.LeftUp), TransitionKind.Strips);
        Put(new WheelOptions(4), TransitionKind.Wheel, TransitionKind.WheelReverse);
        Put(new InOutOptions(InOutDirection.Out), TransitionKind.Zoom, TransitionKind.Warp);
        Put(new LeftRightOptions(LeftRightDirection.Right), TransitionKind.Switch, TransitionKind.Flip);
        Put(new LeftRightOptions(LeftRightDirection.Left), TransitionKind.Ferris, TransitionKind.Gallery, TransitionKind.Conveyor);
        Put(new RippleOptions(RippleOrigin.Center), TransitionKind.Ripple);
        Put(new GlitterOptions(SideDirection.Left, GlitterPattern.Diamond), TransitionKind.Glitter);
        Put(new FlyThroughOptions(InOutDirection.In, false), TransitionKind.Flythrough);
        Put(new ShredOptions(InOutDirection.In, ShredPattern.Strip), TransitionKind.Shred);
        Put(new RevealOptions(LeftRightDirection.Left, false), TransitionKind.Reveal);
        for (TransitionKind preset = TransitionKind.FallOver; preset <= TransitionKind.Origami; preset++)
        {
            Put(new PresetTransitionOptions(false, false), preset);
        }

        Put(new MorphOptions(MorphGranularity.ByObject), TransitionKind.Morph);
        return ImmutableArray.Create(defaults);

        void Put(TransitionOptions options, params ReadOnlySpan<TransitionKind> kinds)
        {
            foreach (TransitionKind kind in kinds)
            {
                defaults[(int)kind] = options;
            }
        }
    }
}
