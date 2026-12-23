// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using PowerSharp.Animation.Formulas;
using PowerSharp.Graphics;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws the moments between two slides (spec 20 section 6.10). A frame is an ordinary display list, so every backend that draws pages draws it too.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public static class TransitionComposer
{
    /// <summary>Composes the frame of a transition at a moment.</summary>
    /// <remarks>
    /// The result depends on the arguments only: the same ones give the same frame on every computer. At the start it is <paramref name="outgoing"/> itself and at the end <paramref name="incoming"/>.
    /// A cut shows the slide that comes, or black, at once.
    /// </remarks>
    /// <param name="transition">The transition of the slide that comes.</param>
    /// <param name="progress">The part of its duration that has gone, from 0 to 1.</param>
    /// <param name="outgoing">The slide that leaves, as it looks at last.</param>
    /// <param name="incoming">The slide that comes, as it looks at first.</param>
    /// <param name="options">The options, or <see langword="null"/> for the usual ones.</param>
    /// <returns>The frame. It has the size of <paramref name="incoming"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="transition"/>, <paramref name="outgoing"/> or <paramref name="incoming"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="progress"/> is not from 0 to 1.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The two slides together are larger than a display list may be.</exception>
    public static DisplayList Compose(EffectiveTransition transition, double progress, DisplayList outgoing, DisplayList incoming, TransitionComposeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(transition);
        return Compose(transition.Kind, transition.Options, progress, outgoing, incoming, options);
    }

    /// <summary>Tells how close the frames of a kind are to those of PowerPoint.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The fidelity. Morph is approximate with <see cref="TransitionComposeOptions.Morph"/>; without it, it is a fade.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of the enumeration.</exception>
    public static TransitionFidelity GetFidelity(TransitionKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind is not defined.");
        }

        return kind switch
        {
            // Their parts turn in space, which the frames flatten.
            TransitionKind.Blinds or TransitionKind.Checker => TransitionFidelity.Approximate,
            <= TransitionKind.Zoom or TransitionKind.WheelReverse => TransitionFidelity.Exact,
            TransitionKind.Unknown => TransitionFidelity.Fallback,
            _ => TransitionFidelity.Approximate,
        };
    }

    internal static DisplayList Compose(TransitionKind kind, TransitionOptions declared, double progress, DisplayList outgoing, DisplayList incoming, TransitionComposeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(outgoing);
        ArgumentNullException.ThrowIfNull(incoming);
        if (!(progress >= 0 && progress <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(progress), progress, "The progress must be from 0 to 1.");
        }

        if (progress == 0)
        {
            return outgoing;
        }

        if (progress == 1)
        {
            return incoming;
        }

        TransitionComposeOptions used = options ?? TransitionComposeOptions.Default;
        SeededRandom random = used.GetRandom(incoming.Info.SourceElementRef);
        if (kind == TransitionKind.Random)
        {
            kind = SeededTransitions.Pick(random);
            declared = TransitionFamilies.DefaultOf(kind);
        }

        bool isCalm = kind is TransitionKind.None or TransitionKind.Cut or TransitionKind.Fade or TransitionKind.Dissolve;
        if (GetFidelity(kind) == TransitionFidelity.Fallback || (kind == TransitionKind.Morph && used.Morph is null) || (used.ReducedMotion && !isCalm))
        {
            kind = TransitionKind.Fade;
            declared = TransitionFamilies.DefaultOf(kind);
        }

        if (kind == TransitionKind.None || (kind == TransitionKind.Cut && !(declared is ThroughBlackOptions { ThroughBlack: true } && progress < 0.5)))
        {
            return incoming;
        }

        if (kind == TransitionKind.Morph && used.Morph is { } morph)
        {
            return morph.Compose(progress);
        }

        var frame = new TransitionFrame(outgoing, incoming, kind, declared, progress, random);
        Draw(kind, frame);
        return frame.Build();
    }

    /// <summary>Gets the kind that stands for a random transition, for exporters that name it to a player.</summary>
    internal static TransitionKind PickRandom(SeededRandom random)
    {
        return SeededTransitions.Pick(random);
    }

    private static void Draw(TransitionKind kind, TransitionFrame frame)
    {
        switch (kind)
        {
            case TransitionKind.Blinds or TransitionKind.Checker or TransitionKind.Circle or TransitionKind.Diamond or TransitionKind.Plus or TransitionKind.Split
                or TransitionKind.Strips or TransitionKind.Wedge or TransitionKind.Wheel or TransitionKind.WheelReverse or TransitionKind.Wipe:
                RevealTransitions.Draw(kind, frame);
                break;
            case TransitionKind.Dissolve or TransitionKind.RandomBar:
                SeededTransitions.Draw(kind, frame);
                break;
            case TransitionKind.Comb or TransitionKind.Cover or TransitionKind.Pull or TransitionKind.Push:
                MotionTransitions.Draw(kind, frame);
                break;
            case TransitionKind.Flash or TransitionKind.Reveal:
                P14OpacityTransitions.Draw(kind, frame);
                break;
            case TransitionKind.Ripple or TransitionKind.Honeycomb:
                P14RingTransitions.Draw(kind, frame);
                break;
            case TransitionKind.Vortex or TransitionKind.Shred or TransitionKind.Glitter:
                P14TileTransitions.Draw(kind, frame);
                break;
            case TransitionKind.Switch or TransitionKind.Flip or TransitionKind.Cube or TransitionKind.Box or TransitionKind.Rotate or TransitionKind.Orbit
                or TransitionKind.Doors or TransitionKind.Window or TransitionKind.Ferris:
                P14FaceTransitions.Draw(kind, frame);
                break;
            case TransitionKind.Gallery or TransitionKind.Conveyor or TransitionKind.Pan or TransitionKind.Warp or TransitionKind.Flythrough:
                P14MotionTransitions.Draw(kind, frame);
                break;
            case TransitionKind.FallOver or TransitionKind.Drape or TransitionKind.Curtains or TransitionKind.Wind:
                P15StripTransitions.Draw(kind, frame);
                break;
            case TransitionKind.Prestige or TransitionKind.Fracture or TransitionKind.Crush:
                P15TileTransitions.Draw(kind, frame);
                break;
            case TransitionKind.PeelOff or TransitionKind.PageCurlDouble or TransitionKind.PageCurlSingle or TransitionKind.Airplane or TransitionKind.Origami:
                P15FoldTransitions.Draw(kind, frame);
                break;
            default:
                OpacityScaleTransitions.Draw(kind, frame);
                break;
        }
    }
}
