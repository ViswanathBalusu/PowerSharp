// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Animation.Formulas;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Animation;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Html5;

/// <summary>Finds the transition of the player for that of a slide (FR-WEB-168, FR-WEB-183).</summary>
internal static class TransitionMapper
{
    /// <summary>Maps a transition.</summary>
    /// <param name="transition">The transition.</param>
    /// <param name="reference">The ref of the slide.</param>
    /// <param name="reporter">Gets PS3012 for one that a fade takes the place of, and PS3013 for a sound.</param>
    /// <returns>The transition, or <see langword="null"/> for none.</returns>
    public static TimelineTransition? Map(EffectiveTransition transition, string reference, DiagnosticsReporter reporter)
    {
        if (transition.Sound is not null)
        {
            reporter.Report(DiagnosticDescriptors.TransitionSoundsSkipped, deduplicationKey: "PS3013 " + reference, elementRef: reference);
        }

        TransitionKind kind = transition.Kind;
        TransitionOptions? options = transition.Options;
        SeededRandom random = TransitionComposeOptions.Default.GetRandom(reference);
        if (kind == TransitionKind.Random)
        {
            (kind, options) = (TransitionComposer.PickRandom(random), null);
        }

        double duration = TimelineDocument.Round(transition.Duration.TotalMilliseconds);
        string seed = random.Seed.ToString(CultureInfo.InvariantCulture);
        switch (kind)
        {
            case TransitionKind.None:
                return null;
            case TransitionKind.Cut:
                return new TimelineTransition("cut", duration, null, GetBlack(options));
            case TransitionKind.Fade:
                return new TimelineTransition("fade", duration, null, GetBlack(options));
            case TransitionKind.Push:
                return new TimelineTransition("push", duration, GetDirection(options), null);
            case TransitionKind.Wipe:
                return new TimelineTransition("wipe", duration, GetDirection(options), null);
            case TransitionKind.Cover:
                return new TimelineTransition("cover", duration, GetDirection(options), null);
            case TransitionKind.Pull:
                return new TimelineTransition("uncover", duration, GetDirection(options), null);
            case TransitionKind.Split:
                var split = options as SplitOptions;
                return new TimelineTransition("split", duration, GetInOut(split?.Direction ?? InOutDirection.Out), GetOrientation(split?.Orientation));
            case TransitionKind.Reveal:
                var reveal = options as RevealOptions;
                return new TimelineTransition("reveal", duration, reveal?.Direction == LeftRightDirection.Right ? "right" : "left", reveal?.ThroughBlack == true ? "black" : null);
            case TransitionKind.Zoom:
                return new TimelineTransition("zoom", duration, GetInOut((options as InOutOptions)?.Direction ?? InOutDirection.Out), null);
            case TransitionKind.Circle:
                return new TimelineTransition("shape", duration, null, "circle");
            case TransitionKind.Diamond:
                return new TimelineTransition("shape", duration, null, "diamond");
            case TransitionKind.Plus:
                return new TimelineTransition("shape", duration, null, "plus");
            case TransitionKind.RandomBar:
                return new TimelineTransition("randomBars", duration, null, GetOrientation((options as OrientationOptions)?.Orientation), seed);
            case TransitionKind.Wedge:
                return new TimelineTransition("clock", duration, null, "wedge");
            case TransitionKind.Wheel or TransitionKind.WheelReverse:
                return new TimelineTransition("clock", duration, kind == TransitionKind.Wheel ? null : "reverse", ((options as WheelOptions)?.Spokes ?? 4).ToString(CultureInfo.InvariantCulture));
            case TransitionKind.Dissolve:
                return new TimelineTransition("dissolve", duration, null, null, seed);
            default:
                reporter.Report(DiagnosticDescriptors.TransitionsFellBackToFade, deduplicationKey: "PS3012 " + reference, elementRef: reference);
                return new TimelineTransition("fade", duration, null, null);
        }
    }

    private static string? GetBlack(TransitionOptions? options)
    {
        return options is ThroughBlackOptions { ThroughBlack: true } ? "black" : null;
    }

    private static string GetOrientation(TransitionOrientation? orientation)
    {
        return orientation == TransitionOrientation.Vertical ? "vertical" : "horizontal";
    }

    private static string GetInOut(InOutDirection direction)
    {
        return direction == InOutDirection.In ? "in" : "out";
    }

    private static string GetDirection(TransitionOptions? options)
    {
        return options switch
        {
            SideDirectionOptions { Direction: SideDirection.Up } or EightDirectionOptions { Direction: EightDirection.Up } => "up",
            SideDirectionOptions { Direction: SideDirection.Right } or EightDirectionOptions { Direction: EightDirection.Right } => "right",
            SideDirectionOptions { Direction: SideDirection.Down } or EightDirectionOptions { Direction: EightDirection.Down } => "down",
            EightDirectionOptions { Direction: EightDirection.LeftUp } => "leftUp",
            EightDirectionOptions { Direction: EightDirection.RightUp } => "rightUp",
            EightDirectionOptions { Direction: EightDirection.LeftDown } => "leftDown",
            EightDirectionOptions { Direction: EightDirection.RightDown } => "rightDown",
            _ => "left",
        };
    }
}
