// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Building;

// FR-DLS-019: element annotations draw nothing, nest, survive interning and sub-lists, and yield per-element page-space bounds and
// command ranges.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-019")]
public sealed class ElementAnnotationTests
{
    private const string Group = "slide:256/group:2";
    private const string First = "slide:256/group:2/shape:3";
    private const string Second = "slide:256/group:2/shape:4";

    private static DisplayListBuilder NewBuilder()
    {
        return BuilderFixtures.NewBuilder();
    }

    // Path 0 is the triangle (0, 0)..(10, 10) and path 1 the square (0, 0)..(8, 8).
    private static void Fill(DisplayListBuilder builder, int path)
    {
        builder.FillPath(new PathId(path), builder.AddPaint(BuilderFixtures.Red));
    }

    private static Opcode[] Opcodes(DisplayList list)
    {
        return list.Commands.ToArray().Select(static command => command.Opcode).ToArray();
    }

    // ------------------------------------------------------------------ nesting and bounds

    [TestMethod]
    public void NestedElements_GroupBoundsContainTheBoundsOfTheirChildren()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.BeginElement(Group);
        using (builder.Element(First))
        {
            Fill(builder, 1);
        }

        using (builder.Transform(Matrix3x2.CreateTranslation(50f, 60f)))
        using (builder.Element(Second))
        {
            Fill(builder, 0);
        }

        builder.EndElement();

        DisplayList list = builder.Build();
        ElementIndex elements = list.Elements;

        // 0 Begin(group), 1 Begin(first), 2 Fill, 3 End(first), 4 PushTransform, 5 Begin(second), 6 Fill, 7 End(second), 8 PopTransform, 9 End(group).
        Assert.AreEqual(10, list.CommandCount);
        Assert.IsTrue(elements.HasBounds);
        Assert.AreEqual(3, elements.Count);
        Assert.AreEqual(new ElementEntry(Group, 0, 9, new RectangleF(0f, 0f, 60f, 70f), 0, -1), elements[0]);
        Assert.AreEqual(new ElementEntry(First, 1, 3, new RectangleF(0f, 0f, 8f, 8f), 1, 0), elements[1]);
        Assert.AreEqual(new ElementEntry(Second, 5, 7, new RectangleF(50f, 60f, 10f, 10f), 1, 0), elements[2]);
        Assert.AreEqual(10, elements[0].CommandCount);
        Assert.AreEqual(1..4, elements[1].CommandRange);
        Assert.IsTrue(elements[2].HasBounds);
    }

    [TestMethod]
    public void Elements_DrawNothing()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.BeginElement(First);
        builder.EndElement();

        DisplayList list = builder.Build();

        CollectionAssert.AreEqual(new[] { Opcode.BeginElement, Opcode.EndElement }, Opcodes(list));
        Assert.AreEqual(1, list.Elements.Count);
        ElementEntry entry = list.Elements[0];
        Assert.IsFalse(entry.HasBounds);
        Assert.AreEqual(default, entry.Bounds);
        Assert.AreEqual(0..2, entry.CommandRange);
        Assert.IsFalse(list.Elements.TryGetBounds(First, out RectangleF bounds));
        Assert.AreEqual(default, bounds);
    }

    [TestMethod]
    public void ElementBounds_AreClippedByTheClipsAroundThem()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId clip = builder.AddPath(new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(4f, 0f)).LineTo(new Vector2(4f, 4f)).LineTo(new Vector2(0f, 4f)).Close().ToPath());
        using (builder.Clip(clip))
        using (builder.Element(First))
        {
            Fill(builder, 1);
        }

        Assert.AreEqual(new RectangleF(0f, 0f, 4f, 4f), builder.Build().Elements[0].Bounds);
    }

    [TestMethod]
    public void ElementDrawnThroughASubList_HasTheBoundsOfTheSubListUnderItsMatrices()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(new PathId(1), sub.AddPaint(BuilderFixtures.Blue));
        SubListId shape = sub.EndSubList();

        using (builder.Element(First))
        using (builder.Transform(Matrix3x2.CreateTranslation(100f, 50f)))
        {
            builder.DrawList(shape);
            builder.DrawList(shape, Matrix3x2.CreateScale(2f) * Matrix3x2.CreateTranslation(20f, 0f));
        }

        DisplayList list = builder.Build();

        // The first copy spans (100, 50)..(108, 58); the second is scaled by 2 and moved by (20, 0): (120, 50)..(136, 66) in page space.
        Assert.AreEqual(new RectangleF(100f, 50f, 36f, 16f), list.Elements[0].Bounds);
    }

    [TestMethod]
    public void ElementWithOnlyALinkCommand_HasTheBoundsOfTheLinkRegion()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId region = builder.AddPath(new PathBuilder().MoveTo(new Vector2(10f, 10f)).LineTo(new Vector2(40f, 10f)).LineTo(new Vector2(40f, 30f)).LineTo(new Vector2(10f, 30f)).Close().ToPath());
        using (builder.Element(First))
        {
            builder.Link(region, builder.AddLink(new object()));
        }

        DisplayList list = builder.Build();

        CollectionAssert.AreEqual(new[] { Opcode.BeginElement, Opcode.Link, Opcode.EndElement }, Opcodes(list));
        Assert.AreEqual(new ElementEntry(First, 0, 2, new RectangleF(10f, 10f, 30f, 20f), 0, -1), list.Elements[0]);
    }

    [TestMethod]
    public void ElementInsideAnInvisibleLayer_IsKeptWithItsLink()
    {
        DisplayListBuilder builder = NewBuilder();
        using (builder.Layer(new LayerParams(0f)))
        using (builder.Element(First))
        {
            Fill(builder, 1);
            builder.Link(new PathId(1), builder.AddLink(new object()));
        }

        DisplayList list = builder.Build();

        CollectionAssert.AreEqual(new[] { Opcode.BeginElement, Opcode.Link, Opcode.EndElement }, Opcodes(list));
        Assert.AreEqual(1, list.Elements.Count);
        Assert.AreEqual(new RectangleF(0f, 0f, 8f, 8f), list.Elements[0].Bounds);
    }

    // ------------------------------------------------------------------ interning and sub-lists

    [TestMethod]
    public void Elements_SurviveInterningOfTheirResources()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId shape = builder.AddPath(BuilderFixtures.Square);
        using (builder.Element(First))
        {
            builder.FillPath(shape, builder.AddPaint(BuilderFixtures.Red));
        }

        using (builder.Transform(Matrix3x2.CreateTranslation(30f, 0f)))
        using (builder.Element(Second))
        {
            builder.FillPath(builder.AddPath(BuilderFixtures.Square), builder.AddPaint(BuilderFixtures.Red));
        }

        DisplayList list = builder.Build();

        Assert.AreEqual(2, list.Resources.PathCount, "The square is stored once, like the triangle of the fixture.");
        Assert.AreEqual(1, list.Resources.PaintCount);
        Assert.AreEqual(2, list.Elements.Count);
        Assert.AreEqual(new RectangleF(0f, 0f, 8f, 8f), list.Elements[0].Bounds);
        Assert.AreEqual(new RectangleF(30f, 0f, 8f, 8f), list.Elements[1].Bounds);
    }

    [TestMethod]
    public void ARefThatOpensMoreThanOneScope_ListsEachAndUnitesTheBounds()
    {
        DisplayListBuilder builder = NewBuilder();
        using (builder.Element(First))
        {
            Fill(builder, 1);
        }

        using (builder.Element(Second))
        {
        }

        using (builder.Transform(Matrix3x2.CreateTranslation(20f, 30f)))
        using (builder.Element(First))
        {
            Fill(builder, 1);
        }

        ElementIndex elements = builder.Build().Elements;

        Assert.AreEqual(3, elements.Count);
        Assert.IsTrue(elements.Contains(First));
        Assert.IsFalse(elements.Contains("slide:256/shape:99"));
        ElementEntry[] all = elements.FindAll(First);
        Assert.AreEqual(2, all.Length);
        Assert.AreEqual(0, all[0].FirstCommand);
        Assert.IsTrue(elements.TryGetEntry(First, out ElementEntry firstEntry));
        Assert.AreEqual(all[0], firstEntry);
        Assert.IsTrue(elements.TryGetBounds(First, out RectangleF united));
        Assert.AreEqual(new RectangleF(0f, 0f, 28f, 38f), united);
        Assert.IsFalse(elements.TryGetBounds(Second, out _), "A scope that draws nothing has no bounds.");
        Assert.IsTrue(elements.TryGetEntry(Second, out _));
        Assert.AreEqual(0, elements.FindAll("slide:256/shape:99").Length);
        Assert.IsFalse(elements.TryGetEntry("slide:256/shape:99", out ElementEntry none));
        Assert.AreEqual(default, none);
    }

    [TestMethod]
    public void ImportedList_KeepsItsAnnotationsInTheSubListAndGivesTheElementThatDrawsItBounds()
    {
        DisplayListBuilder source = NewBuilder();
        using (source.Element(Second))
        {
            Fill(source, 0);
        }

        DisplayList imported = source.Build();

        DisplayListBuilder page = NewBuilder();
        SubListId id = page.ImportSubList(imported);
        using (page.Element(First))
        using (page.Transform(Matrix3x2.CreateTranslation(5f, 6f)))
        {
            page.DrawList(id);
        }

        DisplayList list = page.Build();

        SubList content = list.Resources[id];
        Assert.AreEqual(Opcode.BeginElement, content.Commands[0].Opcode);
        Assert.AreEqual(Second, content.Commands[0].AsBeginElement(content.Payloads).ElementRef);
        Assert.AreEqual(1, list.Elements.Count, "The index lists the scopes of the page; the sub-list keeps its own.");
        Assert.AreEqual(new RectangleF(5f, 6f, 10f, 10f), list.Elements[0].Bounds);
    }

    // ------------------------------------------------------------------ balance and arguments

    [TestMethod]
    public void EndElement_WithoutAnOpenScope_IsRejectedAndRecordsNothing()
    {
        DisplayListBuilder builder = NewBuilder();

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(builder.EndElement);

        StringAssert.Contains(exception.Message, nameof(Opcode.EndElement));
        Assert.AreEqual(0, builder.CommandCount);
    }

    [TestMethod]
    public void EndElement_WhileAnotherScopeIsInnermost_IsRejectedNamingBothScopes()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.BeginElement(First);
        builder.BeginTag(new TagId(0));

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(builder.EndElement);

        StringAssert.Contains(exception.Message, nameof(Opcode.EndElement));
        StringAssert.Contains(exception.Message, nameof(Opcode.BeginTag));
        Assert.AreEqual(2, builder.CommandCount);
        builder.EndTag();
        builder.EndElement();
        Assert.AreEqual(1, builder.Build().Elements.Count);
    }

    [TestMethod]
    public void Build_WithAnOpenElement_ListsItInTheMessage()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.BeginElement(First);

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());

        StringAssert.Contains(exception.Message, nameof(Opcode.BeginElement));
    }

    [TestMethod]
    public void BeginElement_RejectsANullOrEmptyRef_AndRecordsNothing()
    {
        DisplayListBuilder builder = NewBuilder();

        Assert.ThrowsExactly<ArgumentNullException>(() => builder.BeginElement(null!));
        Assert.ThrowsExactly<ArgumentException>(() => builder.BeginElement(string.Empty));

        Assert.AreEqual(0, builder.CommandCount);
        Assert.AreEqual(0, builder.ScopeDepth);
    }

    [TestMethod]
    public void Index_RejectsBadArguments()
    {
        ElementIndex elements = NewBuilder().Build().Elements;

        Assert.AreEqual(0, elements.Count);
        Assert.AreEqual(0, elements.Entries.Length);
        Assert.AreEqual(string.Empty, elements.ToDebugText());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => elements[0]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => elements[-1]);
        Assert.ThrowsExactly<ArgumentNullException>(() => elements.Contains(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => elements.FindAll(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => elements.TryGetEntry(null!, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => elements.TryGetBounds(null!, out _));
    }

    // ------------------------------------------------------------------ debug text

    [TestMethod]
    public void ToDebugText_ListsEachElementOnOneLine()
    {
        DisplayListBuilder builder = NewBuilder();
        using (builder.Element(Group))
        {
            using (builder.Element(First))
            {
                Fill(builder, 1);
            }

            using (builder.Element("slide:256/shape:\"5\"\\\n"))
            {
            }
        }

        ElementIndex elements = builder.Build().Elements;

        Assert.AreEqual(
            "element \"slide:256/group:2\" depth 0 commands 0..6 bounds 0 0 8 8\n"
            + "element \"slide:256/group:2/shape:3\" depth 1 commands 1..3 bounds 0 0 8 8\n"
            + "element \"slide:256/shape:\\\"5\\\"\\\\\\u000a\" depth 1 commands 4..5 bounds none",
            elements.ToDebugText());
        Assert.AreEqual("element \"slide:256/group:2/shape:3\" depth 1 commands 1..3 bounds 0 0 8 8", elements[1].ToString());
        Assert.AreEqual("ElementIndex: 3 elements", elements.ToString());
    }

    [TestMethod]
    public void ToDebugText_IsTheSameForTwoBuildsOfTheSameSequence()
    {
        static string Make()
        {
            DisplayListBuilder builder = NewBuilder();
            using (builder.Element(Group))
            using (builder.Transform(Matrix3x2.CreateRotation(0.3f)))
            using (builder.Element(First))
            {
                Fill(builder, 0);
            }

            return builder.Build().Elements.ToDebugText();
        }

        Assert.AreEqual(Make(), Make());
    }

    // ------------------------------------------------------------------ streams that are not from the builder

    [TestMethod]
    public void Scan_OfAStreamWithoutBounds_ListsTheScopesWithEmptyBounds()
    {
        DisplayListBuilder builder = NewBuilder();
        using (builder.Element(First))
        {
            Fill(builder, 1);
        }

        DisplayList list = builder.Build();

        ElementIndex elements = ElementAnnotations.Build(list.Commands, list.Payloads, default);

        Assert.IsFalse(elements.HasBounds);
        Assert.AreEqual(1, elements.Count);
        Assert.AreEqual(new ElementEntry(First, 0, 2, default, 0, -1), elements[0]);
        Assert.AreEqual("element \"slide:256/group:2/shape:3\" depth 0 commands 0..2 bounds none", elements.ToDebugText());
    }

    [TestMethod]
    public void Scan_IgnoresAClosingCommandWithoutAnOpeningOne_AndEndsAnOpenScopeAtTheLastCommand()
    {
        CommandPayloadWriter writer = new();
        Command open = writer.BeginElement(First);
        Command[] commands = [Command.EndElement(), open, Command.PopTransform()];

        ElementIndex elements = ElementAnnotations.Build(commands, writer.Build(), default);

        Assert.AreEqual(1, elements.Count);
        Assert.AreEqual(1, elements[0].FirstCommand);
        Assert.AreEqual(2, elements[0].EndCommand);
    }
}
