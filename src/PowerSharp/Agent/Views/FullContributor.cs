// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using PowerSharp.AgentInterface.Operations.Package;
using PowerSharp.Formats.Pptx;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The <see cref="DetailLevel.Full"/> fields of the core areas (spec 38 section 5.1, FR-AIX-010, T38.02.05): preserved-content markers,
/// customer data and tags. Animation and transition summaries come from the contributors of those areas.
/// </summary>
/// <remarks>
/// <para>
/// <c>preserved</c> counts the content that the model keeps without understanding it, per kind and name, with its bytes; the kinds are
/// those of the <c>removePreservedContent</c> operation. Content held below a shape (its text, fills and so on) counts on the shape, and
/// content of pages that the view does not show, such as layouts and masters, counts on the deck node, which also lists the preserved
/// package parts as <c>preservedParts</c>. <c>tags</c> holds each tag as <c>name</c> and <c>text</c>; <c>customData</c> holds each
/// referred custom XML part with its item ID, the name of its root element and its size. Empty fields are left out.
/// </para>
/// </remarks>
internal static class FullContributor
{
    internal static IDeckViewContributor[] All { get; } = [new DeckFullContributor(), new NodeFullContributor(), TextLayoutViewBuilder.Full, TextStyleViewBuilder.Full, new LoadDiagnosticsView()];

    // The markers of one describe run by node, made once; the deck's own entry is under the presentation.
    private static readonly ConditionalWeakTable<DeckViewNodeBuilder, Dictionary<object, List<PreservedItem>>> s_markers = new();

    private static List<PreservedItem>? MarkersOf(Presentation presentation, object node, DeckViewNodeBuilder builder)
    {
        if (!s_markers.TryGetValue(builder, out Dictionary<object, List<PreservedItem>>? markers))
        {
            markers = new Dictionary<object, List<PreservedItem>>(ReferenceEqualityComparer.Instance);
            foreach (PreservedItem item in presentation.PreservedContent.Items)
            {
                object holder = HolderOf(item.Owner) ?? (object)presentation;
                if (!markers.TryGetValue(holder, out List<PreservedItem>? items))
                {
                    items = [];
                    markers.Add(holder, items);
                }

                items.Add(item);
            }

            s_markers.Add(builder, markers);
        }

        return markers.GetValueOrDefault(node);
    }

    // The nearest node of the view that shows the content of a node, or null for the deck.
    private static ModelNode? HolderOf(ModelNode owner)
    {
        ModelNode? holder = null;
        for (ModelNode? current = owner; current is not null; current = current.Parent)
        {
            if (current is SlideBase and not Slide)
            {
                return null;
            }

            holder ??= current is Shape or Slide or Comment or Section ? current : null;
        }

        return holder;
    }

    private static DeckViewValue Markers(List<PreservedItem> items)
    {
        var groups = new SortedDictionary<(string Kind, string Name), (int Count, long Bytes)>(Comparer<(string Kind, string Name)>.Create(static (a, b) =>
        {
            int c = string.CompareOrdinal(a.Kind, b.Kind);
            return c != 0 ? c : string.CompareOrdinal(a.Name, b.Name);
        }));
        foreach (PreservedItem item in items)
        {
            (string, string) key = (RemovePreservedContentOperations.KindOf(item.Kind), item.Name);
            (int count, long bytes) = groups.GetValueOrDefault(key);
            groups[key] = (count + 1, bytes + item.Bytes);
        }

        var values = new List<DeckViewValue>(groups.Count);
        foreach (KeyValuePair<(string Kind, string Name), (int Count, long Bytes)> group in groups)
        {
            values.Add(DeckViewValue.FromObject(new DeckViewObject(
            [
                new("kind", DeckViewValue.FromToken(group.Key.Kind)),
                new("name", DeckViewValue.FromText(group.Key.Name)),
                new("count", DeckViewValue.FromInteger(group.Value.Count)),
                new("bytes", DeckViewValue.FromInteger(group.Value.Bytes)),
            ])));
        }

        return DeckViewValue.FromArray(values);
    }

    private static DeckViewValue? Tags(CustomData? data)
    {
        if (data is null || data.Tags.Count == 0)
        {
            return null;
        }

        var values = new List<DeckViewValue>(data.Tags.Count);
        foreach (Tag tag in data.Tags)
        {
            values.Add(DeckViewValue.FromObject(new DeckViewObject(
            [
                new("name", DeckViewValue.FromText(tag.Name)),
                new("text", DeckViewValue.FromText(tag.Value)),
            ])));
        }

        return DeckViewValue.FromArray(values);
    }

    private static DeckViewValue? Parts(CustomData? data)
    {
        if (data is null || data.Parts.Count == 0)
        {
            return null;
        }

        var values = new List<DeckViewValue>(data.Parts.Count);
        foreach (CustomXmlPart part in data.Parts)
        {
            values.Add(DeckViewValue.FromObject(new DeckViewObject(
            [
                new("id", DeckViewValue.FromToken(part.ItemId.ToString("B").ToUpperInvariant())),
                new("name", DeckViewValue.FromText(part.RootElement.ToString())),
                new("bytes", DeckViewValue.FromInteger(part.Length)),
            ])));
        }

        return DeckViewValue.FromArray(values);
    }

    private sealed class DeckFullContributor : DeckViewContributor<Presentation>
    {
        private static readonly DeckViewField s_preserved = new("preserved", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_preservedParts = new("preservedParts", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_tags = new("tags", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_customData = new("customData", DetailLevel.Full, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_preserved, s_preservedParts, s_tags, s_customData];

        protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
        {
            if (MarkersOf(node, node, builder) is { } items)
            {
                _ = builder.Set(s_preserved, Markers(items));
            }

            if (node.PreservedContent.Parts is { Count: > 0 } parts)
            {
                var values = new List<DeckViewValue>(parts.Count);
                // The inventory follows the relationships, whose order differs between the editions a package is saved in.
                foreach (PreservedPartInfo part in parts.OrderBy(static part => part.PartName, StringComparer.Ordinal))
                {
                    values.Add(DeckViewValue.FromObject(new DeckViewObject(
                    [
                        new("name", DeckViewValue.FromText(part.PartName)),
                        new("contentType", DeckViewValue.FromText(part.ContentType)),
                        new("bytes", part.Bytes is { } bytes ? DeckViewValue.FromInteger(bytes) : DeckViewValue.Null),
                    ])));
                }

                _ = builder.Set(s_preservedParts, DeckViewValue.FromArray(values));
            }

            if (Tags(node.ExistingCustomData) is { } tags)
            {
                _ = builder.Set(s_tags, tags);
            }

            if (Parts(node.ExistingCustomData) is { } data)
            {
                _ = builder.Set(s_customData, data);
            }
        }
    }

    private sealed class NodeFullContributor : DeckViewContributor<ModelNode>
    {
        private static readonly DeckViewField s_preserved = new("preserved", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_tags = new("tags", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_customData = new("customData", DetailLevel.Full, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_preserved, s_tags, s_customData];

        protected override void ContributeCore(ModelNode node, DeckViewNodeBuilder builder)
        {
            if (node.Presentation is { } presentation && MarkersOf(presentation, node, builder) is { } items)
            {
                _ = builder.Set(s_preserved, Markers(items));
            }

            CustomData? data = node switch
            {
                Slide slide => slide.ExistingCustomData,
                Shape shape => shape.ExistingCustomData,
                _ => null,
            };
            if (Tags(data) is { } tags)
            {
                _ = builder.Set(s_tags, tags);
            }

            if (Parts(data) is { } parts)
            {
                _ = builder.Set(s_customData, parts);
            }
        }
    }
}
