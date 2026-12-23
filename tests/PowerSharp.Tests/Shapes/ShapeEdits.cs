// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tests.Agent.Transactions;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Helpers for the tests of the commands that restructure a shape tree (T09.08.06, T09.08.08, S09.09): where a shape is on its slide, computed here from the declared transforms with basis vectors rather than with
/// the matrices of the library, and the check that a command is one reversible step.
/// </summary>
internal static class ShapeEdits
{
    /// <summary>The corners of a shape on its slide in the order top left, top right, bottom right, bottom left of its own box, so that a flip or a turn changes the order.</summary>
    public static (double X, double Y)[] Corners(Shape shape)
    {
        Placement p = Place(shape);
        return [Corner(p, -1, -1), Corner(p, 1, -1), Corner(p, 1, 1), Corner(p, -1, 1)];

        static (double X, double Y) Corner(in Placement p, int right, int down)
        {
            double x = right * p.Width / 2;
            double y = down * p.Height / 2;
            return (p.X + (x * p.Right.X) + (y * p.Down.X), p.Y + (x * p.Right.Y) + (y * p.Down.Y));
        }
    }

    public static void AssertSamePlace((double X, double Y)[] expected, Shape shape, double tolerance, string message)
    {
        (double X, double Y)[] actual = Corners(shape);
        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(expected[i].X, actual[i].X, tolerance, message + ": x of corner " + i);
            Assert.AreEqual(expected[i].Y, actual[i].Y, tolerance, message + ": y of corner " + i);
        }
    }

    public static AutoShape AddBox(ShapeCollection shapes, string name, DeclaredTransform transform)
    {
        AutoShape shape = shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 100, 100));
        shape.Name = name;
        shape.DeclaredTransform = transform;
        return shape;
    }

    public static GroupShape AddGroup(ShapeCollection shapes, DeclaredGroupTransform transform)
    {
        var group = new GroupShape { DeclaredGroupTransform = transform };
        shapes.Add(group);
        return group;
    }

    public static Connector Glue(ShapeCollection shapes, Shape? start, Shape? end)
    {
        Connector connector = shapes.AddLine(At(10, 20), At(30, 5));
        connector.Start = start is null ? null : new ConnectionEnd(start.Id, 1);
        connector.End = end is null ? null : new ConnectionEnd(end.Id, 2);
        return connector;
    }

    public static Comment CommentOn(ShapeDeck deck, Shape shape)
    {
        CommentAuthor author = deck.Presentation.CommentAuthors.FindByName("Ada") ?? deck.Presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = deck.Slide.Comments.Add(author, "text", new CommentOptions { Storage = CommentStorage.Modern });
        comment.Anchor = new ShapeAnchor(shape.Id, null);
        return comment;
    }

    /// <summary>Runs a command and checks that it is one version step, one change and one undo step, and that undo, redo and the rollback of a transaction restore the deck exactly.</summary>
    public static void AssertOneReversibleStep(ShapeDeck deck, Action command, Action check)
    {
        PresentationHistory history = deck.Presentation.History!;
        var dump = new ModelStateDump();
        string before = dump.Dump(deck.Presentation);
        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            command();
            check();
            transaction.Rollback();
        }

        ModelStateDump.AssertSame(before, dump.Dump(deck.Presentation), "rolled back");
        int sets = history.ChangeSets.Count;
        var changes = new List<PresentationChange>();
        deck.Presentation.VersionStamp.Changed += changes.Add;

        command();

        deck.Presentation.VersionStamp.Changed -= changes.Add;
        check();
        Assert.HasCount(1, changes);
        Assert.AreEqual(deck.Presentation.Version, changes[0].Version);
        Assert.AreEqual(sets + 1, history.ChangeSets.Count);
        string after = dump.Dump(deck.Presentation);
        _ = history.Undo();
        ModelStateDump.AssertSame(before, dump.Dump(deck.Presentation), "undone");
        _ = history.Redo();
        ModelStateDump.AssertSame(after, dump.Dump(deck.Presentation), "redone");
        check();
        _ = history.Undo();
        ModelStateDump.AssertSame(before, dump.Dump(deck.Presentation), "undone again");
        _ = history.Redo();
    }

    private static Placement Place(Shape shape)
    {
        DeclaredTransform own = shape.Transform!;
        (double x, double y) = (own.Offset!.Value.X.Emu, own.Offset!.Value.Y.Emu);
        (double width, double height) = (own.Extent!.Value.Width.Emu, own.Extent!.Value.Height.Emu);
        double angle = (own.Rotation?.Units ?? 0) / 60000.0 * Math.PI / 180;
        int mirrorX = own.FlipHorizontal == true ? -1 : 1;
        int mirrorY = own.FlipVertical == true ? -1 : 1;
        (double X, double Y) right = (mirrorX * Math.Cos(angle), mirrorX * Math.Sin(angle));
        (double X, double Y) down = (-mirrorY * Math.Sin(angle), mirrorY * Math.Cos(angle));
        if (shape.ParentGroup is not { } group)
        {
            return new Placement(x + (width / 2), y + (height / 2), width, height, right, down);
        }

        Placement outer = Place(group);
        DeclaredGroupTransform space = group.Transform!;
        double scaleX = space.ChildExtent!.Value.Width.Emu == 0 ? 1 : outer.Width / space.ChildExtent!.Value.Width.Emu;
        double scaleY = space.ChildExtent!.Value.Height.Emu == 0 ? 1 : outer.Height / space.ChildExtent!.Value.Height.Emu;
        double fromCenterX = ((x + (width / 2) - space.ChildOffset!.Value.X.Emu) * scaleX) - (outer.Width / 2);
        double fromCenterY = ((y + (height / 2) - space.ChildOffset!.Value.Y.Emu) * scaleY) - (outer.Height / 2);

        // PowerPoint stretches a box on its side, whose own x axis is steeper than its y axis, along the axes of its group.
        bool isOnItsSide = Math.Abs(right.Y) > Math.Abs(right.X);
        return new Placement(
            outer.X + (fromCenterX * outer.Right.X) + (fromCenterY * outer.Down.X),
            outer.Y + (fromCenterX * outer.Right.Y) + (fromCenterY * outer.Down.Y),
            width * (isOnItsSide ? scaleY : scaleX),
            height * (isOnItsSide ? scaleX : scaleY),
            ((right.X * outer.Right.X) + (right.Y * outer.Down.X), (right.X * outer.Right.Y) + (right.Y * outer.Down.Y)),
            ((down.X * outer.Right.X) + (down.Y * outer.Down.X), (down.X * outer.Right.Y) + (down.Y * outer.Down.Y)));
    }

    // The center and the size of a box on the slide, and the directions in which its own x and y axes point there.
    private readonly record struct Placement(double X, double Y, double Width, double Height, (double X, double Y) Right, (double X, double Y) Down);
}
