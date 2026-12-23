// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Animation;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The prompt-text lines of animations and transitions (spec 20 section 12.1, FR-ANI-904): one line for each effect, for example
/// <c>[slide:257/timing/main/effect:2] Fly In (from bottom) on [slide:257/shape:4] after previous, delay 250 ms, 500 ms</c>, and one line for
/// the transition of a slide.
/// </summary>
internal static class AnimationPromptText
{
    /// <summary>Writes the lines of an animation field, indented by <paramref name="depth"/> levels.</summary>
    public static void WriteAnimation(StringBuilder builder, DeckViewObject animation, int depth)
    {
        foreach ((string name, DeckViewValue value) in animation.Members)
        {
            if (name == "mainSequence")
            {
                _ = builder.Append(' ', 2 * depth).Append("animation:\n");
                WriteEffects(builder, value, depth + 1);
                continue;
            }

            foreach (DeckViewValue sequence in value.AsArray())
            {
                DeckViewObject one = sequence.AsObject();
                _ = builder.Append(' ', 2 * depth);
                WriteRef(builder, Member(one, "ref")!);
                if (Member(one, "trigger") is { } trigger)
                {
                    _ = builder.Append(" when ");
                    WriteRef(builder, Member(trigger.AsObject(), "shape")!);
                    if (Member(trigger.AsObject(), "bookmark") is { } bookmark)
                    {
                        _ = builder.Append(" reaches the bookmark ");
                        UntrustedText.AppendBlock(builder, bookmark.AsString());
                    }
                    else
                    {
                        _ = builder.Append(" is clicked");
                    }
                }

                _ = builder.Append(":\n");
                WriteEffects(builder, Member(one, "effects")!, depth + 1);
            }
        }
    }

    /// <summary>Writes the line of a transition field of a full view.</summary>
    public static void WriteTransition(StringBuilder builder, DeckViewObject transition, int depth)
    {
        _ = builder.Append(' ', 2 * depth);
        WriteRef(builder, Member(transition, "ref")!);
        _ = builder.Append(' ').Append(Words(Member(transition, "kind")!.AsString())).Append(" transition");
        if (Member(transition, "options") is { } options)
        {
            _ = builder.Append(" (");
            IReadOnlyList<KeyValuePair<string, DeckViewValue>> members = options.AsObject().Members;
            for (int i = 0; i < members.Count; i++)
            {
                (string name, DeckViewValue value) = members[i];
                _ = builder.Append(i == 0 ? string.Empty : ", ").Append(Words(name)).Append(' ').Append(value.Kind switch
                {
                    DeckViewValueKind.Boolean => value.AsBoolean() ? "yes" : "no",
                    DeckViewValueKind.Integer => Number(value),
                    _ => Words(value.AsString()),
                });
            }

            _ = builder.Append(')');
        }

        Append(builder, transition, "speed", ", ", " speed");
        Append(builder, transition, "durationMs", ", ", " ms");
        if (Member(transition, "advanceOnClick") is { } click && !click.AsBoolean())
        {
            _ = builder.Append(", not on click");
        }

        Append(builder, transition, "advanceAfterMs", ", advance after ", " ms");
        if (Member(transition, "sound") is not null)
        {
            _ = builder.Append(", with sound");
        }

        _ = builder.Append('\n');
    }

    private static void WriteEffects(StringBuilder builder, DeckViewValue effects, int depth)
    {
        foreach (DeckViewValue value in effects.AsArray())
        {
            WriteEffect(builder, value.AsObject(), depth);
        }
    }

    private static void WriteEffect(StringBuilder builder, DeckViewObject effect, int depth)
    {
        _ = builder.Append(' ', 2 * depth);
        WriteRef(builder, Member(effect, "ref")!);
        _ = builder.Append(' ');
        if (Member(effect, "preset") is { } preset)
        {
            _ = builder.Append(EffectPresets.FindByName(preset.AsString())?.DisplayName ?? Words(preset.AsString()));
        }
        else
        {
            _ = builder.Append("custom ").Append(Member(effect, "class")!.AsString()).Append(" effect");
        }

        if (Member(effect, "subtype") is { } subtype)
        {
            _ = builder.Append(" (").Append(Words(subtype.AsString())).Append(')');
        }

        if (Member(effect, "target") is { } target)
        {
            _ = builder.Append(" on ");
            WriteRef(builder, target);
        }

        _ = builder.Append(' ').Append(Words(Member(effect, "trigger")!.AsString()));
        Append(builder, effect, "delayMs", ", delay ", " ms");
        Append(builder, effect, "durationMs", ", ", " ms");
        if (Member(effect, "repeat") is { } repeat && repeat.Kind != DeckViewValueKind.Object)
        {
            _ = builder.Append(", repeat ").Append(repeat.Kind == DeckViewValueKind.Number ? repeat.AsNumber().ToString("R", CultureInfo.InvariantCulture) : Words(repeat.AsString()));
        }

        if (Member(effect, "autoReverse") is not null)
        {
            _ = builder.Append(", auto-reverse");
        }

        _ = builder.Append('\n');
    }

    private static void Append(StringBuilder builder, DeckViewObject owner, string name, string before, string after)
    {
        if (Member(owner, name) is { } value)
        {
            _ = builder.Append(before).Append(value.Kind == DeckViewValueKind.Integer ? Number(value) : Words(value.AsString())).Append(after);
        }
    }

    private static string Number(DeckViewValue value)
    {
        return value.AsInteger().ToString(CultureInfo.InvariantCulture);
    }

    private static DeckViewValue? Member(DeckViewObject owner, string name)
    {
        foreach ((string key, DeckViewValue value) in owner.Members)
        {
            if (key == name)
            {
                return value;
            }
        }

        return null;
    }

    private static void WriteRef(StringBuilder builder, DeckViewValue reference)
    {
        _ = builder.Append('[');
        UntrustedText.AppendEscaped(builder, reference.AsRef().ToString());
        _ = builder.Append(']');
    }

    // "fromBottom" reads "from bottom".
    private static string Words(string token)
    {
        var words = new StringBuilder(token.Length + 4);
        foreach (char c in token)
        {
            if (char.IsAsciiLetterUpper(c) && words.Length > 0)
            {
                _ = words.Append(' ');
            }

            _ = words.Append(char.ToLowerInvariant(c));
        }

        return words.ToString();
    }
}
