// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// Cuts a view down to a token budget (spec 38 section 5.3, FR-AIX-012): first the outline of every slide, then the content of the slides in turn,
/// one node at a time, which cuts text at paragraph boundaries and tables at rows. A node that lost something says so with <c>truncated</c>.
/// </summary>
internal static class BudgetedWriter
{
    // The tokens of the field name and the punctuation that join a node to its parent.
    private const int JoinCost = 4;

    /// <summary>Returns a tree whose whole view, as <paramref name="write"/> writes it, fits the budget when its outline allows.</summary>
    internal static DeckViewNode Fit(DeckViewNode deck, int maxTokens, ITokenEstimator estimator, IReadOnlyList<string>? omissionOrder, Func<DeckViewNode, string> write)
    {
        if (Fits(deck))
        {
            return deck;
        }

        // The details of animations give way before any text; effectCount and transition stay (spec 20 FR-ANI-903).
        foreach (string name in (string[])["animation", "appearsAtStep", "hiddenAtStep"])
        {
            deck = Without(deck, name);
            if (Fits(deck))
            {
                return deck;
            }
        }

        foreach (string name in omissionOrder ?? [])
        {
            deck = Without(deck, name);
            if (Fits(deck))
            {
                return deck;
            }
        }

        // The parts are estimated one by one, which can be off by the joints; the target drops by what was too much until the whole fits.
        int target = maxTokens - estimator.Count(write(new DeckViewNode(deck.Ref, [])));
        while (true)
        {
            DeckViewNode cut = Cut(deck, target, estimator);
            int excess = estimator.Count(write(cut)) - maxTokens;
            if (excess <= 0 || target <= 0)
            {
                return cut;
            }

            target -= excess;
        }

        bool Fits(DeckViewNode tree)
        {
            return estimator.Count(write(tree)) <= maxTokens;
        }
    }

    private static DeckViewNode Cut(DeckViewNode deck, int budget, ITokenEstimator estimator)
    {
        var root = Item.Tree(deck);
        long left = budget;
        var slides = new List<Item>();
        var others = new List<(Item Item, int Cost)>();
        root.Full = root.Kept = true;
        left -= Cost(root, root.Source.Fields.Where(static field => !field.Key.HoldsNodes));
        foreach (Item child in root.Children)
        {
            if (child.Under!.Name == "slides")
            {
                slides.Add(child);
            }
            else
            {
                others.AddRange(child.PreOrder().Select(item => (item, Cost(item, item.Values()))));
            }
        }

        // What stands beside the slides, such as the layouts in full detail, is whole unless it takes the room of the outlines: then it gets what they
        // leave, but at least half.
        long share = left;
        if (others.Sum(static other => (long)other.Cost) > left / 2)
        {
            share = Math.Max(left / 2, left - slides.Sum(slide => (long)Cost(slide, slide.Outline())));
        }

        foreach ((Item item, int cost) in others)
        {
            if (cost <= share && item.Parent!.Kept)
            {
                item.Full = item.Kept = true;
                share -= cost;
                left -= cost;
            }
        }

        // The outlines of the slides come first, in order.
        foreach (Item slide in slides)
        {
            int cost = Cost(slide, slide.Outline());
            if (cost > left)
            {
                break;
            }

            slide.Kept = true;
            left -= cost;
        }

        // Then each slide in turn gets its next node, until it has all or the next one does not fit.
        var queues = new List<Queue<Item>>();
        foreach (Item slide in slides.Where(static slide => slide.Kept))
        {
            queues.Add(new Queue<Item>(slide.GroupChildrenLast()));
        }

        var tables = new List<Item>();
        bool progress = true;
        while (progress)
        {
            progress = false;
            foreach (Queue<Item> queue in queues)
            {
                if (!queue.TryPeek(out Item? next))
                {
                    continue;
                }

                // A slide is there with its outline; its turn completes its fields.
                int cost = next.Kept ? Cost(next, next.Values()) - Cost(next, next.Outline()) : Cost(next, next.Values());
                // A table that is larger than the share of its slide waits: it can give up rows, which other nodes cannot (FR-TBL-432).
                if (TableViewContributor.RowsOf(next.Source) > 1 && cost > left / (tables.Count + queues.Count(static other => other.Count > 0)))
                {
                    tables.Add(queue.Dequeue());
                    progress = true;
                    continue;
                }

                if (cost > left)
                {
                    queue.Clear();
                    continue;
                }

                _ = queue.Dequeue();
                next.Full = next.Kept = true;
                left -= cost;
                progress = true;
            }
        }

        // The tables that waited share what is left.
        for (int i = 0; i < tables.Count; i++)
        {
            left -= Shorten(tables[i], left / (tables.Count - i));
        }

        return root.Build();

        // Keeps as many of the first rows of a table as a number of tokens allows, and nothing of it without room for one row; returns what the node costs.
        int Shorten(Item item, long room)
        {
            int whole = Cost(item, item.Values());
            if (whole <= room)
            {
                item.Full = item.Kept = true;
                return whole;
            }

            int fits = 0;
            int tooMany = TableViewContributor.RowsOf(item.Source);
            while (fits + 1 < tooMany)
            {
                int middle = fits + ((tooMany - fits) / 2);
                if (Cost(item, Item.ValuesOf(TableViewContributor.WithRows(item.Source, middle))) <= room)
                {
                    fits = middle;
                }
                else
                {
                    tooMany = middle;
                }
            }

            if (fits == 0)
            {
                return 0;
            }

            item.Shorten(TableViewContributor.WithRows(item.Source, fits));
            return Cost(item, item.Values());
        }

        int Cost(Item item, IEnumerable<KeyValuePair<DeckViewField, DeckViewValue>> fields)
        {
            return estimator.Count(new DeckViewNode(item.Source.Ref, [.. fields]).ToString()) + JoinCost;
        }
    }

    // The tree without the fields of one name; a node that had one says that it is cut.
    private static DeckViewNode Without(DeckViewNode deck, string name)
    {
        var root = Item.Tree(deck);
        foreach (Item item in root.PreOrder())
        {
            item.Kept = item.Parent is null || item.Under!.Name != name;
            item.Full = true;
            item.Omitted = name;
        }

        root.Kept = root.Full = true;
        root.Omitted = name;
        return root.Build();
    }

    private sealed class Item
    {
        private bool _isShortened;

        private Item(DeckViewNode source, Item? parent, DeckViewField? under)
        {
            Source = source;
            Parent = parent;
            Under = under;
        }

        internal DeckViewNode Source { get; private set; }

        internal Item? Parent { get; }

        internal DeckViewField? Under { get; }

        internal List<Item> Children { get; } = [];

        // Whether the node is in the result at all, and whether it has all of its value fields or only its outline.
        internal bool Kept { get; set; }

        internal bool Full { get; set; }

        internal string? Omitted { get; set; }

        // Without recursion: the depth of a tree of grouped shapes is the file's choice.
        internal static Item Tree(DeckViewNode deck)
        {
            var root = new Item(deck, null, null);
            var pending = new Stack<Item>();
            pending.Push(root);
            while (pending.TryPop(out Item? item))
            {
                foreach ((DeckViewField field, DeckViewValue value) in item.Source.Fields)
                {
                    if (!field.HoldsNodes)
                    {
                        continue;
                    }

                    foreach (DeckViewValue child in value.Kind == DeckViewValueKind.Node ? [value] : value.AsArray())
                    {
                        var added = new Item(child.AsNode(), item, field);
                        item.Children.Add(added);
                        pending.Push(added);
                    }
                }
            }

            return root;
        }

        internal IEnumerable<Item> PreOrder()
        {
            var pending = new Stack<Item>();
            pending.Push(this);
            while (pending.TryPop(out Item? item))
            {
                yield return item;
                for (int i = item.Children.Count - 1; i >= 0; i--)
                {
                    pending.Push(item.Children[i]);
                }
            }
        }

        // The order in which the nodes of a slide are taken: the shapes of a group come after everything that is not inside one, so that a budget drops
        // them before top-level shapes (spec 09 FR-SHP-443). Nested groups come after their parents' shapes in the same way.
        internal IEnumerable<Item> GroupChildrenLast()
        {
            var waiting = new Queue<Item>();
            waiting.Enqueue(this);
            var pending = new Stack<Item>();
            while (waiting.TryDequeue(out Item? start))
            {
                pending.Push(start);
                while (pending.TryPop(out Item? item))
                {
                    yield return item;
                    for (int i = item.Children.Count - 1; i >= 0; i--)
                    {
                        if (!ReferenceEquals(item.Children[i].Under, ContentContributor.ShapeChildren))
                        {
                            pending.Push(item.Children[i]);
                        }
                    }

                    foreach (Item child in item.Children)
                    {
                        if (ReferenceEquals(child.Under, ContentContributor.ShapeChildren))
                        {
                            waiting.Enqueue(child);
                        }
                    }
                }
            }
        }

        internal IEnumerable<KeyValuePair<DeckViewField, DeckViewValue>> Values()
        {
            return ValuesOf(Source);
        }

        internal static IEnumerable<KeyValuePair<DeckViewField, DeckViewValue>> ValuesOf(DeckViewNode node)
        {
            return node.Fields.Where(static field => !field.Key.HoldsNodes);
        }

        // Takes a node with less in its value fields, which says that it is cut.
        internal void Shorten(DeckViewNode source)
        {
            Source = source;
            Full = Kept = true;
            _isShortened = true;
        }

        internal IEnumerable<KeyValuePair<DeckViewField, DeckViewValue>> Outline()
        {
            return Values().Where(static field => field.Key.Level == DetailLevel.Outline);
        }

        internal DeckViewNode Build()
        {
            var built = new Dictionary<Item, DeckViewNode>(ReferenceEqualityComparer.Instance);
            foreach (Item item in PreOrder().Reverse().ToList())
            {
                built.Add(item, item.BuildOne(built));
            }

            return built[this];
        }

        private DeckViewNode BuildOne(Dictionary<Item, DeckViewNode> built)
        {
            var fields = new List<KeyValuePair<DeckViewField, DeckViewValue>>();
            var lists = new List<KeyValuePair<DeckViewField, DeckViewValue>>();
            bool cut = _isShortened;
            foreach ((DeckViewField field, DeckViewValue value) in Source.Fields)
            {
                if (ReferenceEquals(field, DeckViewField.Truncated))
                {
                    cut = true;
                }
                else if (field.Name == Omitted || (!field.HoldsNodes && !Full && field.Level != DetailLevel.Outline))
                {
                    cut = true;
                }
                else if (!field.HoldsNodes)
                {
                    fields.Add(new(field, value));
                }
                else
                {
                    var children = Children.Where(child => ReferenceEquals(child.Under, field)).ToList();
                    var kept = children.Where(static child => child.Kept).Select(child => DeckViewValue.FromNode(built[child])).ToList();
                    cut |= kept.Count < children.Count;
                    if (kept.Count > 0 || children.Count == 0)
                    {
                        lists.Add(new(field, value.Kind == DeckViewValueKind.Node ? kept[0] : DeckViewValue.FromArray(kept)));
                    }
                }
            }

            if (cut)
            {
                fields.Add(new(DeckViewField.Truncated, DeckViewValue.FromBoolean(true)));
            }

            return new DeckViewNode(Source.Ref, [.. fields, .. lists]);
        }
    }
}
