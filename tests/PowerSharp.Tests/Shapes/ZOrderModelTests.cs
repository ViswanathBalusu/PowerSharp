// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Random sequences of z-order commands, undo and redo against a plain list (T09.10.01 to T09.10.03, FR-SHP-220..224): after every step the shapes of
/// the collection are in the order of the list, a command that changes the order is one change of the version and one undo step and one that does not
/// records nothing, undo and redo walk the list's own stack of orders, and the shapes keep their IDs and parents.
/// </summary>
/// <remarks>
/// The list model is written for this test and shares no code with the collection: the commands are removals and insertions in a list of IDs, with the
/// rules of spec 09 section 6.12 (the first overlapping shape in the direction of the move is the target) and, for several shapes, the shapes that are
/// not listed as the only shapes to pass, and no listed shape passing one that must stay in front of (behind) it.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-220")]
[Requirement("FR-SHP-221")]
[Requirement("FR-SHP-222")]
[Requirement("FR-SHP-223")]
[Requirement("FR-SHP-224")]
public sealed class ZOrderModelTests
{
    private readonly record struct Box4(int Left, int Top, int Right, int Bottom);

    private sealed class Fixture
    {
        public Fixture(int seed, bool inGroup, int count)
        {
            Random = new Random(seed);
            Deck = new ShapeDeck();
            ShapeCollection collection;
            if (inGroup)
            {
                // An identity child space: the children are measured by their own frames.
                var group = new GroupShape
                {
                    DeclaredGroupTransform = new DeclaredGroupTransform(At(0, 0), Sized(1_000, 1_000), At(0, 0), Sized(1_000, 1_000), null, null, null),
                };
                Deck.Slide.Shapes.Shapes.Add(group);
                collection = group.Shapes;
            }
            else
            {
                collection = Deck.Slide.Shapes.Shapes;
            }

            Collection = collection;
            for (int i = 0; i < count; i++)
            {
                int x = Random.Next(0, 300);
                int y = Random.Next(0, 300);
                int w = Random.Next(20, 140);
                int h = Random.Next(20, 140);
                Boxes.Add(new Box4(x, y, x + w, y + h));
                var shape = new AutoShape { DeclaredTransform = Full(x, y, w, h) };
                collection.Add(shape);
                Shapes.Add(shape);
                Order.Add(i);
            }
        }

        public Random Random { get; }

        public ShapeDeck Deck { get; }

        public ShapeCollection Collection { get; }

        public List<AutoShape> Shapes { get; } = [];

        public List<Box4> Boxes { get; } = [];

        // The model: the indexes (into Shapes) in z-order.
        public List<int> Order { get; } = [];

        public Stack<int[]> UndoStack { get; } = new();

        public Stack<int[]> RedoStack { get; } = new();
    }

    private static bool Overlap(Box4 a, Box4 b)
    {
        return a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;
    }

    // ---- The list model ----

    private static void MoveTo(List<int> order, int from, int to)
    {
        int item = order[from];
        order.RemoveAt(from);
        order.Insert(to, item);
    }

    private static void ModelSingle(Fixture f, int shape, bool forward, bool overlapping)
    {
        List<int> order = f.Order;
        int i = order.IndexOf(shape);
        if (forward)
        {
            for (int t = i + 1; t < order.Count && overlapping; t++)
            {
                if (Overlap(f.Boxes[shape], f.Boxes[order[t]]))
                {
                    MoveTo(order, i, t);
                    return;
                }
            }

            if (i < order.Count - 1)
            {
                MoveTo(order, i, i + 1);
            }

            return;
        }

        for (int t = i - 1; t >= 0 && overlapping; t--)
        {
            if (Overlap(f.Boxes[shape], f.Boxes[order[t]]))
            {
                MoveTo(order, i, t);
                return;
            }
        }

        if (i > 0)
        {
            MoveTo(order, i, i - 1);
        }
    }

    // Several shapes, one at a time, the frontmost first going forward and the backmost first going backward; only shapes that are not listed are passed,
    // and a listed shape stops directly behind (in front of) the listed shape that is next to it in that direction.
    private static void ModelSeveral(Fixture f, HashSet<int> listed, bool forward, bool overlapping)
    {
        List<int> order = f.Order;
        int[] sequence = [.. order.Where(listed.Contains)];
        if (forward)
        {
            Array.Reverse(sequence);
        }

        foreach (int shape in sequence)
        {
            int i = order.IndexOf(shape);
            int desired = forward ? i + 1 : i - 1;
            if (overlapping)
            {
                for (int t = i + (forward ? 1 : -1); t >= 0 && t < order.Count; t += forward ? 1 : -1)
                {
                    if (!listed.Contains(order[t]) && Overlap(f.Boxes[shape], f.Boxes[order[t]]))
                    {
                        desired = t;
                        break;
                    }
                }
            }

            int limit = forward ? order.Count - 1 : 0;
            for (int t = i + (forward ? 1 : -1); t >= 0 && t < order.Count; t += forward ? 1 : -1)
            {
                if (listed.Contains(order[t]))
                {
                    limit = forward ? t - 1 : t + 1;
                    break;
                }
            }

            desired = forward ? Math.Min(Math.Min(desired, limit), order.Count - 1) : Math.Max(Math.Max(desired, limit), 0);
            if (desired != i)
            {
                MoveTo(order, i, desired);
            }
        }
    }

    // The one-position commands for several shapes as a pass of adjacent swaps, a different formulation from ModelSeveral.
    private static void BubbleSeveral(List<int> order, HashSet<int> listed, bool forward)
    {
        if (forward)
        {
            for (int i = order.Count - 2; i >= 0; i--)
            {
                if (listed.Contains(order[i]) && !listed.Contains(order[i + 1]))
                {
                    (order[i], order[i + 1]) = (order[i + 1], order[i]);
                }
            }

            return;
        }

        for (int i = 1; i < order.Count; i++)
        {
            if (listed.Contains(order[i]) && !listed.Contains(order[i - 1]))
            {
                (order[i], order[i - 1]) = (order[i - 1], order[i]);
            }
        }
    }

    private static void ModelToEnd(List<int> order, HashSet<int> listed, bool front)
    {
        int[] moved = [.. order.Where(listed.Contains)];
        int[] rest = [.. order.Where(i => !listed.Contains(i))];
        order.Clear();
        order.AddRange(front ? rest.Concat(moved) : moved.Concat(rest));
    }

    // ---- The test ----

    [TestMethod]
    [DataRow(1, false)]
    [DataRow(2, false)]
    [DataRow(3, false)]
    [DataRow(4, true)]
    [DataRow(5, true)]
    [DataRow(6, true)]
    public void RandomCommandsUndoAndRedo_AgreeWithAListModel(int seed, bool inGroup)
    {
        var f = new Fixture(seed * 7919, inGroup, count: 9);
        Presentation presentation = f.Deck.Presentation;
        uint[] ids = [.. f.Shapes.Select(static s => s.Id)];
        ModelNode? parent = f.Shapes[0].Parent;
        Assert.IsNotNull(parent);

        for (int step = 0; step < 400; step++)
        {
            int[] before = [.. f.Order];
            long version = presentation.Version;
            int sets = presentation.History!.ChangeSets.Count;
            int operation = f.Random.Next(0, 16);
            string described = "seed " + seed + ", step " + step + ", operation " + operation;

            if (operation >= 14)
            {
                bool undo = operation == 14;
                Stack<int[]> from = undo ? f.UndoStack : f.RedoStack;
                Stack<int[]> to = undo ? f.RedoStack : f.UndoStack;
                if (from.Count == 0)
                {
                    // Undo would take back the setup of the deck, which the model does not know; redo has nothing to repeat.
                    if (!undo)
                    {
                        Assert.IsNull(presentation.History.Redo(), described);
                    }

                    continue;
                }

                object? result = undo ? presentation.History.Undo() : presentation.History.Redo();

                Assert.IsNotNull(result, described);
                to.Push(before);
                f.Order.Clear();
                f.Order.AddRange(from.Pop());
                AssertMatches(f, ids, parent, described);
                continue;
            }

            ApplyRandomCommand(f, operation, described);
            AssertMatches(f, ids, parent, described);

            bool changed = !f.Order.SequenceEqual(before);
            Assert.AreEqual(version + (changed ? 1 : 0), presentation.Version, described);
            Assert.AreEqual(sets + (changed ? 1 : 0), presentation.History.ChangeSets.Count, described);
            if (changed)
            {
                f.UndoStack.Push(before);
                f.RedoStack.Clear();
            }
        }
    }

    private static void ApplyRandomCommand(Fixture f, int operation, string described)
    {
        ShapeCollection shapes = f.Collection;
        int count = f.Shapes.Count;
        int one = f.Random.Next(count);
        var listed = new HashSet<int>();
        int wanted = f.Random.Next(1, 5);
        while (listed.Count < wanted)
        {
            _ = listed.Add(f.Random.Next(count));
        }

        // The list in a random order.
        Shape[] many = [.. listed.OrderBy(_ => f.Random.Next()).Select(i => (Shape)f.Shapes[i])];
        switch (operation)
        {
            case 0:
                shapes.BringToFront(f.Shapes[one]);
                ModelToEnd(f.Order, [one], front: true);
                break;
            case 1:
                shapes.SendToBack(f.Shapes[one]);
                ModelToEnd(f.Order, [one], front: false);
                break;
            case 2:
                shapes.BringForward(f.Shapes[one]);
                ModelSingle(f, one, forward: true, overlapping: true);
                break;
            case 3:
                shapes.SendBackward(f.Shapes[one], ZOrderStep.NextOverlapping);
                ModelSingle(f, one, forward: false, overlapping: true);
                break;
            case 4:
                shapes.BringForward(f.Shapes[one], ZOrderStep.OnePosition);
                ModelSingle(f, one, forward: true, overlapping: false);
                break;
            case 5:
                shapes.SendBackward(f.Shapes[one], ZOrderStep.OnePosition);
                ModelSingle(f, one, forward: false, overlapping: false);
                break;
            case 6:
                int from = f.Order.IndexOf(one);
                int to = f.Random.Next(count);
                shapes.Move(from, to);
                MoveTo(f.Order, from, to);
                break;
            case 7:
                shapes.BringToFront(many);
                ModelToEnd(f.Order, listed, front: true);
                break;
            case 8:
                shapes.SendToBack(many);
                ModelToEnd(f.Order, listed, front: false);
                break;
            case 9:
                // The one-position move of several shapes in both formulations of the model: they must agree.
                var bubbled = new List<int>(f.Order);
                BubbleSeveral(bubbled, listed, forward: true);
                ModelSeveral(f, listed, forward: true, overlapping: false);
                CollectionAssert.AreEqual(bubbled, f.Order, described + ": the two models agree.");
                shapes.BringForward(many, ZOrderStep.OnePosition);
                break;
            case 10:
                shapes.SendBackward(many, ZOrderStep.OnePosition);
                BubbleSeveral(f.Order, listed, forward: false);
                break;
            case 11:
                shapes.BringForward(many);
                ModelSeveral(f, listed, forward: true, overlapping: true);
                break;
            case 12:
                shapes.SendBackward(many, ZOrderStep.NextOverlapping);
                ModelSeveral(f, listed, forward: false, overlapping: true);
                break;
            default:
                // The one-position move of several shapes in both formulations of the model: they must agree.
                var other = new List<int>(f.Order);
                BubbleSeveral(other, listed, forward: false);
                ModelSeveral(f, listed, forward: false, overlapping: false);
                CollectionAssert.AreEqual(other, f.Order, described + ": the two models agree.");
                shapes.SendBackward(many, ZOrderStep.OnePosition);
                break;
        }
    }

    private static void AssertMatches(Fixture f, uint[] ids, ModelNode parent, string described)
    {
        CollectionAssert.AreEqual(
            f.Order.Select(i => f.Shapes[i].Id).ToArray(),
            f.Collection.Select(static s => s.Id).ToArray(),
            described + ": the order of the shapes");
        for (int i = 0; i < f.Shapes.Count; i++)
        {
            Assert.AreEqual(ids[i], f.Shapes[i].Id, described);
            Assert.AreSame(parent, f.Shapes[i].Parent, described);
            Assert.AreEqual(f.Order.IndexOf(i), f.Shapes[i].ZIndex, described);
        }
    }
}
