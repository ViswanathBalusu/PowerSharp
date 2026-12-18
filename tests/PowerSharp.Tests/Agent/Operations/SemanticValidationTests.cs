// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// Semantic validation and batch aliases (T38.03.05, FR-AIX-034, FR-AIX-136, FR-AIX-137, FR-AIX-212): the validation context and its
/// error list, the target, kind, range and index helpers with their codes and pointers, and <c>as</c> and <c>$alias</c> within a batch.
/// </summary>
/// <remarks>
/// The fixture shape holds the paragraph "Hello world" (11 UTF-16 code units) and the paragraph "😀 ok" (a surrogate pair, a space and
/// "ok": 5 units); the paragraph break counts one, so the body has 11 + 1 + 5 = 17 units. The offsets below are counted by hand.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-034")]
[Requirement("FR-AIX-136")]
[Requirement("FR-AIX-137")]
[Requirement("FR-AIX-212")]
public sealed class SemanticValidationTests
{
    private sealed record Deck(Presentation Presentation, Slide Slide, TextShape Shape, string ShapeRef);

    private static Deck NewDeck()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide, "Title");
        TextBody body = shape.EnsureTextBody();
        _ = body.Paragraphs[0].AppendRun("Hello ");
        _ = body.Paragraphs[0].AppendRun("world");
        _ = body.AddParagraph().AppendRun("😀 ok");
        return new Deck(presentation, slide, shape, "slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id));
    }

    private static ValidationContext NewContext(Presentation presentation, int index = 3, BatchAliases? aliases = null)
    {
        return new ValidationContext(presentation, index, aliases, null);
    }

    private static void AssertList(IReadOnlyList<string> actual, params ReadOnlySpan<string> expected)
    {
        Assert.AreEqual(string.Join("|", expected.ToArray()), string.Join("|", actual));
    }

    private static ValidationError Single(ValidationContext context)
    {
        Assert.HasCount(1, context.Errors, string.Join(" | ", context.Errors));
        return context.Errors[0];
    }

    // ---- ValidationContext ----

    [TestMethod]
    public void Context_Report_PrefixesTheOperationPointerAndKeepsTheFields()
    {
        ValidationContext context = NewContext(NewDeck().Presentation);

        context.Report("PSA1105", "/bounds/width", "The width is negative.", "slide:1/shape:2", ["0 or more"], "-5", "Use 0 or more.");

        ValidationError error = Single(context);
        Assert.AreEqual("PSA1105", error.Code);
        Assert.AreEqual(3, error.OperationIndex);
        Assert.AreEqual("/ops/3/bounds/width", error.JsonPointer);
        Assert.AreEqual("The width is negative.", error.Message);
        Assert.AreEqual("slide:1/shape:2", error.Target);
        AssertList(error.Expected, "0 or more");
        Assert.AreEqual("-5", error.Found);
        Assert.AreEqual("Use 0 or more.", error.Hint);
        Assert.AreEqual("PSA1105 at /ops/3/bounds/width: The width is negative.", error.ToString());
        Assert.IsTrue(context.HasErrors);
        Assert.IsFalse(context.HasMoreErrors);
    }

    [TestMethod]
    public void Context_NoErrors_HasNone()
    {
        ValidationContext context = NewContext(NewDeck().Presentation);

        Assert.IsFalse(context.HasErrors);
        Assert.IsEmpty(context.Errors);
        Assert.AreSame(RefResolver.Default, context.Resolver);
        Assert.AreEqual(0, context.Aliases.Count);
    }

    [TestMethod]
    public void Context_JsonPointerFor_WholeOperationAndMember()
    {
        ValidationContext context = NewContext(NewDeck().Presentation, 12);

        Assert.AreEqual("/ops/12", context.JsonPointerFor(string.Empty));
        Assert.AreEqual("/ops/12/target", context.JsonPointerFor("/target"));
        Assert.AreEqual("/ops/12/a~1b", context.JsonPointerFor("/a~1b"));
    }

    [TestMethod]
    public void Context_Report_BadArguments_AreRejected()
    {
        ValidationContext context = NewContext(NewDeck().Presentation);

        Assert.AreEqual("code", Assert.Throws<ArgumentException>(() => context.Report("PSA38", "/x", "m")).ParamName);
        Assert.AreEqual("code", Assert.Throws<ArgumentException>(() => context.Report("PSL3801", "/x", "m")).ParamName);
        Assert.AreEqual("code", Assert.Throws<ArgumentException>(() => context.Report("PSA38x6", "/x", "m")).ParamName);
        Assert.AreEqual("message", Assert.Throws<ArgumentException>(() => context.Report("PSA3806", "/x", string.Empty)).ParamName);
        Assert.AreEqual("relativePointer", Assert.Throws<ArgumentException>(() => context.Report("PSA3806", "x", "m")).ParamName);
        Assert.AreEqual("code", Assert.Throws<ArgumentNullException>(() => context.Report(null!, "/x", "m")).ParamName);
        Assert.AreEqual("message", Assert.Throws<ArgumentNullException>(() => context.Report("PSA3806", "/x", null!)).ParamName);
        Assert.IsFalse(context.HasErrors);
    }

    [TestMethod]
    public void Context_Errors_AreCappedAt100()
    {
        ValidationContext context = NewContext(NewDeck().Presentation);

        for (int i = 0; i < ValidationContext.MaxErrors + 5; i++)
        {
            context.Report("PSA3806", "/items/" + i, "Item " + i + " is out of range.");
        }

        Assert.AreEqual(100, ValidationContext.MaxErrors);
        Assert.HasCount(100, context.Errors);
        Assert.IsTrue(context.HasMoreErrors);
        Assert.AreEqual("/ops/3/items/0", context.Errors[0].JsonPointer);
        Assert.AreEqual("/ops/3/items/99", context.Errors[99].JsonPointer);
    }

    // ---- Target existence (PSA3803) ----

    [TestMethod]
    public void TryResolveTarget_CanonicalRef_ReturnsTheNodeAndTheRef()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation);

        bool passed = context.TryResolveTarget(deck.ShapeRef, "/target", out ElementRef? reference, out object? node);

        Assert.IsTrue(passed);
        Assert.AreSame(deck.Shape, node);
        Assert.IsNotNull(reference);
        Assert.AreEqual(deck.ShapeRef, reference.ToString());
        Assert.IsFalse(context.HasErrors);
    }

    [TestMethod]
    public void TryResolveTarget_InputAliases_ReturnTheCanonicalRef()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation);

        Assert.IsTrue(context.TryResolveTarget("slide#1/shape[name=\"Title\"]", "/target", out ElementRef? byName, out object? nodeByName));
        Assert.IsTrue(context.TryResolveTarget("slide#1/shape#1", "/target", out ElementRef? byPosition, out object? nodeByPosition));

        Assert.AreEqual(deck.ShapeRef, byName.ToString());
        Assert.AreEqual(deck.ShapeRef, byPosition.ToString());
        Assert.AreSame(deck.Shape, nodeByName);
        Assert.AreSame(deck.Shape, nodeByPosition);
        Assert.IsFalse(context.HasErrors);
    }

    [TestMethod]
    public void TryResolveTarget_UnknownShape_IsPSA3803WithTheNearestAncestor()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation);
        string missing = "slide:" + Id(deck.Slide.Id) + "/shape:4000";

        bool passed = context.TryResolveTarget(missing, "/target", out ElementRef? reference, out object? node);

        Assert.IsFalse(passed);
        Assert.IsNull(reference);
        Assert.IsNull(node);
        ValidationError error = Single(context);
        Assert.AreEqual("PSA3803", error.Code);
        Assert.AreEqual("/ops/3/target", error.JsonPointer);
        Assert.AreEqual(3, error.OperationIndex);
        Assert.AreEqual(missing, error.Target);
        StringAssert.Contains(error.Message, "does not resolve");
        StringAssert.Contains(error.Message, "The nearest existing ancestor is 'slide:" + Id(deck.Slide.Id) + "'.");
        StringAssert.Contains(error.Hint, "slide:" + Id(deck.Slide.Id));
        Assert.IsNull(error.Found);
    }

    [TestMethod]
    public void TryResolveTarget_UnknownSlide_IsPSA3803()
    {
        ValidationContext context = NewContext(NewDeck().Presentation);

        Assert.IsFalse(context.TryResolveTarget("slide:9999/shape:1", "/target", out _, out _));

        Assert.AreEqual("PSA3803", Single(context).Code);
    }

    [TestMethod]
    public void TryResolveTarget_UnknownNameAlias_ListsTheClosestNames()
    {
        Deck deck = NewDeck();
        _ = AddTextShape(deck.Slide, "Title 2");
        _ = AddTextShape(deck.Slide, "Subtitle");
        _ = AddTextShape(deck.Slide, "Footer");
        ValidationContext context = NewContext(deck.Presentation);

        Assert.IsFalse(context.TryResolveTarget("slide#1/shape[name=\"Titel\"]", "/target", out _, out _));

        ValidationError error = Single(context);
        Assert.AreEqual("PSA3803", error.Code);
        Assert.HasCount(3, error.Expected);
        Assert.AreEqual("Title", error.Expected[0]);
        Assert.IsFalse(error.Message.Contains("Titel", StringComparison.Ordinal), "The message quotes the name that was asked for: " + error.Message);
    }

    [TestMethod]
    public void TryResolveTarget_PositionAlias_BeyondTheShapes_IsPSA3803()
    {
        ValidationContext context = NewContext(NewDeck().Presentation);

        Assert.IsFalse(context.TryResolveTarget("slide#1/shape#7", "/target", out _, out _));
        Assert.IsFalse(context.TryResolveTarget("slide#5", "/target", out _, out _));

        Assert.HasCount(2, context.Errors);
        Assert.IsTrue(context.Errors.All(static e => e.Code == "PSA3803"));
        StringAssert.Contains(context.Errors[0].Message, "positions are 1 to 1");
        StringAssert.Contains(context.Errors[1].Message, "The deck has 1 slide");
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public void TryResolveTarget_MissingTarget_IsPSA3803(string? target)
    {
        ValidationContext context = NewContext(NewDeck().Presentation, 0);

        Assert.IsFalse(context.TryResolveTarget(target, "/target", out _, out _));

        ValidationError error = Single(context);
        Assert.AreEqual("PSA3803", error.Code);
        Assert.AreEqual("/ops/0/target", error.JsonPointer);
        StringAssert.Contains(error.Message, "no target");
    }

    [TestMethod]
    public void TryResolveTarget_TextThatIsNotARef_IsPSA3805AndQuotesItSanitized()
    {
        ValidationContext context = NewContext(NewDeck().Presentation);

        Assert.IsFalse(context.TryResolveTarget("hello\u0007 world", "/target", out _, out _));

        ValidationError error = Single(context);
        Assert.AreEqual("PSA3805", error.Code);
        Assert.AreEqual("/ops/3/target", error.JsonPointer);
        Assert.IsFalse(error.Message.Contains('\u0007', StringComparison.Ordinal));
        Assert.IsFalse(error.Found!.Contains('\u0007', StringComparison.Ordinal));
        StringAssert.Contains(error.Message, "is not an element ref");
        Assert.HasCount(1, error.Expected);
    }

    [TestMethod]
    public void TryResolveTarget_TypedRef_ResolvesAndReportsMissing()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation);

        Assert.IsTrue(context.TryResolveTarget(ElementRef.Parse(deck.ShapeRef), "/target", out object? node));
        Assert.AreSame(deck.Shape, node);
        Assert.IsFalse(context.HasErrors);

        Assert.IsFalse(context.TryResolveTarget(ElementRef.Parse("slide:" + Id(deck.Slide.Id) + "/shape:4000"), "/target", out _));
        Assert.IsFalse(context.TryResolveTarget((ElementRef?)null, "/target", out _));

        Assert.HasCount(2, context.Errors);
        Assert.AreEqual("PSA3803", context.Errors[0].Code);
        Assert.AreEqual("PSA3803", context.Errors[1].Code);
        StringAssert.Contains(context.Errors[1].Message, "no target");
    }

    [TestMethod]
    public void TryResolveTarget_ReportsEveryProblemOfAnOperation()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation, 1);

        _ = context.TryResolveTarget("slide:9999", "/from", out _, out _);
        _ = context.TryResolveTarget(deck.ShapeRef, "/to", out _, out _);
        _ = context.TryResolveTarget("slide:" + Id(deck.Slide.Id) + "/shape:4000", "/after", out _, out _);

        Assert.HasCount(2, context.Errors);
        Assert.AreEqual("/ops/1/from", context.Errors[0].JsonPointer);
        Assert.AreEqual("/ops/1/after", context.Errors[1].JsonPointer);
    }

    // ---- Target kind (PSA3804) ----

    [TestMethod]
    public void TryResolveTarget_Kind_ReturnsTheTypedNode()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation);

        Assert.IsTrue(context.TryResolveTarget(deck.ShapeRef, "/target", out Shape? shape));
        Assert.IsTrue(context.TryResolveTarget(ElementRef.Parse(deck.ShapeRef), "/target", out TextShape? textShape));
        Assert.IsTrue(context.TryResolveTarget("slide:" + Id(deck.Slide.Id), "/slide", out Slide? slide));

        Assert.AreSame(deck.Shape, shape);
        Assert.AreSame(deck.Shape, textShape);
        Assert.AreSame(deck.Slide, slide);
        Assert.IsFalse(context.HasErrors);
    }

    [TestMethod]
    public void TryResolveTarget_Kind_WrongKind_IsPSA3804WithExpectedAndFound()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation);

        Assert.IsFalse(context.TryResolveTarget(deck.ShapeRef, "/target", out Slide? slide));

        Assert.IsNull(slide);
        ValidationError error = Single(context);
        Assert.AreEqual("PSA3804", error.Code);
        Assert.AreEqual("/ops/3/target", error.JsonPointer);
        Assert.AreEqual(deck.ShapeRef, error.Target);
        AssertList(error.Expected, "Slide");
        Assert.AreEqual("TextShape", error.Found);
        StringAssert.Contains(error.Message, "The target '" + deck.ShapeRef + "' is a shape (TextShape), but the operation needs a Slide.");
        StringAssert.Contains(error.Hint, "Slide");
    }

    [TestMethod]
    public void TryResolveTarget_Kind_WrongKind_UsesTheCallersHint()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation);

        Assert.IsFalse(context.TryResolveTarget(deck.ShapeRef, "/target", out Slide? _, "Use setCells with target " + deck.ShapeRef + "."));
        Assert.IsFalse(context.TryResolveTarget(ElementRef.Parse(deck.ShapeRef), "/target", out Slide? _, "Use setCells."));

        Assert.AreEqual("Use setCells with target " + deck.ShapeRef + ".", context.Errors[0].Hint);
        Assert.AreEqual("Use setCells.", context.Errors[1].Hint);
        Assert.IsTrue(context.Errors.All(static e => e.Code == "PSA3804"));
    }

    [TestMethod]
    public void TryResolveTarget_Kind_MissingTarget_IsPSA3803NotPSA3804()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation);

        Assert.IsFalse(context.TryResolveTarget("slide:" + Id(deck.Slide.Id) + "/shape:4000", "/target", out Shape? _));
        Assert.IsFalse(context.TryResolveTarget((ElementRef?)null, "/target", out Shape? _));

        Assert.IsTrue(context.Errors.All(static e => e.Code == "PSA3803"));
    }

    // ---- Text refs and ranges ----

    [TestMethod]
    public void TryResolveTarget_TextRange_InsideTheText_Passes()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation);

        Assert.IsTrue(context.TryResolveTarget(deck.ShapeRef + "/text@0..5", "/target", out ElementRef? reference, out _));
        Assert.IsTrue(context.TryResolveTarget(deck.ShapeRef + "/text@0..17", "/target", out _, out _));

        Assert.AreEqual(deck.ShapeRef + "/text@0..5", reference.ToString());
        Assert.IsFalse(context.HasErrors);
    }

    [TestMethod]
    public void TryResolveTarget_TextRange_BeyondTheText_IsPSA3806WithTheValidLength()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation);

        Assert.IsFalse(context.TryResolveTarget(deck.ShapeRef + "/text@0..40", "/target", out _, out _));

        ValidationError error = Single(context);
        Assert.AreEqual("PSA3806", error.Code);
        Assert.AreEqual("/ops/3/target", error.JsonPointer);
        AssertList(error.Expected, "0..17");
        Assert.AreEqual("@0..40", error.Found);
        StringAssert.Contains(error.Hint, "17 UTF-16 code units");
    }

    [TestMethod]
    public void TryResolveTarget_TextRange_SplittingASurrogatePair_IsPSA3806()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation);

        // Body offsets: "Hello world" is 0 to 11, the paragraph break is 11, the emoji is 12 to 14; 13 is inside the pair.
        Assert.IsFalse(context.TryResolveTarget(deck.ShapeRef + "/text@12..13", "/target", out _, out _));

        ValidationError error = Single(context);
        Assert.AreEqual("PSA3806", error.Code);
        AssertList(error.Expected, "0..17");
    }

    [TestMethod]
    public void TryResolveTarget_RangeOnAShape_IsPSA3804()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation);

        Assert.IsFalse(context.TryResolveTarget(deck.ShapeRef + "@0..2", "/target", out _, out _));

        ValidationError error = Single(context);
        Assert.AreEqual("PSA3804", error.Code);
        StringAssert.Contains(error.Hint, "text");
    }

    [TestMethod]
    public void TryResolveText_ReturnsTheTargetOrReportsTheKind()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation);

        Assert.IsTrue(context.TryResolveText(deck.ShapeRef + "/text/para:1", "/target", out TextRefTarget? paragraph));
        Assert.AreEqual(TextRefKind.Paragraph, paragraph.Kind);
        Assert.IsFalse(context.HasErrors);

        Assert.IsFalse(context.TryResolveText(deck.ShapeRef, "/target", out TextRefTarget? notText));
        Assert.IsNull(notText);
        Assert.IsFalse(context.TryResolveText(deck.ShapeRef + "/text/para:9", "/target", out _));
        Assert.IsFalse(context.TryResolveText(deck.ShapeRef + "/text@0..99", "/target", out _));

        Assert.HasCount(3, context.Errors);
        Assert.AreEqual("PSA3804", context.Errors[0].Code);
        Assert.AreEqual("PSA3803", context.Errors[1].Code);
        Assert.AreEqual("PSA3806", context.Errors[2].Code);
    }

    // ---- Ranges (PSA3806, FR-AIX-212) ----

    [TestMethod]
    public void CheckRange_Integers_InAndOutOfRange()
    {
        ValidationContext context = NewContext(NewDeck().Presentation);

        Assert.IsTrue(context.CheckRange(0, 0, 100, "/value"));
        Assert.IsTrue(context.CheckRange(100, 0, 100, "/value"));
        Assert.IsTrue(context.CheckRange(5, 0, null, "/value"));
        Assert.IsTrue(context.CheckRange(5, null, 9, "/value"));
        Assert.IsTrue(context.CheckRange(-70000, null, null, "/value"));
        Assert.IsFalse(context.HasErrors);

        Assert.IsFalse(context.CheckRange(101, 0, 100, "/size"));
        Assert.IsFalse(context.CheckRange(-1, 0, null, "/count"));
        Assert.IsFalse(context.CheckRange(10, null, 9, "/count"));

        Assert.HasCount(3, context.Errors);
        ValidationError between = context.Errors[0];
        Assert.AreEqual("PSA3806", between.Code);
        Assert.AreEqual("/ops/3/size", between.JsonPointer);
        AssertList(between.Expected, "0..100");
        Assert.AreEqual("101", between.Found);
        Assert.AreEqual("The value 101 at /ops/3/size is out of range; it must be between 0 and 100.", between.Message);
        Assert.AreEqual("Use a value that is between 0 and 100.", between.Hint);
        AssertList(context.Errors[1].Expected, "at least 0");
        Assert.AreEqual("-1", context.Errors[1].Found);
        AssertList(context.Errors[2].Expected, "at most 9");
    }

    [TestMethod]
    public void CheckRange_Doubles_RejectNaNAndFormatInvariantly()
    {
        ValidationContext context = NewContext(NewDeck().Presentation);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            comma.NumberFormat.NumberDecimalSeparator = ",";
            CultureInfo.CurrentCulture = comma;

            Assert.IsTrue(context.CheckRange(0.5, 0.0, 1.0, "/ratio"));
            Assert.IsFalse(context.CheckRange(1.5, 0.0, 1.0, "/ratio"));
            Assert.IsFalse(context.CheckRange(double.NaN, 0.0, 1.0, "/ratio"));
            Assert.IsFalse(context.CheckRange(double.NaN, null, null, "/ratio"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        Assert.HasCount(3, context.Errors);
        Assert.AreEqual("1.5", context.Errors[0].Found);
        AssertList(context.Errors[0].Expected, "0..1");
        Assert.AreEqual("NaN", context.Errors[1].Found);
        StringAssert.Contains(context.Errors[2].Message, "a finite number");
    }

    [TestMethod]
    public void CheckRange_NegativeWidthOfBounds_PointsAtTheMember()
    {
        ValidationContext context = NewContext(NewDeck().Presentation);

        Assert.IsTrue(context.CheckRange(new Length(914_400), Length.Zero, null, "/bounds/height"));
        Assert.IsFalse(context.CheckRange(new Length(-1), Length.Zero, null, "/bounds/width"));

        ValidationError error = Single(context);
        Assert.AreEqual("PSA3806", error.Code);
        Assert.AreEqual("/ops/3/bounds/width", error.JsonPointer);
        Assert.AreEqual("-1 EMU", error.Found);
        AssertList(error.Expected, "at least 0 EMU");
        Assert.AreEqual("The value -1 EMU at /ops/3/bounds/width is out of range; it must be at least 0 EMU.", error.Message);
    }

    [TestMethod]
    public void CheckRange_Length_WithMaximum()
    {
        ValidationContext context = NewContext(NewDeck().Presentation);

        Assert.IsTrue(context.CheckRange(new Length(10), new Length(0), new Length(10), "/x"));
        Assert.IsFalse(context.CheckRange(new Length(11), new Length(0), new Length(10), "/x"));
        Assert.IsFalse(context.CheckRange(new Length(11), null, new Length(10), "/x"));

        AssertList(context.Errors[0].Expected, "0 EMU..10 EMU");
        AssertList(context.Errors[1].Expected, "at most 10 EMU");
    }

    [TestMethod]
    public void CheckIndex_ExistingItemsAndInsertionPositions()
    {
        ValidationContext context = NewContext(NewDeck().Presentation);

        Assert.IsTrue(context.CheckIndex(0, 3, false, "/index"));
        Assert.IsTrue(context.CheckIndex(2, 3, false, "/index"));
        Assert.IsTrue(context.CheckIndex(3, 3, true, "/position"));
        Assert.IsTrue(context.CheckIndex(0, 0, true, "/position"));
        Assert.IsFalse(context.HasErrors);

        Assert.IsFalse(context.CheckIndex(3, 3, false, "/index"));
        Assert.IsFalse(context.CheckIndex(-1, 3, false, "/index"));
        Assert.IsFalse(context.CheckIndex(4, 3, true, "/position"));

        Assert.HasCount(3, context.Errors);
        AssertList(context.Errors[0].Expected, "0..2");
        Assert.AreEqual("3", context.Errors[0].Found);
        AssertList(context.Errors[1].Expected, "0..2");
        AssertList(context.Errors[2].Expected, "0..3");
        Assert.AreEqual("/ops/3/position", context.Errors[2].JsonPointer);
        Assert.IsTrue(context.Errors.All(static e => e.Code == "PSA3806"));
    }

    [TestMethod]
    public void CheckIndex_EmptyCollection_SaysThereIsNothingToAddress()
    {
        ValidationContext context = NewContext(NewDeck().Presentation);

        Assert.IsFalse(context.CheckIndex(0, 0, false, "/index"));

        ValidationError error = Single(context);
        Assert.AreEqual("PSA3806", error.Code);
        StringAssert.Contains(error.Message, "the collection is empty");
        Assert.AreEqual("0", error.Found);
        Assert.AreEqual("count", Assert.Throws<ArgumentOutOfRangeException>(() => context.CheckIndex(0, -1, false, "/index")).ParamName);
    }

    // ---- Batch aliases (PSA3810) ----

    [TestMethod]
    [DataRow("a", true)]
    [DataRow("_", true)]
    [DataRow("title-1", true)]
    [DataRow("Box_2", true)]
    [DataRow("", false)]
    [DataRow("1a", false)]
    [DataRow("-a", false)]
    [DataRow("a b", false)]
    [DataRow("a/b", false)]
    [DataRow("a@1", false)]
    [DataRow("$a", false)]
    [DataRow("é", false)]
    [DataRow("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", true)]
    [DataRow("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", false)]
    public void BatchAliases_IsValidName_FollowsTheGrammar(string name, bool valid)
    {
        Assert.AreEqual(valid, BatchAliases.IsValidName(name));
    }

    [TestMethod]
    public void BatchAliases_IsValidName_NullIsInvalid_AndIsAliasRefLooksAtTheDollar()
    {
        Assert.IsFalse(BatchAliases.IsValidName(null));
        Assert.IsTrue(BatchAliases.IsAliasRef("$a/text"));
        Assert.IsTrue(BatchAliases.IsAliasRef("$"));
        Assert.IsFalse(BatchAliases.IsAliasRef("slide:1"));
        Assert.IsFalse(BatchAliases.IsAliasRef(string.Empty));
        Assert.IsFalse(BatchAliases.IsAliasRef(null));
        Assert.AreEqual(64, BatchAliases.MaxNameLength);
    }

    [TestMethod]
    public void BatchAliases_Declare_KeepsDeclarationOrder()
    {
        var aliases = new BatchAliases();

        Assert.IsNull(aliases.Declare("title", 0));
        Assert.IsNull(aliases.Declare("body", 2));

        Assert.AreEqual(2, aliases.Count);
        AssertList(aliases.Names, "title", "body");
        Assert.IsTrue(aliases.IsDeclared("title"));
        Assert.IsFalse(aliases.IsDeclared("Title"));
        Assert.IsFalse(aliases.TryGetRef("title", out ElementRef? reference));
        Assert.IsNull(reference);
    }

    [TestMethod]
    public void BatchAliases_Declare_InvalidName_IsPSA3810AtTheAsMember()
    {
        var aliases = new BatchAliases();

        ValidationError? error = aliases.Declare("my box", 4);

        Assert.IsNotNull(error);
        Assert.AreEqual("PSA3810", error.Code);
        Assert.AreEqual("/ops/4/as", error.JsonPointer);
        Assert.AreEqual(4, error.OperationIndex);
        Assert.AreEqual("my box", error.Found);
        StringAssert.Contains(error.Message, "'my box' of operation 4 is not valid");
        Assert.AreEqual(0, aliases.Count);
        Assert.IsFalse(aliases.IsDeclared("my box"));
    }

    [TestMethod]
    public void BatchAliases_Declare_NameWithDollar_HintsToDropIt()
    {
        var aliases = new BatchAliases();

        ValidationError? error = aliases.Declare("$box", 1);

        Assert.IsNotNull(error);
        Assert.AreEqual("PSA3810", error.Code);
        StringAssert.Contains(error.Hint, "without the '$'");
        StringAssert.Contains(error.Hint, "'$box'");
    }

    [TestMethod]
    public void BatchAliases_Declare_Duplicate_IsPSA3810NamingTheFirstOperation()
    {
        var aliases = new BatchAliases();
        Assert.IsNull(aliases.Declare("box", 1));

        ValidationError? error = aliases.Declare("box", 5);

        Assert.IsNotNull(error);
        Assert.AreEqual("PSA3810", error.Code);
        Assert.AreEqual("/ops/5/as", error.JsonPointer);
        Assert.AreEqual("box", error.Found);
        StringAssert.Contains(error.Message, "already declared by operation 1");
        Assert.AreEqual(1, aliases.Count);
        Assert.IsNull(aliases.Declare("Box", 6), "Names are case-sensitive.");
    }

    [TestMethod]
    public void BatchAliases_Declare_BadArguments_AreRejected()
    {
        var aliases = new BatchAliases();

        Assert.AreEqual("alias", Assert.Throws<ArgumentNullException>(() => aliases.Declare(null!, 0)).ParamName);
        Assert.AreEqual("operationIndex", Assert.Throws<ArgumentOutOfRangeException>(() => aliases.Declare("a", -1)).ParamName);
    }

    [TestMethod]
    public void BatchAliases_Bind_ThenExpand_ReplacesTheScope()
    {
        var aliases = new BatchAliases();
        Assert.IsNull(aliases.Declare("box", 0));
        aliases.Bind("box", ElementRef.Parse("slide:257/shape:4"));

        Assert.IsTrue(aliases.TryGetRef("box", out ElementRef? bound));
        Assert.AreEqual("slide:257/shape:4", bound.ToString());
        Assert.IsNull(aliases.Expand("$box", 1, "/ops/1/target", out string whole));
        Assert.IsNull(aliases.Expand("$box/text", 1, "/ops/1/target", out string text));
        Assert.IsNull(aliases.Expand("$box/text/para:1", 7, "/ops/7/target", out string paragraph));
        Assert.IsNull(aliases.Expand("$box/text@0..5", 1, "/ops/1/target", out string range));
        Assert.IsNull(aliases.Expand("$box@0..5", 1, "/ops/1/target", out string bare));

        Assert.AreEqual("slide:257/shape:4", whole);
        Assert.AreEqual("slide:257/shape:4/text", text);
        Assert.AreEqual("slide:257/shape:4/text/para:1", paragraph);
        Assert.AreEqual("slide:257/shape:4/text@0..5", range);
        Assert.AreEqual("slide:257/shape:4@0..5", bare);
    }

    [TestMethod]
    public void BatchAliases_Expand_TextWithoutAlias_IsReturnedUnchanged()
    {
        var aliases = new BatchAliases();

        Assert.IsNull(aliases.Expand("slide:1/shape:2", 0, "/ops/0/target", out string text));
        Assert.IsNull(aliases.Expand("slide#1/shape#1", 0, "/ops/0/target", out string input));
        Assert.IsNull(aliases.Expand(string.Empty, 0, "/ops/0/target", out string empty));

        Assert.AreEqual("slide:1/shape:2", text);
        Assert.AreEqual("slide#1/shape#1", input);
        Assert.AreEqual(string.Empty, empty);
    }

    [TestMethod]
    public void BatchAliases_Expand_UnknownAlias_IsPSA3810WithTheClosestDeclaredNames()
    {
        var aliases = new BatchAliases();
        Assert.IsNull(aliases.Declare("title", 0));
        Assert.IsNull(aliases.Declare("body", 1));
        Assert.IsNull(aliases.Declare("footer", 2));
        Assert.IsNull(aliases.Declare("notes", 3));
        aliases.Bind("title", ElementRef.Parse("slide:1/shape:1"));
        aliases.Bind("body", ElementRef.Parse("slide:1/shape:2"));
        aliases.Bind("footer", ElementRef.Parse("slide:1/shape:3"));
        aliases.Bind("notes", ElementRef.Parse("slide:1/shape:4"));

        ValidationError? error = aliases.Expand("$titel/text", 9, "/ops/9/target", out string expanded);

        Assert.IsNotNull(error);
        Assert.AreEqual("$titel/text", expanded);
        Assert.AreEqual("PSA3810", error.Code);
        Assert.AreEqual("/ops/9/target", error.JsonPointer);
        Assert.AreEqual(9, error.OperationIndex);
        Assert.AreEqual("titel", error.Found);
        Assert.HasCount(3, error.Expected);
        Assert.AreEqual("title", error.Expected[0]);
        StringAssert.Contains(error.Message, "The alias '$titel' is unknown");
        StringAssert.Contains(error.Message, "The closest declared aliases are '$title'");
    }

    [TestMethod]
    public void BatchAliases_Expand_UnknownAlias_WithNoDeclarations_SaysSo()
    {
        var aliases = new BatchAliases();

        ValidationError? error = aliases.Expand("$box", 0, "/ops/0/target", out _);

        Assert.IsNotNull(error);
        Assert.AreEqual("PSA3810", error.Code);
        Assert.IsEmpty(error.Expected);
        StringAssert.Contains(error.Message, "No operation before this one declares an alias.");
    }

    [TestMethod]
    public void BatchAliases_Expand_AliasOfALaterOrTheSameOperation_IsPSA3810()
    {
        var aliases = new BatchAliases();
        Assert.IsNull(aliases.Declare("later", 5));
        Assert.IsNull(aliases.Declare("self", 2));

        ValidationError? later = aliases.Expand("$later", 3, "/ops/3/target", out _);
        ValidationError? self = aliases.Expand("$self/text", 2, "/ops/2/target", out _);

        Assert.IsNotNull(later);
        Assert.IsNotNull(self);
        Assert.AreEqual("PSA3810", later.Code);
        Assert.AreEqual("PSA3810", self.Code);
        StringAssert.Contains(later.Message, "declared by operation 5, which is not before operation 3");
        StringAssert.Contains(self.Message, "declared by operation 2, which is not before operation 2");
    }

    [TestMethod]
    public void BatchAliases_Expand_AliasThatWasNeverBound_IsPSA3810()
    {
        var aliases = new BatchAliases();
        Assert.IsNull(aliases.Declare("nothing", 0));

        ValidationError? error = aliases.Expand("$nothing", 1, "/ops/1/target", out _);

        Assert.IsNotNull(error);
        Assert.AreEqual("PSA3810", error.Code);
        StringAssert.Contains(error.Message, "created or changed no element");
    }

    [TestMethod]
    [DataRow("$")]
    [DataRow("$/text")]
    [DataRow("$1a/text")]
    [DataRow("$a b/text")]
    [DataRow("$é")]
    public void BatchAliases_Expand_MalformedAliasRef_IsPSA3810(string text)
    {
        var aliases = new BatchAliases();

        ValidationError? error = aliases.Expand(text, 4, "/ops/4/target", out string expanded);

        Assert.IsNotNull(error);
        Assert.AreEqual("PSA3810", error.Code);
        Assert.AreEqual(text, expanded);
        StringAssert.Contains(error.Message, "does not start with a valid alias");
    }

    [TestMethod]
    public void BatchAliases_Bind_FromApplyContext_PrefersCreatedThenChanged()
    {
        Deck deck = NewDeck();
        var aliases = new BatchAliases();
        Assert.IsNull(aliases.Declare("made", 0));
        Assert.IsNull(aliases.Declare("edited", 1));
        Assert.IsNull(aliases.Declare("removed", 2));
        Assert.IsNull(aliases.Declare("idle", 3));
        var created = ElementRef.Parse("slide:1/shape:10");
        var changed = ElementRef.Parse("slide:1/shape:11");
        var made = new ApplyContext(deck.Presentation, 0);
        made.ReportChanged(changed);
        made.ReportCreated(created);
        var edited = new ApplyContext(deck.Presentation, 1);
        edited.ReportChanged(changed);
        var removed = new ApplyContext(deck.Presentation, 2);
        removed.ReportDeleted(created);

        Assert.IsTrue(aliases.Bind("made", made));
        Assert.IsTrue(aliases.Bind("edited", edited));
        Assert.IsFalse(aliases.Bind("removed", removed));
        Assert.IsFalse(aliases.Bind("idle", new ApplyContext(deck.Presentation, 3)));

        Assert.IsTrue(aliases.TryGetRef("made", out ElementRef? madeRef));
        Assert.AreEqual("slide:1/shape:10", madeRef.ToString());
        Assert.IsTrue(aliases.TryGetRef("edited", out ElementRef? editedRef));
        Assert.AreEqual("slide:1/shape:11", editedRef.ToString());
        Assert.IsFalse(aliases.TryGetRef("removed", out _));
        Assert.IsFalse(aliases.TryGetRef("idle", out _));
    }

    [TestMethod]
    public void BatchAliases_Bind_MisuseIsRejected()
    {
        var aliases = new BatchAliases();
        Assert.IsNull(aliases.Declare("box", 0));
        var reference = ElementRef.Parse("slide:1/shape:1");
        aliases.Bind("box", reference);

        Assert.AreEqual("alias", Assert.Throws<ArgumentException>(() => aliases.Bind("other", reference)).ParamName);
        Assert.AreEqual("alias", Assert.Throws<ArgumentException>(() => aliases.Bind("other", new ApplyContext(NewDeck().Presentation, 0))).ParamName);
        Assert.Throws<InvalidOperationException>(() => aliases.Bind("box", reference));
        Assert.AreEqual("alias", Assert.Throws<ArgumentNullException>(() => aliases.Bind(null!, reference)).ParamName);
        Assert.AreEqual("reference", Assert.Throws<ArgumentNullException>(() => aliases.Bind("box", (ElementRef)null!)).ParamName);
        Assert.AreEqual("applied", Assert.Throws<ArgumentNullException>(() => aliases.Bind("box", (ApplyContext)null!)).ParamName);
        Assert.AreEqual("alias", Assert.Throws<ArgumentNullException>(() => aliases.IsDeclared(null!)).ParamName);
    }

    // ---- Aliases through the context, and alias chains over a simulated batch (FR-AIX-136, FR-AIX-137) ----

    [TestMethod]
    public void TryResolveTarget_AliasRef_ResolvesAgainstTheStateEarlierOperationsLeft()
    {
        Deck deck = NewDeck();
        var aliases = new BatchAliases();
        Assert.IsNull(aliases.Declare("box", 0));
        TextShape created = AddTextShape(deck.Slide, "Created");
        _ = created.EnsureTextBody().Paragraphs[0].AppendRun("abc");
        aliases.Bind("box", ElementRef.Of(created));
        ValidationContext context = NewContext(deck.Presentation, 1, aliases);

        Assert.IsTrue(context.TryResolveTarget("$box", "/target", out ElementRef? reference, out object? node));
        Assert.AreSame(created, node);
        Assert.AreEqual(ElementRef.Of(created).ToString(), reference.ToString());
        Assert.IsTrue(context.TryResolveTarget("$box/text@0..3", "/target", out ElementRef? ranged, out _));
        Assert.AreEqual(ElementRef.Of(created) + "/text@0..3", ranged.ToString());
        Assert.IsTrue(context.TryResolveTarget("$box", "/target", out TextShape? typed, "hint"));
        Assert.IsFalse(context.TryResolveTarget("$box/text@0..9", "/target", out _, out _));

        Assert.AreSame(created, typed);
        Assert.AreEqual("PSA3806", Single(context).Code);
    }

    [TestMethod]
    public void TryResolveTarget_AliasRef_Errors_AreReportedAtTheMember()
    {
        Deck deck = NewDeck();
        ValidationContext context = NewContext(deck.Presentation, 2);

        Assert.IsFalse(context.TryResolveTarget("$missing/text", "/target", out _, out _));
        Assert.IsFalse(context.TryResolveTarget("$missing", "/target", out Shape? _));
        Assert.IsFalse(context.TryResolveTarget("$a b", "/items/0", out _, out _));

        Assert.HasCount(3, context.Errors);
        Assert.IsTrue(context.Errors.All(static e => e.Code == "PSA3810"));
        Assert.AreEqual("/ops/2/target", context.Errors[0].JsonPointer);
        Assert.AreEqual("/ops/2/items/0", context.Errors[2].JsonPointer);
        Assert.IsTrue(context.Errors.All(static e => e.OperationIndex == 2));
    }

    [TestMethod]
    public void TryResolveTarget_AliasRef_ToAnElementThatWasDeleted_IsPSA3803()
    {
        Deck deck = NewDeck();
        var aliases = new BatchAliases();
        Assert.IsNull(aliases.Declare("gone", 0));
        TextShape shape = AddTextShape(deck.Slide, "Temporary");
        var reference = ElementRef.Of(shape);
        aliases.Bind("gone", reference);
        _ = deck.Slide.Shapes.Shapes.Remove(shape);
        ValidationContext context = NewContext(deck.Presentation, 1, aliases);

        Assert.IsFalse(context.TryResolveTarget("$gone/text", "/target", out _, out _));

        ValidationError error = Single(context);
        Assert.AreEqual("PSA3803", error.Code);
        Assert.AreEqual(reference + "/text", error.Target);
    }

    private sealed record BatchStep(string? As, string? Target, bool Create);

    // A stand-in for the engine of T38.03.07: declare the alias, validate against the state so far, apply, bind what the applier reported.
    private static List<ValidationError> RunBatch(Deck deck, params BatchStep[] steps)
    {
        var errors = new List<ValidationError>();
        var aliases = new BatchAliases();
        for (int k = 0; k < steps.Length; k++)
        {
            BatchStep step = steps[k];
            bool declared = false;
            if (step.As is not null)
            {
                ValidationError? declaration = aliases.Declare(step.As, k);
                if (declaration is not null)
                {
                    errors.Add(declaration);
                    continue;
                }

                declared = true;
            }

            var context = new ValidationContext(deck.Presentation, k, aliases, null);
            ElementRef? target = null;
            if (step.Target is not null)
            {
                _ = context.TryResolveTarget(step.Target, "/target", out target, out _);
            }

            errors.AddRange(context.Errors);
            if (context.HasErrors)
            {
                continue;
            }

            var applied = new ApplyContext(deck.Presentation, k);
            if (step.Create)
            {
                TextShape shape = AddTextShape(deck.Slide, "Made by operation " + k);
                _ = shape.EnsureTextBody().Paragraphs[0].AppendRun("created text");
                applied.ReportCreated(ElementRef.Of(shape));
            }
            else
            {
                applied.ReportChanged(target!);
            }

            if (declared)
            {
                _ = aliases.Bind(step.As!, applied);
            }
        }

        return errors;
    }

    [TestMethod]
    public void AliasChain_LaterOperationsTargetWhatEarlierOnesCreated()
    {
        Deck deck = NewDeck();
        string slide = "slide:" + Id(deck.Slide.Id);

        List<ValidationError> errors = RunBatch(
            deck,
            new BatchStep("first", null, Create: true),
            new BatchStep("second", "$first/text", Create: false),
            new BatchStep("third", "$second", Create: false),
            new BatchStep(null, "$third@8..12", Create: false),
            new BatchStep("fourth", slide, Create: false),
            new BatchStep(null, "$fourth/shape#1", Create: false));

        Assert.IsEmpty(errors, string.Join(" | ", errors));
    }

    [TestMethod]
    public void AliasChain_ErrorsPointAtTheOperationThatUsesTheAlias()
    {
        Deck deck = NewDeck();

        List<ValidationError> errors = RunBatch(
            deck,
            new BatchStep("box", null, Create: true),
            new BatchStep(null, "$bx/text", Create: false),
            new BatchStep("box", null, Create: true),
            new BatchStep("bad name", null, Create: true),
            new BatchStep(null, "$box/text@0..400", Create: false),
            new BatchStep(null, "$later", Create: false),
            new BatchStep("later", null, Create: true));

        Assert.HasCount(5, errors, string.Join(" | ", errors));
        Assert.AreEqual("PSA3810", errors[0].Code);
        Assert.AreEqual("/ops/1/target", errors[0].JsonPointer);
        Assert.AreEqual("box", errors[0].Expected[0]);
        Assert.AreEqual("PSA3810", errors[1].Code);
        Assert.AreEqual("/ops/2/as", errors[1].JsonPointer);
        StringAssert.Contains(errors[1].Message, "already declared by operation 0");
        Assert.AreEqual("PSA3810", errors[2].Code);
        Assert.AreEqual("/ops/3/as", errors[2].JsonPointer);
        Assert.AreEqual("PSA3806", errors[3].Code);
        Assert.AreEqual("/ops/4/target", errors[3].JsonPointer);
        AssertList(errors[3].Expected, "0..12");
        Assert.AreEqual("PSA3810", errors[4].Code);
        Assert.AreEqual("/ops/5/target", errors[4].JsonPointer);
    }

    [TestMethod]
    public void AliasChain_ADeclaredButUnboundAliasCannotBeUsed()
    {
        Deck deck = NewDeck();

        // Operation 0 targets a ref that does not exist, so it is not applied and its alias stays unbound.
        List<ValidationError> errors = RunBatch(
            deck,
            new BatchStep("ghost", "slide:" + Id(deck.Slide.Id) + "/shape:4000", Create: false),
            new BatchStep(null, "$ghost/text", Create: false));

        Assert.HasCount(2, errors, string.Join(" | ", errors));
        Assert.AreEqual("PSA3803", errors[0].Code);
        Assert.AreEqual("PSA3810", errors[1].Code);
        StringAssert.Contains(errors[1].Message, "created or changed no element");
    }

    [TestMethod]
    public void NullArguments_AreRejected()
    {
        ValidationContext context = NewContext(NewDeck().Presentation);

        Assert.AreEqual("context", Assert.Throws<ArgumentNullException>(() => CommonChecks.TryResolveTarget(null!, "slide:1", "/target", out ElementRef? _, out object? _)).ParamName);
        Assert.AreEqual("relativePointer", Assert.Throws<ArgumentNullException>(() => context.TryResolveTarget("slide:1", null!, out ElementRef? _, out object? _)).ParamName);
        Assert.AreEqual("context", Assert.Throws<ArgumentNullException>(() => CommonChecks.CheckRange(null!, 1, 0, 2, "/x")).ParamName);
        Assert.AreEqual("relativePointer", Assert.Throws<ArgumentNullException>(() => context.CheckRange(1, 0, 2, null!)).ParamName);
        Assert.AreEqual("text", Assert.Throws<ArgumentNullException>(() => new BatchAliases().Expand(null!, 0, "/x", out _)).ParamName);
        Assert.AreEqual("jsonPointer", Assert.Throws<ArgumentNullException>(() => new BatchAliases().Expand("$a", 0, null!, out _)).ParamName);
        Assert.AreEqual("relativePointer", Assert.Throws<ArgumentNullException>(() => context.JsonPointerFor(null!)).ParamName);
        Assert.AreEqual("relativePointer", Assert.Throws<ArgumentException>(() => context.JsonPointerFor("target")).ParamName);
    }
}
