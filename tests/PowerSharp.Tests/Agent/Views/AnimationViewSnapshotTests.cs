// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Animation;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>
/// Goldens of the animation and transition fields. The other fields of a view are left out: they have goldens of their own.
/// </summary>
[TestClass]
public sealed class AnimationViewSnapshotTests
{
    private static readonly string[] s_fields = ["transition", "effectCount", "animation", "timingCanonical", "appearsAtStep", "hiddenAtStep"];

    [TestMethod]
    [DataRow(DetailLevel.Full, "full")]
    [DataRow(DetailLevel.Outline, "outline")]
    public void animation_effects(DetailLevel detail, string name)
    {
        using var deck = new AnimationViewDeck();
        Slide slide = deck.Slide;
        _ = deck.Second.TextBody!.AddParagraph("another");
        _ = slide.Timing!.MainSequence.AddEffect(
            deck.Second.TextBody.Paragraphs[1], AnimationViewDeck.Named("wipe"), EffectTrigger.OnClick);

        Snapshot.Match(Project(deck.Presentation, detail), name, ".txt");
    }

    [TestMethod]
    [DataRow(DetailLevel.Full, "full")]
    [DataRow(DetailLevel.Outline, "outline")]
    public void animation_transitions(DetailLevel detail, string name)
    {
        using var presentation = Presentation.Create();
        foreach (TransitionKind kind in Enum.GetValues<TransitionKind>().Where(static kind => kind is not (TransitionKind.None or TransitionKind.Unknown)))
        {
            presentation.Slides.Add(presentation.Masters[0].Layouts[6]).GetOrCreateTransition().Set(kind);
        }

        Snapshot.Match(Project(presentation, detail), name, ".txt");
    }

    // One line for each node that has one of the fields, which keeps the golden small enough to review.
    private static string Project(Presentation presentation, DetailLevel detail)
    {
        var text = new StringBuilder();
        DeckView view = presentation.Describe(new DescribeOptions(detail));
        foreach (DeckViewNode slide in view.Deck["slides"].AsArray().Select(static value => value.AsNode()))
        {
            Write(text, slide);
            if (slide.TryGetField("shapes", out DeckViewValue? shapes))
            {
                foreach (DeckViewValue shape in shapes.AsArray())
                {
                    Write(text, shape.AsNode());
                }
            }
        }

        return text.ToString();
    }

    private static void Write(StringBuilder text, DeckViewNode node)
    {
        var parts = node.Fields.Where(static pair => s_fields.Contains(pair.Key.Name)).ToList();
        if (parts.Count == 0)
        {
            return;
        }

        _ = text.Append(node.Ref.ToString()).Append('\n');
        foreach ((DeckViewField field, DeckViewValue value) in parts)
        {
            _ = text.Append("  ").Append(field.Name).Append(": ");
            Value(text, value);
            _ = text.Append('\n');
        }
    }

    private static void Value(StringBuilder text, DeckViewValue value)
    {
        switch (value.Kind)
        {
            case DeckViewValueKind.Array:
                _ = text.Append('[');
                foreach (DeckViewValue item in value.AsArray())
                {
                    _ = text.Append("\n    ");
                    Value(text, item);
                }

                _ = text.Append(']');
                break;
            case DeckViewValueKind.Object:
                _ = text.Append('{');
                foreach ((string name, DeckViewValue member) in value.AsObject().Members)
                {
                    _ = text.Append(' ').Append(name).Append('=');
                    Value(text, member);
                }

                _ = text.Append(" }");
                break;
            case DeckViewValueKind.Ref:
                _ = text.Append(value.AsRef().ToString());
                break;
            case DeckViewValueKind.Integer:
                _ = text.Append(value.AsInteger());
                break;
            case DeckViewValueKind.Boolean:
                _ = text.Append(value.AsBoolean() ? "true" : "false");
                break;
            case DeckViewValueKind.Token or DeckViewValueKind.Text:
                _ = text.Append(value.AsString());
                break;
            default:
                _ = text.Append(value.Kind == DeckViewValueKind.Null ? "null" : value.ToString());
                break;
        }
    }
}
