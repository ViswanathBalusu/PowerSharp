// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// One element of the diff of an applied batch (spec 38 section 6.2, <see cref="ApplyOptions.ReturnDiff"/>, FR-AIX-035): its ref and the
/// compact <see cref="DeckView"/> of it before and after the batch.
/// </summary>
/// <remarks>
/// <para>
/// A created element has <see cref="After"/> only and a deleted element <see cref="Before"/> only, each the whole node at
/// <see cref="DetailLevel.Layout"/>. A changed element has both, and they hold only what differs between its two
/// <see cref="DetailLevel.Full"/> views: the value fields that changed, and in child-node fields the children that changed (each with its
/// ref), were added or were removed; when the children were reordered, all of them appear, unchanged ones as their ref alone. Document
/// text stays in the data fields of the view (spec 38 section 5.4).
/// </para>
/// </remarks>
public sealed class DeckViewChange
{
    internal DeckViewChange(ElementRef reference, JsonElement? before, JsonElement? after)
    {
        Ref = reference;
        Before = before;
        After = after;
    }

    /// <summary>Gets the ref of the element.</summary>
    public ElementRef Ref { get; }

    /// <summary>
    /// Gets the view before the batch, or <see langword="null"/> for a created element and for an element that an operation changed without
    /// saying so before (<see cref="ApplyContext.ReportChanging(ElementRef)"/>).
    /// </summary>
    public JsonElement? Before { get; }

    /// <summary>Gets the view after the batch, or <see langword="null"/> for a deleted element.</summary>
    public JsonElement? After { get; }

    /// <inheritdoc/>
    public override string ToString()
    {
        return Ref.ToString();
    }
}

/// <summary>Builds the diff of a batch from the refs its operations reported (FR-AIX-035, T38.11.03).</summary>
internal static class DeckViewDiff
{
    /// <summary>The largest number of elements a diff holds.</summary>
    internal const int MaxEntries = 100;

    private enum ChangeState
    {
        Created,

        Changed,

        Deleted,
    }

    /// <summary>
    /// Describes the elements the operations reported as they are now, and pairs them with the views that <paramref name="recorder"/> took
    /// before they changed. The model, its version and its allocated IDs are afterwards as before the call.
    /// </summary>
    /// <param name="recorder">The before views of the batch.</param>
    /// <param name="applied">The contexts of the applied operations, in batch order.</param>
    /// <param name="hasMore">Set when more than <see cref="MaxEntries"/> elements were reported.</param>
    /// <returns>The entries in the order the elements were first reported.</returns>
    internal static DeckViewChange[] Capture(DiffRecorder recorder, IEnumerable<ApplyContext> applied, out bool hasMore)
    {
        List<(ElementRef Ref, ChangeState State)> targets = Targets(applied);
        hasMore = targets.Count > MaxEntries;
        if (hasMore)
        {
            targets.RemoveRange(MaxEntries, targets.Count - MaxEntries);
        }

        var entries = new List<(ElementRef Ref, string? Before, string? After)>(targets.Count);
        foreach ((ElementRef reference, ChangeState state) in targets)
        {
            DeckViewNode? before = state == ChangeState.Created ? null : recorder.BeforeOf(reference);
            DeckViewNode? after = state == ChangeState.Deleted ? null : recorder.Describe(reference, LevelOf(state));
            string? earlier = null;
            string? later = null;
            if (state == ChangeState.Changed && before is not null && after is not null)
            {
                if (!Compare(before, after, out earlier, out later))
                {
                    continue;
                }
            }
            else
            {
                earlier = before is null ? null : (state == ChangeState.Deleted ? Project(before, DetailLevel.Layout) : before).ToString();
                later = after?.ToString();
            }

            if (earlier is not null || later is not null)
            {
                entries.Add((reference, earlier, later));
            }
        }

        return Build(entries);
    }

    // The view of a node at a lower level: a level only leaves fields out, in child nodes too.
    private static DeckViewNode Project(DeckViewNode node, DetailLevel level)
    {
        var fields = new List<KeyValuePair<DeckViewField, DeckViewValue>>(node.Fields.Count);
        foreach (KeyValuePair<DeckViewField, DeckViewValue> field in node.Fields)
        {
            if (field.Key.Level > level)
            {
                continue;
            }

            DeckViewValue value = field.Value;
            if (field.Key.Kind == DeckViewFieldKind.Node)
            {
                value = DeckViewValue.FromNode(Project(value.AsNode(), level));
            }
            else if (field.Key.Kind == DeckViewFieldKind.Nodes)
            {
                IReadOnlyList<DeckViewValue> items = value.AsArray();
                var children = new DeckViewValue[items.Count];
                for (int i = 0; i < children.Length; i++)
                {
                    children[i] = DeckViewValue.FromNode(Project(items[i].AsNode(), level));
                }

                value = DeckViewValue.FromArray(children);
            }

            fields.Add(new KeyValuePair<DeckViewField, DeckViewValue>(field.Key, value));
        }

        return new DeckViewNode(node.Ref, [.. fields]);
    }

    private static DetailLevel LevelOf(ChangeState state)
    {
        return state == ChangeState.Changed ? DetailLevel.Full : DetailLevel.Layout;
    }

    // The reported refs without text ranges, each once, with what the batch as a whole did to it.
    private static List<(ElementRef Ref, ChangeState State)> Targets(IEnumerable<ApplyContext> applied)
    {
        var order = new List<ElementRef>();
        var states = new Dictionary<ElementRef, ChangeState?>();
        foreach (ApplyContext context in applied)
        {
            foreach (ElementRef reference in context.Created)
            {
                Note(reference, ChangeState.Created);
            }

            foreach (ElementRef reference in context.Changed)
            {
                Note(reference, ChangeState.Changed);
            }

            foreach (ElementRef reference in context.Deleted)
            {
                Note(reference, ChangeState.Deleted);
            }
        }

        var targets = new List<(ElementRef, ChangeState)>(order.Count);
        foreach (ElementRef reference in order)
        {
            if (states[reference] is { } state)
            {
                targets.Add((reference, state));
            }
        }

        return targets;

        void Note(ElementRef reported, ChangeState state)
        {
            ElementRef reference = reported.Range is null ? reported : reported.WithRange(null);
            if (!states.TryGetValue(reference, out ChangeState? earlier))
            {
                order.Add(reference);
                states.Add(reference, state);
                return;
            }

            states[reference] = (earlier, state) switch
            {
                (null, _) => state,

                // Created and deleted again in one batch: nothing to show.
                (ChangeState.Created, ChangeState.Deleted) => null,
                (ChangeState.Created, _) => ChangeState.Created,

                // A positional ref that is taken again after a deletion shows both.
                (ChangeState.Deleted, ChangeState.Created) => ChangeState.Changed,
                _ => state,
            };
        }
    }

    // The fields of two views of one element that differ; false when nothing differs.
    private static bool Compare(DeckViewNode before, DeckViewNode after, out string? earlier, out string? later)
    {
        var left = new StringBuilder();
        var right = new StringBuilder();
        foreach (KeyValuePair<DeckViewField, DeckViewValue> field in before.Fields)
        {
            if (!after.TryGetField(field.Key.Name, out _))
            {
                Append(left, field.Key.Name, DeckViewJsonContext.Write(field.Value));
            }
        }

        foreach (KeyValuePair<DeckViewField, DeckViewValue> field in after.Fields)
        {
            if (!before.TryGetField(field.Key.Name, out DeckViewValue? old))
            {
                Append(right, field.Key.Name, DeckViewJsonContext.Write(field.Value));
            }
            else if (field.Key.Kind == DeckViewFieldKind.Node)
            {
                if (Compare(old.AsNode(), field.Value.AsNode(), out string? a, out string? b))
                {
                    Append(left, field.Key.Name, WithRef(old.AsNode().Ref, a));
                    Append(right, field.Key.Name, WithRef(field.Value.AsNode().Ref, b));
                }
            }
            else if (field.Key.Kind == DeckViewFieldKind.Nodes)
            {
                CompareChildren(field.Key.Name, old.AsArray(), field.Value.AsArray(), left, right);
            }
            else if (!DeckViewValue.IsSame(old, field.Value))
            {
                string a = DeckViewJsonContext.Write(old);
                string b = DeckViewJsonContext.Write(field.Value);
                if (!string.Equals(a, b, StringComparison.Ordinal))
                {
                    Append(left, field.Key.Name, a);
                    Append(right, field.Key.Name, b);
                }
            }
        }

        if (left.Length == 0 && right.Length == 0)
        {
            earlier = null;
            later = null;
            return false;
        }

        earlier = "{" + left.ToString() + "}";
        later = "{" + right.ToString() + "}";
        return true;
    }

    private static void CompareChildren(string name, IReadOnlyList<DeckViewValue> before, IReadOnlyList<DeckViewValue> after, StringBuilder left, StringBuilder right)
    {
        var old = new Dictionary<ElementRef, DeckViewNode>(before.Count);
        foreach (DeckViewValue value in before)
        {
            old[value.AsNode().Ref] = value.AsNode();
        }

        var kept = new HashSet<ElementRef>();
        foreach (DeckViewValue value in after)
        {
            if (old.ContainsKey(value.AsNode().Ref))
            {
                _ = kept.Add(value.AsNode().Ref);
            }
        }

        bool reordered = !InOrder(before, kept).SequenceEquals(InOrder(after, kept));
        var removed = new List<string>();
        var added = new List<string>();
        var changedBefore = new Dictionary<ElementRef, string>();
        foreach (DeckViewValue value in after)
        {
            DeckViewNode node = value.AsNode();
            if (!old.TryGetValue(node.Ref, out DeckViewNode? earlier))
            {
                added.Add(node.ToString());
            }
            else if (Compare(earlier, node, out string? a, out string? b))
            {
                changedBefore[node.Ref] = WithRef(node.Ref, a);
                added.Add(WithRef(node.Ref, b));
            }
            else if (reordered)
            {
                added.Add(WithRef(node.Ref, "{}"));
            }
        }

        foreach (DeckViewValue value in before)
        {
            DeckViewNode node = value.AsNode();
            if (!kept.Contains(node.Ref))
            {
                removed.Add(node.ToString());
            }
            else if (changedBefore.TryGetValue(node.Ref, out string? changed))
            {
                removed.Add(changed);
            }
            else if (reordered)
            {
                removed.Add(WithRef(node.Ref, "{}"));
            }
        }

        if (removed.Count > 0)
        {
            Append(left, name, "[" + string.Join(',', removed) + "]");
        }

        if (added.Count > 0)
        {
            Append(right, name, "[" + string.Join(',', added) + "]");
        }
    }

    private static List<ElementRef> InOrder(IReadOnlyList<DeckViewValue> nodes, HashSet<ElementRef> kept)
    {
        var refs = new List<ElementRef>(kept.Count);
        foreach (DeckViewValue value in nodes)
        {
            if (kept.Contains(value.AsNode().Ref))
            {
                refs.Add(value.AsNode().Ref);
            }
        }

        return refs;
    }

    private static bool SequenceEquals(this List<ElementRef> first, List<ElementRef> second)
    {
        if (first.Count != second.Count)
        {
            return false;
        }

        for (int i = 0; i < first.Count; i++)
        {
            if (!first[i].Equals(second[i]))
            {
                return false;
            }
        }

        return true;
    }

    // Puts "ref" first into an object written by this class; field names are validated ASCII identifiers.
    private static string WithRef(ElementRef reference, string? members)
    {
        string head = "{\"ref\":" + DeckViewJsonContext.Write(DeckViewValue.FromRef(reference));
        return members is null or "{}" ? head + "}" : head + "," + members[1..];
    }

    private static void Append(StringBuilder members, string name, string json)
    {
        if (members.Length > 0)
        {
            _ = members.Append(',');
        }

        _ = members.Append('"').Append(name).Append("\":").Append(json);
    }

    // Drops an element that the entry of one of its ancestors already shows, and parses the text.
    private static DeckViewChange[] Build(List<(ElementRef Ref, string? Before, string? After)> entries)
    {
        var changes = new List<DeckViewChange>(entries.Count);
        foreach ((ElementRef reference, string? before, string? after) in entries)
        {
            string key = WithRef(reference, null)[..^1];
            bool shown = false;
            for (ElementRef? parent = reference.Parent; parent is not null && !shown; parent = parent.Parent)
            {
                foreach ((ElementRef Ref, string? Before, string? After) other in entries)
                {
                    if (other.Ref.Equals(parent) && (Holds(other.Before, key) || Holds(other.After, key)))
                    {
                        shown = true;
                        break;
                    }
                }
            }

            if (!shown)
            {
                changes.Add(new DeckViewChange(reference, Parse(before), Parse(after)));
            }
        }

        return [.. changes];
    }

    // Whether a view holds the node whose JSON starts with the given ref; a quote inside document text is always escaped, so it cannot match.
    private static bool Holds(string? view, string key)
    {
        return view is not null && (view.Contains(key + ",", StringComparison.Ordinal) || view.Contains(key + "}", StringComparison.Ordinal));
    }

    private static JsonElement? Parse(string? json)
    {
        if (json is null)
        {
            return null;
        }

        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = DeckViewJsonContext.MaxDepth });
        return document.RootElement.Clone();
    }
}

/// <summary>
/// The views of the elements of one batch as they were before its first change to them (T38.11.03): an element is described when an
/// applier resolves it or announces a change of it, once, so that nothing has to be undone and only the elements a batch touches are read.
/// </summary>
internal sealed class DiffRecorder(DeckTransaction transaction, RefResolver resolver)
{
    // A ref with a null view was created by the batch, or could not be described: the first knowledge of a ref wins.
    private readonly Dictionary<ElementRef, DeckViewNode?> _before = [];

    internal void Observe(object node)
    {
        if (resolver.TryOf(node, out ElementRef? reference))
        {
            Observe(reference);
        }
    }

    internal void Observe(ElementRef reference)
    {
        ElementRef key = reference.Range is null ? reference : reference.WithRange(null);
        if (!_before.ContainsKey(key))
        {
            _before.Add(key, Describe(key, DetailLevel.Full));
        }
    }

    internal void NoteCreated(ElementRef reference)
    {
        _ = _before.TryAdd(reference.Range is null ? reference : reference.WithRange(null), null);
    }

    internal DeckViewNode? BeforeOf(ElementRef reference)
    {
        return _before.GetValueOrDefault(reference);
    }

    /// <summary>Describes an element without a trace: what reading assigns or reports is taken back.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A diff never makes an applied batch fail.")]
    internal DeckViewNode? Describe(ElementRef reference, DetailLevel level)
    {
        DeckViewNode? view = null;
        transaction.ReadWithoutChanging(() =>
        {
            try
            {
                if (resolver.TryResolve(transaction.Presentation, reference, out object? node, out _))
                {
                    view = DeckViewContributors.Default.Describe(node, reference, level, resolver, null, new DescribeOptions(level, IncludeHidden: true));
                }
            }
            catch (Exception)
            {
                view = null;
            }
        });
        return view;
    }
}
