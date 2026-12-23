// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Transitions;

namespace PowerSharp.AgentInterface.Views;

// The transition of a slide, which is a kind name in an outline and an object with its settings in a full view (FR-ANI-903).
internal static partial class AnimationViewBuilder
{
    private static DeckViewValue Transition(SlideTransition transition)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>
        {
            Member("ref", DeckViewValue.FromRef(ElementRef.Of(transition))),
            Member("kind", Token(transition.Kind)),
        };
        var options = new List<KeyValuePair<string, DeckViewValue>>();
        foreach ((string name, object value) in Options(transition.Options))
        {
            options.Add(Member(name, value switch
            {
                bool flag => DeckViewValue.FromBoolean(flag),
                int number => DeckViewValue.FromInteger(number),
                _ => Token((System.Enum)value),
            }));
        }

        if (options.Count > 0)
        {
            members.Add(Member("options", Object(options)));
        }

        if (transition.Speed is { } speed)
        {
            members.Add(Member("speed", Token(speed)));
        }

        if (transition.Duration is { } duration)
        {
            members.Add(Member("durationMs", Milliseconds(duration)));
        }

        if (transition.AdvanceOnClick is { } click)
        {
            members.Add(Member("advanceOnClick", DeckViewValue.FromBoolean(click)));
        }

        if (transition.AdvanceAfter is { } after)
        {
            members.Add(Member("advanceAfterMs", Milliseconds(after)));
        }

        if (transition.Sound is { } sound)
        {
            members.Add(Member("sound", Object(sound is StartTransitionSound start
                ? [Member("name", DeckViewValue.FromText(start.Name)), Member("builtIn", DeckViewValue.FromBoolean(start.BuiltIn)), Member("loop", DeckViewValue.FromBoolean(start.Loop))]
                : [Member("stopPrevious", DeckViewValue.FromBoolean(true))])));
        }

        return Object(members);
    }

    private static DeckViewValue Token(System.Enum value)
    {
        string name = value.ToString();
        return DeckViewValue.FromToken(char.ToLowerInvariant(name[0]) + name[1..]);
    }

    // The options of a family under the names that setTransition takes.
    internal static IEnumerable<(string Name, object Value)> Options(TransitionOptions options)
    {
        return options switch
        {
            OrientationOptions o => [("orientation", o.Orientation)],
            EightDirectionOptions o => [("direction", o.Direction)],
            SideDirectionOptions o => [("direction", o.Direction)],
            CornerDirectionOptions o => [("direction", o.Direction)],
            LeftRightOptions o => [("direction", o.Direction)],
            InOutOptions o => [("direction", o.Direction)],
            SplitOptions o => [("orientation", o.Orientation), ("direction", o.Direction)],
            ThroughBlackOptions o => [("throughBlack", o.ThroughBlack)],
            WheelOptions o => [("spokes", o.Spokes)],
            RevealOptions o => [("direction", o.Direction), ("throughBlack", o.ThroughBlack)],
            RippleOptions o => [("direction", o.Origin)],
            GlitterOptions o => [("direction", o.Direction), ("pattern", o.Pattern)],
            ShredOptions o => [("direction", o.Direction), ("pattern", o.Pattern)],
            FlyThroughOptions o => [("direction", o.Direction), ("bounce", o.Bounce)],
            PresetTransitionOptions o => [("invertX", o.InvertX), ("invertY", o.InvertY)],
            MorphOptions o => [("granularity", o.Granularity)],
            _ => [],
        };
    }
}
