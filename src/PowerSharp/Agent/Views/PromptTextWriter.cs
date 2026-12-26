// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The prompt-text form of a view (spec 38 sections 5.1 and 5.4): an indented outline with one line for each node, its ref in brackets and its
/// values, and its child lists below. What changes with every edit, the version and the entity tag, stands last, so that an edit of one slide
/// leaves the text before it as it was (FR-AIX-112).
/// </summary>
internal static class PromptTextWriter
{
    internal static string Write(DeckView view)
    {
        var builder = new StringBuilder();
        _ = builder.Append("detail=").Append(Name(view.Detail)).Append(" layout=").Append(view.LayoutStatus).Append('\n');
        WriteTree(builder, view.Deck);
        _ = builder.Append("version=").Append(view.Version.ToString(CultureInfo.InvariantCulture)).Append(" etag=");
        UntrustedText.AppendEscaped(builder, view.ETag);
        return builder.Append('\n').ToString();
    }

    private static string Name(DetailLevel detail)
    {
        return detail switch
        {
            DetailLevel.Outline => "outline",
            DetailLevel.Content => "content",
            DetailLevel.Layout => "layout",
            DetailLevel.Style => "style",
            _ => "full",
        };
    }

    // Without recursion: the depth of grouped shapes is the file's choice. An entry is a node or the name of a child list.
    private static void WriteTree(StringBuilder builder, DeckViewNode deck)
    {
        var pending = new Stack<(DeckViewNode? Node, string? List, int Depth)>();
        pending.Push((deck, null, 0));
        while (pending.TryPop(out (DeckViewNode? Node, string? List, int Depth) entry))
        {
            _ = builder.Append(' ', 2 * entry.Depth);
            if (entry.Node is not { } node)
            {
                _ = builder.Append(entry.List).Append(":\n");
                continue;
            }

            _ = builder.Append('[');
            UntrustedText.AppendEscaped(builder, node.Ref.ToString());
            _ = builder.Append(']');
            foreach ((DeckViewField field, DeckViewValue value) in node.Fields)
            {
                if (!field.HoldsNodes && !HasLines(field, value))
                {
                    _ = builder.Append(' ').Append(field.Name).Append('=');
                    WriteValue(builder, value);
                }
            }

            _ = builder.Append('\n');
            foreach ((DeckViewField field, DeckViewValue value) in node.Fields)
            {
                if (!HasLines(field, value))
                {
                    continue;
                }

                if (field.Name == AnimationViewContracts.Animation)
                {
                    AnimationPromptText.WriteAnimation(builder, value.AsObject(), entry.Depth + 1);
                }
                else
                {
                    AnimationPromptText.WriteTransition(builder, value.AsObject(), entry.Depth + 1);
                }
            }

            for (int i = node.Fields.Count - 1; i >= 0; i--)
            {
                (DeckViewField field, DeckViewValue value) = node.Fields[i];
                if (!field.HoldsNodes)
                {
                    continue;
                }

                IReadOnlyList<DeckViewValue> children = value.Kind == DeckViewValueKind.Node ? [value] : value.AsArray();
                for (int c = children.Count - 1; c >= 0; c--)
                {
                    pending.Push((children[c].AsNode(), null, entry.Depth + 2));
                }

                if (children.Count > 0)
                {
                    pending.Push((null, field.Name, entry.Depth + 1));
                }
            }
        }
    }

    // Animations and full transitions are lines of their own (spec 20 FR-ANI-904).
    private static bool HasLines(DeckViewField field, DeckViewValue value)
    {
        return field.Name is AnimationViewContracts.Animation or AnimationViewContracts.Transition && value.Kind == DeckViewValueKind.Object;
    }

    // Values nest only as deep as the contributors build them.
    private static void WriteValue(StringBuilder builder, DeckViewValue value)
    {
        if (value.PromptText is { } compact)
        {
            UntrustedText.AppendEscaped(builder, compact);
            return;
        }

        switch (value.Kind)
        {
            case DeckViewValueKind.Boolean:
                _ = builder.Append(value.AsBoolean() ? "true" : "false");
                break;
            case DeckViewValueKind.Integer:
                _ = builder.Append(value.AsInteger().ToString(CultureInfo.InvariantCulture));
                break;
            case DeckViewValueKind.Number:
                _ = builder.Append(value.AsNumber().ToString("R", CultureInfo.InvariantCulture));
                break;
            case DeckViewValueKind.Token:
                // A token can come from the document too, such as a typeface name.
                UntrustedText.AppendEscaped(builder, value.AsString());
                break;
            case DeckViewValueKind.Text:
                UntrustedText.AppendBlock(builder, value.AsString());
                break;
            case DeckViewValueKind.Ref:
                _ = builder.Append('[');
                UntrustedText.AppendEscaped(builder, value.AsRef().ToString());
                _ = builder.Append(']');
                break;
            case DeckViewValueKind.Array:
                _ = builder.Append('[');
                IReadOnlyList<DeckViewValue> items = value.AsArray();
                for (int i = 0; i < items.Count; i++)
                {
                    _ = builder.Append(i == 0 ? string.Empty : ", ");
                    WriteValue(builder, items[i]);
                }

                _ = builder.Append(']');
                break;
            case DeckViewValueKind.Object:
                _ = builder.Append('{');
                IReadOnlyList<KeyValuePair<string, DeckViewValue>> members = value.AsObject().Members;
                for (int i = 0; i < members.Count; i++)
                {
                    _ = builder.Append(i == 0 ? string.Empty : " ").Append(members[i].Key).Append('=');
                    WriteValue(builder, members[i].Value);
                }

                _ = builder.Append('}');
                break;
            default:
                _ = builder.Append("null");
                break;
        }
    }
}
