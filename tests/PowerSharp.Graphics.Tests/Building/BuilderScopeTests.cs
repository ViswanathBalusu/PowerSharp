// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Building;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-010")]
[Requirement("FR-DLS-012")]
public sealed class BuilderScopeTests
{
    private static readonly SizeF s_page = new(960f, 540f);

    private static DisplayListBuilder NewBuilder()
    {
        return new DisplayListBuilder(s_page);
    }

    // Opens one scope of the given opening opcode with the push/begin method.
    private static void Open(DisplayListBuilder builder, Opcode opening)
    {
        switch (opening)
        {
            case Opcode.PushTransform:
                builder.PushTransform(Matrix3x2.CreateTranslation(1f, 2f));
                break;
            case Opcode.PushClip:
                builder.PushClip(new PathId(0), FillRule.EvenOdd, antialias: false);
                break;
            case Opcode.PushClipGlyphs:
                builder.PushClipGlyphs(new GlyphRunId(0));
                break;
            case Opcode.PushLayer:
                builder.PushLayer(new LayerParams(0.5f));
                break;
            case Opcode.BeginTag:
                builder.BeginTag(new TagId(0));
                break;
            case Opcode.BeginArtifact:
                builder.BeginArtifact(ArtifactKind.Layout);
                break;
            case Opcode.BeginElement:
                builder.BeginElement("slide:256/shape:4");
                break;
            default:
                Assert.Fail($"{opening} does not open a scope.");
                break;
        }
    }

    private static void Close(DisplayListBuilder builder, Opcode closing)
    {
        switch (closing)
        {
            case Opcode.PopTransform:
                builder.PopTransform();
                break;
            case Opcode.PopClip:
                builder.PopClip();
                break;
            case Opcode.PopLayer:
                builder.PopLayer();
                break;
            case Opcode.EndTag:
                builder.EndTag();
                break;
            case Opcode.EndArtifact:
                builder.EndArtifact();
                break;
            case Opcode.EndElement:
                builder.EndElement();
                break;
            default:
                Assert.Fail($"{closing} does not close a scope.");
                break;
        }
    }

    public static IEnumerable<(Opcode Opening, Opcode Closing)> Pairs =>
    [
        (Opcode.PushTransform, Opcode.PopTransform),
        (Opcode.PushClip, Opcode.PopClip),
        (Opcode.PushClipGlyphs, Opcode.PopClip),
        (Opcode.PushLayer, Opcode.PopLayer),
        (Opcode.BeginTag, Opcode.EndTag),
        (Opcode.BeginArtifact, Opcode.EndArtifact),
        (Opcode.BeginElement, Opcode.EndElement),
    ];

    private static readonly Opcode[] s_closings =
        [Opcode.PopTransform, Opcode.PopClip, Opcode.PopLayer, Opcode.EndTag, Opcode.EndArtifact, Opcode.EndElement];

    [TestMethod]
    [DynamicData(nameof(Pairs))]
    public void EveryScopeKindOpensAndClosesWithItsOwnPair(Opcode opening, Opcode closing)
    {
        DisplayListBuilder builder = NewBuilder();

        Open(builder, opening);
        Assert.AreEqual(1, builder.ScopeDepth);
        Close(builder, closing);

        Assert.AreEqual(0, builder.ScopeDepth);
        DisplayList list = builder.Build();
        DisplayListAssert.HasOpcodes(list, opening, closing);
    }

    [TestMethod]
    [DynamicData(nameof(Pairs))]
    public void EveryClosingMethodOtherThanTheMatchingOneIsRejectedAndRecordsNothing(Opcode opening, Opcode matching)
    {
        foreach (Opcode closing in s_closings)
        {
            if (closing == matching)
            {
                continue;
            }

            DisplayListBuilder builder = NewBuilder();
            Open(builder, opening);

            InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => Close(builder, closing));

            StringAssert.Contains(exception.Message, closing.ToString());
            StringAssert.Contains(exception.Message, opening.ToString());
            Assert.AreEqual(1, builder.CommandCount, $"{closing} must not record a command when it is rejected.");
            Assert.AreEqual(1, builder.ScopeDepth);
            Close(builder, matching);
            Assert.AreEqual(0, builder.ScopeDepth);
        }
    }

    [TestMethod]
    public void MismatchedPopNamesBothScopesAndTheirCommandIndexes()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushTransform(Matrix3x2.Identity);
        builder.PushLayer(new LayerParams(1f));
        builder.PushTransform(Matrix3x2.CreateScale(2f));

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(builder.PopLayer);

        Assert.AreEqual(
            "PopLayer at command 3 does not match the innermost open scope PushTransform (command 2), which PopTransform closes.",
            exception.Message);
        Assert.AreEqual(3, builder.CommandCount);
        Assert.AreEqual(3, builder.ScopeDepth);
    }

    [TestMethod]
    public void PopWithoutAnOpenScopeIsRejected()
    {
        DisplayListBuilder builder = NewBuilder();

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(builder.PopTransform);

        Assert.AreEqual("PopTransform at command 0 has no open scope to close.", exception.Message);
        Assert.AreEqual(0, builder.CommandCount);
    }

    [TestMethod]
    public void PopAfterTheScopeWasAlreadyClosedIsRejected()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushClip(new PathId(0));
        builder.PopClip();

        Assert.ThrowsExactly<InvalidOperationException>(builder.PopClip);

        Assert.AreEqual(2, builder.CommandCount);
    }

    [TestMethod]
    public void BalancedNestingOneHundredDeepBuilds()
    {
        DisplayListBuilder builder = NewBuilder();
        Opcode[] openings = [Opcode.PushTransform, Opcode.PushClip, Opcode.PushLayer, Opcode.BeginTag, Opcode.BeginArtifact, Opcode.BeginElement, Opcode.PushClipGlyphs];
        var expected = new List<Opcode>();
        var closings = new Stack<Opcode>();
        for (int i = 0; i < 100; i++)
        {
            Opcode opening = openings[i % openings.Length];
            Open(builder, opening);
            expected.Add(opening);
            closings.Push(ScopeClosing(opening));
            Assert.AreEqual(i + 1, builder.ScopeDepth);
        }

        while (closings.Count > 0)
        {
            Opcode closing = closings.Pop();
            Close(builder, closing);
            expected.Add(closing);
        }

        DisplayList list = builder.Build();

        Assert.AreEqual(200, list.CommandCount);
        DisplayListAssert.HasOpcodes(list, [.. expected]);
        Assert.AreEqual(Matrix3x2.Identity, builder.CurrentTransform);
        Assert.IsTrue(ScopeStack.Validate(list.Commands, out string? error), error);
    }

    [TestMethod]
    public void BuildWithOpenScopesListsThemInnermostFirst()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.BeginElement("slide:256");
        builder.PushTransform(Matrix3x2.CreateScale(2f));
        builder.PushClip(new PathId(0));
        builder.PushLayer(new LayerParams(0.5f));
        builder.PopLayer();

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(builder.Build);

        Assert.AreEqual(
            "The display list cannot be built: 3 scopes are still open, innermost first: PushClip (command 2), PushTransform (command 1), BeginElement (command 0).",
            exception.Message);
        Assert.AreEqual(3, builder.ScopeDepth, "A failed Build() leaves the builder as it was.");
        Assert.AreEqual(5, builder.CommandCount);

        builder.PopClip();
        builder.PopTransform();
        builder.EndElement();
        DisplayList list = builder.Build();
        Assert.AreEqual(8, list.CommandCount);
    }

    [TestMethod]
    public void BuildWithOneOpenScopeUsesTheSingularForm()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.BeginTag(new TagId(0));

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(builder.Build);

        Assert.AreEqual("The display list cannot be built: 1 scope is still open, innermost first: BeginTag (command 0).", exception.Message);
    }

    [TestMethod]
    public void TransformsPreMultiplyTheCurrentTransform()
    {
        DisplayListBuilder builder = NewBuilder();
        var translate = Matrix3x2.CreateTranslation(10f, 0f);
        var scale = Matrix3x2.CreateScale(2f);
        Assert.AreEqual(Matrix3x2.Identity, builder.CurrentTransform);

        builder.PushTransform(translate);
        Assert.AreEqual(translate, builder.CurrentTransform);
        builder.PushTransform(scale);

        // p' = p x M: the innermost matrix applies to the point first, so (1, 0) scales to (2, 0) and then moves to (12, 0).
        Assert.AreEqual(Matrix3x2.Multiply(scale, translate), builder.CurrentTransform);
        Assert.AreEqual(new Vector2(12f, 0f), Vector2.Transform(new Vector2(1f, 0f), builder.CurrentTransform));
        Assert.AreNotEqual(Vector2.Transform(new Vector2(1f, 0f), Matrix3x2.Multiply(translate, scale)), Vector2.Transform(new Vector2(1f, 0f), builder.CurrentTransform));

        builder.PopTransform();
        Assert.AreEqual(translate, builder.CurrentTransform);
        builder.PopTransform();
        Assert.AreEqual(Matrix3x2.Identity, builder.CurrentTransform);
    }

    [TestMethod]
    public void OnlyTransformScopesChangeTheCurrentTransform()
    {
        DisplayListBuilder builder = NewBuilder();
        var rotate = Matrix3x2.CreateRotation(0.5f);
        builder.PushTransform(rotate);

        builder.PushClip(new PathId(0));
        builder.PushLayer(new LayerParams(0.5f));
        builder.BeginTag(new TagId(0));
        builder.BeginArtifact(ArtifactKind.Background);
        builder.BeginElement("slide:256");
        Assert.AreEqual(rotate, builder.CurrentTransform);
        builder.PushTransform(Matrix3x2.CreateScale(3f));
        builder.PopTransform();
        builder.EndElement();
        builder.EndArtifact();
        builder.EndTag();
        builder.PopLayer();
        builder.PopClip();

        Assert.AreEqual(rotate, builder.CurrentTransform);
    }

    [TestMethod]
    public void TheMatrixOfEveryPushTransformIsStoredAsGiven()
    {
        DisplayListBuilder builder = NewBuilder();
        var first = Matrix3x2.CreateTranslation(10f, 0f);
        var second = Matrix3x2.CreateScale(2f);
        builder.PushTransform(first);
        builder.PushTransform(second);
        builder.PopTransform();
        builder.PopTransform();

        DisplayList list = builder.Build();

        Assert.AreEqual(first, list.Commands[0].AsPushTransform(list.Payloads).Transform);
        Assert.AreEqual(second, list.Commands[1].AsPushTransform(list.Payloads).Transform);
    }

    [TestMethod]
    public void UsingHelpersOpenAndCloseTheirScopesInOrder()
    {
        DisplayListBuilder builder = NewBuilder();
        var layer = new LayerParams(0.25f, BlendMode.Multiply);
        using (builder.Element("slide:256/shape:4"))
        using (builder.Artifact(ArtifactKind.Pagination))
        using (builder.Tag(new TagId(2)))
        using (builder.Transform(Matrix3x2.CreateTranslation(5f, 6f)))
        using (builder.Clip(new PathId(1), FillRule.EvenOdd, antialias: false))
        using (builder.ClipGlyphs(new GlyphRunId(3)))
        using (builder.Layer(layer))
        {
            Assert.AreEqual(7, builder.ScopeDepth);
            Assert.AreEqual(Matrix3x2.CreateTranslation(5f, 6f), builder.CurrentTransform);
        }

        Assert.AreEqual(0, builder.ScopeDepth);
        Assert.AreEqual(Matrix3x2.Identity, builder.CurrentTransform);
        DisplayList list = builder.Build();
        DisplayListAssert.HasOpcodes(
            list,
            Opcode.BeginElement,
            Opcode.BeginArtifact,
            Opcode.BeginTag,
            Opcode.PushTransform,
            Opcode.PushClip,
            Opcode.PushClipGlyphs,
            Opcode.PushLayer,
            Opcode.PopLayer,
            Opcode.PopClip,
            Opcode.PopClip,
            Opcode.PopTransform,
            Opcode.EndTag,
            Opcode.EndArtifact,
            Opcode.EndElement);

        Assert.AreEqual("slide:256/shape:4", list.Commands[0].AsBeginElement(list.Payloads).ElementRef);
        Assert.AreEqual(ArtifactKind.Pagination, list.Commands[1].AsBeginArtifact().Kind);
        Assert.AreEqual(new TagId(2), list.Commands[2].AsBeginTag().Tag);
        Assert.AreEqual(new PathId(1), list.Commands[4].AsPushClip().Path);
        Assert.AreEqual(FillRule.EvenOdd, list.Commands[4].AsPushClip().FillRule);
        Assert.IsFalse(list.Commands[4].AsPushClip().Antialias);
        Assert.AreEqual(new GlyphRunId(3), list.Commands[5].AsPushClipGlyphs().GlyphRun);
        Assert.AreEqual(layer, list.Commands[6].AsPushLayer(list.Payloads).Parameters);
    }

    [TestMethod]
    public void UsingHelpersCloseTheScopeWhenTheBodyThrows()
    {
        DisplayListBuilder builder = NewBuilder();

        try
        {
            using (builder.Transform(Matrix3x2.CreateScale(2f)))
            using (builder.Layer(new LayerParams(0.5f)))
            {
                throw new FormatException("body failed");
            }
        }
        catch (FormatException)
        {
            // The scopes closed on the way out, so the builder is usable again.
        }

        Assert.AreEqual(0, builder.ScopeDepth);
        Assert.AreEqual(Matrix3x2.Identity, builder.CurrentTransform);
        Assert.AreEqual(4, builder.Build().CommandCount);
    }

    [TestMethod]
    public void DisposingAScopeWhileAnInnerScopeIsOpenThrowsAndKeepsTheInnerScope()
    {
        DisplayListBuilder builder = NewBuilder();
        BuilderScope outer = builder.Transform(Matrix3x2.Identity);
        builder.PushLayer(new LayerParams(1f));

        InvalidOperationException exception = ThrowsOnDispose(outer);

        Assert.AreEqual(
            "The scope opened by PushTransform (command 0) cannot be closed while PushLayer (command 1) is still open; close the inner scope first.",
            exception.Message);
        Assert.AreEqual(2, builder.ScopeDepth);
        builder.PopLayer();
        outer.Dispose();
        Assert.AreEqual(0, builder.ScopeDepth);
    }

    [TestMethod]
    public void DisposingAScopeTwiceThrows()
    {
        DisplayListBuilder builder = NewBuilder();
        BuilderScope scope = builder.Tag(new TagId(0));
        scope.Dispose();

        InvalidOperationException exception = ThrowsOnDispose(scope);

        Assert.AreEqual("The scope opened by BeginTag (command 0) is already closed.", exception.Message);
        Assert.AreEqual(2, builder.CommandCount);
    }

    [TestMethod]
    public void DisposingAScopeThatWasClosedByHandThrows()
    {
        DisplayListBuilder builder = NewBuilder();
        BuilderScope scope = builder.Artifact(ArtifactKind.Background);
        builder.EndArtifact();

        InvalidOperationException exception = ThrowsOnDispose(scope);

        StringAssert.Contains(exception.Message, "already closed");
        Assert.AreEqual(2, builder.CommandCount);
    }

    [TestMethod]
    public void ADisposedScopeDoesNotCloseALaterScopeOfTheSameKind()
    {
        DisplayListBuilder builder = NewBuilder();
        BuilderScope first = builder.Tag(new TagId(0));
        first.Dispose();
        builder.BeginTag(new TagId(1));

        InvalidOperationException exception = ThrowsOnDispose(first);

        StringAssert.Contains(exception.Message, "already closed");
        Assert.AreEqual(1, builder.ScopeDepth);
    }

    [TestMethod]
    public void ADefaultScopeDoesNothing()
    {
        BuilderScope scope = default;

        scope.Dispose();
    }

    [TestMethod]
    public void BuildResetsTheBuilderAndLeavesTheFinishedListUnchanged()
    {
        DisplayListBuilder builder = NewBuilder();
        using (builder.Transform(Matrix3x2.CreateScale(2f)))
        {
        }

        DisplayList first = builder.Build();
        Assert.AreEqual(0, builder.CommandCount);
        Assert.AreEqual(Matrix3x2.Identity, builder.CurrentTransform);
        builder.BeginElement("slide:257");
        builder.EndElement();
        DisplayList second = builder.Build();

        Assert.AreEqual(2, first.CommandCount);
        Assert.AreEqual(Matrix3x2.CreateScale(2f), first.Commands[0].AsPushTransform(first.Payloads).Transform);
        Assert.AreEqual(2, second.CommandCount);
        Assert.AreEqual("slide:257", second.Commands[0].AsBeginElement(second.Payloads).ElementRef);
        Assert.AreEqual(s_page, second.PageSize);
    }

    [TestMethod]
    public void BuildCarriesThePageDescription()
    {
        var info = new PageInfo(PageKind.NotesPage, 3, "Notes 4", "en-US", "slide:259");
        var background = new ColorF(0.5f, 0.25f, 0f, 1f);
        var builder = new DisplayListBuilder(new SizeF(612f, 792f), info, background);

        DisplayList list = builder.Build();

        Assert.AreEqual(new SizeF(612f, 792f), list.PageSize);
        Assert.AreEqual(info, list.Info);
        Assert.AreEqual(background, list.Background);
        Assert.AreEqual(0, list.CommandCount);
    }

    [TestMethod]
    public void BuilderConstructorRejectsAnInvalidPage()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DisplayListBuilder(new SizeF(float.NaN, 10f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DisplayListBuilder(new SizeF(10f, -1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DisplayListBuilder(s_page, default, new ColorF(float.NaN, 0f, 0f, 1f)));
    }

    [TestMethod]
    public void RejectedArgumentsOpenNoScope()
    {
        DisplayListBuilder builder = NewBuilder();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.PushClip(new PathId(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.PushClipGlyphs(new GlyphRunId(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.BeginTag(new TagId(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.BeginArtifact((ArtifactKind)99));
        Assert.ThrowsExactly<ArgumentException>(() => builder.BeginElement(string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.BeginElement(null!));

        Assert.AreEqual(0, builder.ScopeDepth);
        Assert.AreEqual(0, builder.CommandCount);
    }

    [TestMethod]
    public void ValidateAcceptsABalancedStreamAndAnEmptyStream()
    {
        DisplayListBuilder builder = NewBuilder();
        using (builder.Layer(new LayerParams(1f)))
        using (builder.Clip(new PathId(0)))
        {
        }

        Assert.IsTrue(ScopeStack.Validate(builder.Build().Commands, out string? error));
        Assert.IsNull(error);
        Assert.IsTrue(ScopeStack.Validate([], out error));
        Assert.IsNull(error);
    }

    [TestMethod]
    public void ValidateIgnoresCommandsThatAreNotScopes()
    {
        Command[] commands =
        [
            Command.FillPath(new PathId(0), new PaintId(0), FillRule.NonZero),
            Command.Link(new PathId(0), new LinkId(0)),
        ];

        Assert.IsTrue(ScopeStack.Validate(commands, out string? error));
        Assert.IsNull(error);
    }

    [TestMethod]
    public void ValidateReportsAMismatchWithTheMessageOfTheBuilder()
    {
        Command[] commands = [Command.BeginTag(new TagId(0)), Command.PopLayer()];

        Assert.IsFalse(ScopeStack.Validate(commands, out string? error));

        Assert.AreEqual("PopLayer at command 1 does not match the innermost open scope BeginTag (command 0), which EndTag closes.", error);
    }

    [TestMethod]
    public void ValidateReportsAClosingCommandWithoutAScope()
    {
        Command[] commands = [Command.PopClip()];

        Assert.IsFalse(ScopeStack.Validate(commands, out string? error));

        Assert.AreEqual("PopClip at command 0 has no open scope to close.", error);
    }

    [TestMethod]
    public void ValidateReportsUnclosedScopesInnermostFirst()
    {
        Command[] commands = [Command.PushClipGlyphs(new GlyphRunId(0)), Command.BeginArtifact(ArtifactKind.Layout)];

        Assert.IsFalse(ScopeStack.Validate(commands, out string? error));

        Assert.AreEqual("2 scopes are still open, innermost first: BeginArtifact (command 1), PushClipGlyphs (command 0).", error);
    }

    [TestMethod]
    public void ValidateAcceptsPopClipForBothClipKinds()
    {
        Command[] commands =
        [
            Command.PushClip(new PathId(0), FillRule.NonZero, antialias: true),
            Command.PushClipGlyphs(new GlyphRunId(0)),
            Command.PopClip(),
            Command.PopClip(),
        ];

        Assert.IsTrue(ScopeStack.Validate(commands, out string? error), error);
    }

    [TestMethod]
    public void ClosingOpcodeOfRejectsAnOpcodeThatOpensNoScope()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ScopeStack.ClosingOpcodeOf(Opcode.FillPath));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ScopeStack.ClosingOpcodeOf(Opcode.PopLayer));
    }

    private static Opcode ScopeClosing(Opcode opening)
    {
        return ScopeStack.ClosingOpcodeOf(opening);
    }

    // A ref struct cannot be captured by a lambda, so the throwing call is made here.
    private static InvalidOperationException ThrowsOnDispose(BuilderScope scope)
    {
        try
        {
            scope.Dispose();
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }

        Assert.Fail("Dispose was expected to throw InvalidOperationException.");
        return null!;
    }
}
