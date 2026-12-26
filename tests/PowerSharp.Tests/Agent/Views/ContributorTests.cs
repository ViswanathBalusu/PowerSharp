// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Refs;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>
/// The DeckView contracts and contributor framework (T38.02.01): fake core contributors for the deck, the slides and the text bodies and
/// a fake area contributor for shapes, registered explicitly, add fields per node kind and detail level with static names; the tests check
/// where each field appears at each level, the field order, the JSON form, the registration checks and the misuse of the builder.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-010")]
[Requirement("FR-AIX-110")]
public sealed class ContributorTests
{
    // A field that another registered contributor declares, for the misuse test.
    private static readonly DeckViewField s_foreign = new("foreign", DetailLevel.Content);

    // Value fields by level, registration and declaration (name and zone at Content, bounds, fill, then tags and audit at Full).
    private static readonly string[] s_shapeOrder = ["name", "zone", "bounds", "fill", "tags", "audit"];

    private static readonly string[] s_probeAnswers = ["outline:True", "full:False", "set:False"];

    // ---- Fixtures ----

    private static string Id(uint id)
    {
        return id.ToString(CultureInfo.InvariantCulture);
    }

    private static (Presentation Presentation, Slide First, Slide Second, RefFixtures.TextShape Title, RefFixtures.TextShape Body) NewDeck()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        Slide first = RefFixtures.AddSlide(presentation);
        Slide second = RefFixtures.AddSlide(presentation);
        RefFixtures.TextShape title = RefFixtures.AddTextShape(first, "Title 1");
        RefFixtures.TextShape body = RefFixtures.AddTextShape(first, "Body");
        _ = body.EnsureTextBody();
        return (presentation, first, second, title, body);
    }

    private static DeckViewContributors CoreAndArea(params IDeckViewContributor[] extra)
    {
        return new DeckViewContributors([new DeckFake(), new SlideFake(), new TextBodyFake(), new ShapeAreaFake(), .. extra]);
    }

    private static DeckViewNode Describe(DeckViewContributors contributors, Presentation presentation, DetailLevel detail, Func<object, ElementRef, bool>? include = null)
    {
        return contributors.Describe(presentation, detail, RefResolver.Default, include);
    }

    private static DeckViewNode ShapeNode(DeckViewNode deck, int slide, int shape)
    {
        return deck["slides"].AsArray()[slide].AsNode()["shapes"].AsArray()[shape].AsNode();
    }

    private static string[] Names(DeckViewNode node)
    {
        return [.. node.Fields.Select(static field => field.Key.Name)];
    }

    // ---- Field placement per detail level ----

    [TestMethod]
    [DataRow(DetailLevel.Outline, new string[] { "title", "slideCount", "slides" }, new string[] { "index" }, null)]
    [DataRow(DetailLevel.Content, new string[] { "title", "slideCount", "slides" }, new string[] { "index", "shapes" }, new string[] { "name" })]
    [DataRow(DetailLevel.Layout, new string[] { "title", "slideCount", "slides" }, new string[] { "index", "shapes" }, new string[] { "name", "bounds" })]
    [DataRow(DetailLevel.Style, new string[] { "title", "slideCount", "slides" }, new string[] { "index", "shapes" }, new string[] { "name", "bounds", "fill" })]
    [DataRow(DetailLevel.Full, new string[] { "title", "slideCount", "slides" }, new string[] { "index", "shapes" }, new string[] { "name", "bounds", "fill", "tags" })]
    public void Describe_PlacesEachFieldFromItsDeclaredLevelOn(DetailLevel detail, string[] deckFields, string[] slideFields, string[]? shapeFields)
    {
        (Presentation presentation, _, _, _, _) = NewDeck();

        DeckViewNode deck = Describe(CoreAndArea(), presentation, detail);

        CollectionAssert.AreEqual(deckFields, Names(deck));
        DeckViewNode slide = deck["slides"].AsArray()[0].AsNode();
        CollectionAssert.AreEqual(slideFields, Names(slide));
        if (shapeFields is null)
        {
            Assert.IsFalse(slide.TryGetField("shapes", out _));
        }
        else
        {
            // The title shape has no text body; the body shape adds the text child of the TextShape contributor at Content.
            CollectionAssert.AreEqual(shapeFields, Names(ShapeNode(deck, 0, 0)));
            CollectionAssert.AreEqual(shapeFields.Append("text").ToArray(), Names(ShapeNode(deck, 0, 1)));
        }
    }

    [TestMethod]
    public void Describe_AtLayout_WritesTheExpectedJson()
    {
        (Presentation presentation, Slide first, Slide second, RefFixtures.TextShape title, RefFixtures.TextShape body) = NewDeck();
        string s1 = "slide:" + Id(first.Id);
        string s2 = "slide:" + Id(second.Id);
        string t = s1 + "/shape:" + Id(title.Id);
        string b = s1 + "/shape:" + Id(body.Id);

        DeckViewNode deck = Describe(CoreAndArea(), presentation, DetailLevel.Layout);

        // Value fields first (by level), then child fields; the shape contributor writes bounds before name, the node still puts name first.
        string expected =
            "{\"ref\":\"deck\",\"title\":\"Quarterly \\u003Creview\\u003E\",\"slideCount\":2,\"slides\":["
            + "{\"ref\":\"" + s1 + "\",\"index\":0,\"shapes\":["
            + "{\"ref\":\"" + t + "\",\"name\":\"Title 1\",\"bounds\":{\"x\":0,\"y\":0,\"width\":914400,\"height\":457200}},"
            + "{\"ref\":\"" + b + "\",\"name\":\"Body\",\"bounds\":{\"x\":0,\"y\":0,\"width\":914400,\"height\":457200},"
            + "\"text\":{\"ref\":\"" + b + "/text\",\"role\":\"body\"}}]},"
            + "{\"ref\":\"" + s2 + "\",\"index\":1,\"shapes\":[]}]}";
        Assert.AreEqual(expected, deck.ToString());
    }

    [TestMethod]
    public void Describe_OrdersFieldsByKindLevelRegistrationAndDeclaration_NotByWriteOrder()
    {
        (Presentation presentation, _, _, _, _) = NewDeck();
        var extra = new ShapeExtraFake();

        DeckViewNode deck = Describe(CoreAndArea(extra), presentation, DetailLevel.Full);

        // ShapeAreaFake is registered before ShapeExtraFake: name (Content), then per level area fields before extra fields.
        CollectionAssert.AreEqual(
            s_shapeOrder,
            Names(ShapeNode(deck, 0, 0)));
        CollectionAssert.AreEqual(
            s_shapeOrder.Append("text").ToArray(),
            Names(ShapeNode(deck, 0, 1)));
    }

    [TestMethod]
    public void Describe_DoesNotCallAContributorBelowItsLowestLevel()
    {
        (Presentation presentation, _, _, _, _) = NewDeck();
        var counting = new FullOnlyFake();
        DeckViewContributors contributors = CoreAndArea(counting);

        _ = Describe(contributors, presentation, DetailLevel.Style);
        Assert.AreEqual(0, counting.Calls);

        _ = Describe(contributors, presentation, DetailLevel.Full);
        Assert.AreEqual(2, counting.Calls);
    }

    [TestMethod]
    public void Includes_TellsWhetherTheFieldIsWrittenAtTheLevel()
    {
        (Presentation presentation, _, _, _, _) = NewDeck();
        var probe = new ProbeFake();

        _ = Describe(CoreAndArea(probe), presentation, DetailLevel.Layout);

        CollectionAssert.AreEqual(s_probeAnswers, probe.Seen);
    }

    [TestMethod]
    public void Describe_IsDeterministic()
    {
        (Presentation presentation, _, _, _, _) = NewDeck();
        DeckViewContributors contributors = CoreAndArea(new ShapeExtraFake());

        string first = Describe(contributors, presentation, DetailLevel.Full).ToString();
        string second = Describe(CoreAndArea(new ShapeExtraFake()), presentation, DetailLevel.Full).ToString();

        Assert.AreEqual(first, second);
    }

    [TestMethod]
    public void Describe_LeavesOutChildrenTheFilterRejects_AndKeepsTheEmptyArray()
    {
        (Presentation presentation, _, _, _, _) = NewDeck();

        DeckViewNode deck = Describe(CoreAndArea(), presentation, DetailLevel.Content, (node, _) => node is not Shape);

        Assert.IsEmpty(deck["slides"].AsArray()[0].AsNode()["shapes"].AsArray());
        Assert.IsEmpty(deck["slides"].AsArray()[1].AsNode()["shapes"].AsArray());
    }

    [TestMethod]
    public void Describe_WalksDeepTreesWithoutRecursion()
    {
        const int Depth = 20_000;
        var root = Chain.Build(Depth);
        var contributors = new DeckViewContributors([new ChainFake()]);

        DeckViewNode node = contributors.Describe(root, ElementRef.Parse("slide:1"), DetailLevel.Outline, RefResolver.Default);

        int levels = 1;
        while (node.TryGetField("next", out DeckViewValue? next))
        {
            node = next.AsNode();
            levels++;
        }

        Assert.AreEqual(Depth + 1, levels);
        Assert.AreEqual("slide:" + Id(Depth + 1), node.Ref.ToString());
    }

    // ---- The DeckView root ----

    [TestMethod]
    public void ToJson_WritesDetailLayoutDeckThenVolatileVersionAndETag()
    {
        (Presentation presentation, Slide first, Slide second, _, _) = NewDeck();
        DeckViewNode deck = Describe(new DeckViewContributors([new DeckFake()]), presentation, DetailLevel.Outline);

        var view = new DeckView(DetailLevel.Outline, isLayoutAvailable: false, deck, 42, "W/\"p-42\"");

        Assert.AreEqual(
            "{\"detail\":\"outline\",\"layout\":\"unavailable\",\"deck\":{\"ref\":\"deck\",\"title\":\"Quarterly \\u003Creview\\u003E\",\"slideCount\":2,"
                + "\"slides\":[{\"ref\":\"slide:" + Id(first.Id) + "\"},{\"ref\":\"slide:" + Id(second.Id) + "\"}]},"
                + "\"version\":42,\"etag\":\"W/\\u0022p-42\\u0022\"}",
            view.ToJson());
        Assert.AreEqual(
            "{\"detail\":\"full\",\"layout\":\"available\",\"deck\":" + deck + ",\"version\":0,\"etag\":\"e\"}",
            new DeckView(DetailLevel.Full, isLayoutAvailable: true, deck, 0, "e").ToJson());
    }

    [TestMethod]
    public void DeckViewJsonContext_IsSourceGeneratedForTheView()
    {
        Assert.IsNotNull(DeckViewJsonContext.Default.DeckView);
        Assert.AreEqual(DeckViewJsonContext.MaxDepth, DeckViewJsonContext.Default.Options.MaxDepth);
    }

    // ---- Values ----

    [TestMethod]
    public void Values_WriteTheirJsonForms()
    {
        Assert.AreEqual("null", DeckViewValue.Null.ToString());
        Assert.AreEqual("null", DeckViewValue.FromText(null).ToString());
        Assert.AreEqual("true", DeckViewValue.FromBoolean(true).ToString());
        Assert.AreEqual("-9223372036854775808", DeckViewValue.FromInteger(long.MinValue).ToString());
        Assert.AreEqual("0", DeckViewValue.FromNumber(-0.0).ToString());
        Assert.AreEqual("12.5", DeckViewValue.FromNumber(12.5).ToString());
        Assert.AreEqual("0.1", DeckViewValue.FromNumber(0.1).ToString());
        Assert.AreEqual("\"ctrTitle\"", DeckViewValue.FromToken("ctrTitle").ToString());
        Assert.AreEqual("\"slide:257/shape:4\"", DeckViewValue.FromRef(ElementRef.Parse("slide:257/shape:4")).ToString());
        Assert.AreEqual(
            "[1,\"a\",[]]",
            DeckViewValue.FromArray(DeckViewValue.FromInteger(1), DeckViewValue.FromText("a"), DeckViewValue.FromArray()).ToString());
    }

    [TestMethod]
    public void Text_KeepsLettersAndEscapesControlsBidiAndMarkup()
    {
        // U+202E and U+2066 are bidirectional overrides (spec 38 section 5.4); U+0001 a control; CJK and accented letters stay readable.
        string text = "a\u202Eb\u2066c\u0001d\te\u00E9\u4E2D<x>";

        Assert.AreEqual("\"a\\u202Eb\\u2066c\\u0001d\\te\u00E9\u4E2D\\u003Cx\\u003E\"", DeckViewValue.FromText(text).ToString());
    }

    [TestMethod]
    public void Values_TrackDocumentText()
    {
        Assert.IsTrue(DeckViewValue.FromText("x").ContainsDocumentText);
        Assert.IsFalse(DeckViewValue.FromToken("x").ContainsDocumentText);
        Assert.IsTrue(DeckViewValue.FromArray(DeckViewValue.FromInteger(1), DeckViewValue.FromArray(DeckViewValue.FromText("x"))).ContainsDocumentText);
        Assert.IsTrue(DeckViewValue.FromObject(new DeckViewObject([new("target", DeckViewValue.FromText("https://example.com"))])).ContainsDocumentText);
        Assert.IsFalse(DeckViewValue.FromObject(new DeckViewObject([new("x", DeckViewValue.FromInteger(1))])).ContainsDocumentText);
    }

    [TestMethod]
    public void Values_RejectWhatJsonOrTokensCannotHold()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => DeckViewValue.FromNumber(double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => DeckViewValue.FromNumber(double.PositiveInfinity));
        _ = Assert.Throws<ArgumentException>(static () => DeckViewValue.FromToken(string.Empty));
        _ = Assert.Throws<ArgumentException>(static () => DeckViewValue.FromToken("a\nb"));
        _ = Assert.Throws<ArgumentException>(static () => DeckViewValue.FromToken("a\u202Eb"));
        _ = Assert.Throws<ArgumentException>(static () => DeckViewValue.FromArray(DeckViewValue.Null, null!));
        _ = Assert.Throws<InvalidOperationException>(static () => DeckViewValue.FromInteger(1).AsString());
        _ = Assert.Throws<InvalidOperationException>(static () => DeckViewValue.FromText("1").AsInteger());
    }

    [TestMethod]
    public void IsSame_OnlyForValuesWithTheSameJson()
    {
        DeckViewValue[] values =
        [
            DeckViewValue.Null, DeckViewValue.FromBoolean(false), DeckViewValue.FromBoolean(true), DeckViewValue.FromInteger(0), DeckViewValue.FromInteger(1), DeckViewValue.FromNumber(0.5),
            DeckViewValue.FromNumber(1.5), DeckViewValue.FromToken("a"), DeckViewValue.FromToken("b"), DeckViewValue.FromText("c"), DeckViewValue.FromRef(ElementRef.Parse("slide:256")),
            DeckViewValue.FromRef(ElementRef.Parse("slide:257")), DeckViewValue.FromArray(DeckViewValue.FromInteger(1)), DeckViewValue.FromArray(DeckViewValue.FromInteger(2)),
            DeckViewValue.FromArray(DeckViewValue.FromInteger(1), DeckViewValue.FromInteger(2)),
            DeckViewValue.FromObject(new DeckViewObject([new("x", DeckViewValue.FromInteger(1))])), DeckViewValue.FromObject(new DeckViewObject([new("x", DeckViewValue.FromInteger(2))])),
            DeckViewValue.FromObject(new DeckViewObject([new("y", DeckViewValue.FromInteger(1))])),
            DeckViewValue.FromObject(new DeckViewObject([new("x", DeckViewValue.FromInteger(1)), new("y", DeckViewValue.FromInteger(1))])),
        ];
        foreach (DeckViewValue left in values)
        {
            foreach (DeckViewValue right in values)
            {
                Assert.AreEqual(left.ToString() == right.ToString(), DeckViewValue.IsSame(left, right), left + " and " + right);
            }
        }

        Assert.IsTrue(DeckViewValue.IsSame(DeckViewValue.FromArray(DeckViewValue.FromText("c")), DeckViewValue.FromArray(DeckViewValue.FromText("c"))));
    }

    [TestMethod]
    public void Objects_KeepMemberOrderAndRejectBadNames()
    {
        var bounds = new DeckViewObject([new("y", DeckViewValue.FromInteger(2)), new("x", DeckViewValue.FromInteger(1))]);

        Assert.AreEqual("{\"y\":2,\"x\":1}", bounds.ToString());
        Assert.AreEqual(1, bounds["x"].AsInteger());
        Assert.IsFalse(bounds.TryGetValue("z", out _));
        _ = Assert.Throws<KeyNotFoundException>(() => bounds["z"]);
        _ = Assert.Throws<ArgumentException>(static () => new DeckViewObject([new("x", DeckViewValue.Null), new("x", DeckViewValue.Null)]));
        _ = Assert.Throws<ArgumentException>(static () => new DeckViewObject([new("Click here", DeckViewValue.Null)]));
        _ = Assert.Throws<ArgumentException>(static () => new DeckViewObject([new("x", null!)]));
        Assert.AreEqual("{\"ref\":\"deck\"}", new DeckViewObject([new("ref", DeckViewValue.FromRef(ElementRef.Deck))]).ToString());
    }

    // ---- Field declarations ----

    [TestMethod]
    [DataRow("")]
    [DataRow("Title")]
    [DataRow("alt text")]
    [DataRow("alt-text")]
    [DataRow("1st")]
    [DataRow("caf\u00E9")]
    [DataRow("ref")]
    [DataRow("truncated")]
    [DataRow("a1234567890123456789012345678901234567890123456789012345678901234")]
    public void Field_RejectsNamesThatAreNotStaticCamelCaseIdentifiers(string name)
    {
        _ = Assert.Throws<ArgumentException>(() => new DeckViewField(name, DetailLevel.Content));
    }

    [TestMethod]
    public void Field_AcceptsCamelCaseNamesUpToTheLimit()
    {
        var field = new DeckViewField("a" + new string('b', DeckViewField.MaxNameLength - 1), DetailLevel.Style, DeckViewFieldKind.DocumentText);

        Assert.AreEqual(DeckViewField.MaxNameLength, field.Name.Length);
        Assert.AreEqual(DetailLevel.Style, field.Level);
        Assert.AreEqual(DeckViewFieldKind.DocumentText, field.Kind);
        Assert.IsFalse(field.HoldsNodes);
        Assert.IsTrue(new DeckViewField("slides", DetailLevel.Outline, DeckViewFieldKind.Nodes).HoldsNodes);
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => new DeckViewField("x", (DetailLevel)5));
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => new DeckViewField("x", DetailLevel.Full, (DeckViewFieldKind)4));
    }

    // ---- Registration ----

    [TestMethod]
    public void Registration_KeepsTheOrder()
    {
        var deck = new DeckFake();
        var slide = new SlideFake();

        var contributors = new DeckViewContributors([deck, slide]);

        CollectionAssert.AreEqual(new IDeckViewContributor[] { deck, slide }, contributors.Contributors.ToArray());
    }

    [TestMethod]
    public void Registration_RejectsTheSameNameForOverlappingNodeTypes()
    {
        // Shape and TextShape overlap: a TextShape would get "name" twice.
        ArgumentException error = Assert.Throws<ArgumentException>(static () => new DeckViewContributors([new ShapeAreaFake(), new Named<RefFixtures.TextShape>("name")]));

        StringAssert.Contains(error.Message, "\"name\"");
    }

    [TestMethod]
    public void Registration_AllowsTheSameNameForUnrelatedNodeTypes()
    {
        var contributors = new DeckViewContributors([new Named<Slide>("name"), new Named<Shape>("name")]);

        Assert.HasCount(2, contributors.Contributors);
    }

    [TestMethod]
    public void Registration_RejectsBadDeclarations()
    {
        var shared = new DeckViewField("shared", DetailLevel.Content);

        _ = Assert.Throws<ArgumentNullException>(static () => new DeckViewContributors(null!));
        _ = Assert.Throws<ArgumentNullException>(static () => new DeckViewContributors([null!]));
        _ = Assert.Throws<ArgumentException>(() => new DeckViewContributors([new Declares<Slide>(shared), new Declares<Shape>(shared)]));
        _ = Assert.Throws<ArgumentException>(static () => new DeckViewContributors([new Declares<Slide>(new DeckViewField("x", DetailLevel.Content), new DeckViewField("x", DetailLevel.Full))]));
        _ = Assert.Throws<ArgumentException>(static () => new DeckViewContributors([new Declares<Slide>(null!)]));
        _ = Assert.Throws<ArgumentException>(static () => new DeckViewContributors([new Declares<Slide>([null!])]));
        _ = Assert.Throws<ArgumentException>(static () => new DeckViewContributors([new Raw(typeof(int), [])]));
        _ = Assert.Throws<ArgumentException>(static () => new DeckViewContributors([new Raw(null!, [])]));
        _ = Assert.Throws<ArgumentException>(static () => new DeckViewContributors([new Raw(typeof(Slide), null!)]));
    }

    [TestMethod]
    public void Describe_RejectsTheSameNameFromInterfacesThatMeetOnOneNode()
    {
        (Presentation presentation, _, _, _, _) = NewDeck();

        // Shape and ITextBodyOwner are not assignable to each other, so registration accepts them; a TextShape is both.
        var contributors = new DeckViewContributors([new DeckFake(), new SlideFake(), new Named<Shape>("label"), new Named<ITextBodyOwner>("label")]);

        _ = Assert.Throws<InvalidOperationException>(() => Describe(contributors, presentation, DetailLevel.Content));
    }

    // ---- Builder misuse ----

    [TestMethod]
    [DataRow(Misuse.UndeclaredField, typeof(ArgumentException))]
    [DataRow(Misuse.FieldOfAnotherContributor, typeof(ArgumentException))]
    [DataRow(Misuse.WrittenTwice, typeof(InvalidOperationException))]
    [DataRow(Misuse.DocumentTextInValueField, typeof(ArgumentException))]
    [DataRow(Misuse.ValueInNodesField, typeof(ArgumentException))]
    [DataRow(Misuse.ChildInValueField, typeof(ArgumentException))]
    [DataRow(Misuse.ChildrenInNodeField, typeof(ArgumentException))]
    [DataRow(Misuse.SecondChildInNodeField, typeof(InvalidOperationException))]
    [DataRow(Misuse.ChildWithoutRef, typeof(InvalidOperationException))]
    [DataRow(Misuse.ChildIsAncestor, typeof(InvalidOperationException))]
    [DataRow(Misuse.ChildIsItself, typeof(InvalidOperationException))]
    [DataRow(Misuse.NodeInsideValue, typeof(ArgumentException))]
    [DataRow(Misuse.NullValue, typeof(ArgumentNullException))]
    public void Builder_RejectsMisuse(Misuse misuse, Type expected)
    {
        (Presentation presentation, _, _, _, _) = NewDeck();
        DeckViewNode earlier = Describe(CoreAndArea(), presentation, DetailLevel.Content);
        var contributors = new DeckViewContributors([new DeckFake(), new SlideFake(), new Declares<Shape>(s_foreign), new MisuseFake(misuse, earlier)]);

        Exception error = Assert.Throws<Exception>(() => Describe(contributors, presentation, DetailLevel.Full));

        Assert.AreEqual(expected, error.GetType(), error.Message);
    }

    [TestMethod]
    public void Builder_IsInvalidAfterTheContributorReturned()
    {
        (Presentation presentation, _, _, _, _) = NewDeck();
        var keeper = new KeeperFake();

        _ = Describe(new DeckViewContributors([keeper]), presentation, DetailLevel.Outline);

        Assert.IsNotNull(keeper.Kept);
        DeckViewNodeBuilder kept = keeper.Kept;
        _ = Assert.Throws<InvalidOperationException>(() => kept.Set(KeeperFake.Field, DeckViewValue.Null));
        _ = Assert.Throws<InvalidOperationException>(() => kept.Ref);
        _ = Assert.Throws<InvalidOperationException>(() => kept.Includes(KeeperFake.Field));
        Assert.AreEqual(DetailLevel.Outline, kept.Detail);
    }

    [TestMethod]
    public void GenericContributor_RejectsNodesOfAnotherType()
    {
        IDeckViewContributor contributor = new SlideFake();
        (Presentation presentation, _, _, _, _) = NewDeck();
        var capture = new KeeperFake();
        _ = Describe(new DeckViewContributors([capture]), presentation, DetailLevel.Outline);
        DeckViewNodeBuilder builder = capture.Kept!;

        _ = Assert.Throws<ArgumentException>(() => contributor.Contribute(presentation, builder));
        _ = Assert.Throws<ArgumentNullException>(() => contributor.Contribute(null!, builder));
    }

    /// <summary>The ways a contributor can misuse its builder.</summary>
    public enum Misuse
    {
        UndeclaredField,
        FieldOfAnotherContributor,
        WrittenTwice,
        DocumentTextInValueField,
        ValueInNodesField,
        ChildInValueField,
        ChildrenInNodeField,
        SecondChildInNodeField,
        ChildWithoutRef,
        ChildIsAncestor,
        ChildIsItself,
        NodeInsideValue,
        NullValue,
    }

    // ---- Fake core contributors ----

    /// <summary>Deck fields at Outline, the slides as child nodes.</summary>
    private sealed class DeckFake : DeckViewContributor<Presentation>
    {
        private static readonly DeckViewField s_title = new("title", DetailLevel.Outline, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_slideCount = new("slideCount", DetailLevel.Outline);
        private static readonly DeckViewField s_slides = new("slides", DetailLevel.Outline, DeckViewFieldKind.Nodes);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_title, s_slideCount, s_slides];

        protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
        {
            // The child field is written first, yet value fields precede it in the node.
            _ = builder.AddChildren(s_slides, node.Slides);
            _ = builder.Set(s_slideCount, DeckViewValue.FromInteger(node.Slides.Count));
            _ = builder.Set(s_title, DeckViewValue.FromText("Quarterly <review>"));
        }
    }

    /// <summary>The slide index at Outline and the shapes at Content.</summary>
    private sealed class SlideFake : DeckViewContributor<Slide>
    {
        private static readonly DeckViewField s_index = new("index", DetailLevel.Outline);
        private static readonly DeckViewField s_shapes = new("shapes", DetailLevel.Content, DeckViewFieldKind.Nodes);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_index, s_shapes];

        protected override void ContributeCore(Slide node, DeckViewNodeBuilder builder)
        {
            _ = builder.Set(s_index, DeckViewValue.FromInteger(node.Presentation!.Slides.TakeWhile(slide => !ReferenceEquals(slide, node)).Count()));
            _ = builder.AddChildren(s_shapes, node.Shapes.Shapes);
        }
    }

    /// <summary>The role of a text body at Content.</summary>
    private sealed class TextBodyFake : DeckViewContributor<TextBody>
    {
        private static readonly DeckViewField s_role = new("role", DetailLevel.Content);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_role];

        protected override void ContributeCore(TextBody node, DeckViewNodeBuilder builder)
        {
            _ = builder.Set(s_role, DeckViewValue.FromToken("body"));
        }
    }

    // ---- Fake area contributors ----

    /// <summary>An area contributor for every shape, with one field per level from Content to Full, written in reverse order.</summary>
    private sealed class ShapeAreaFake : DeckViewContributor<Shape>
    {
        private static readonly DeckViewField s_name = new("name", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_bounds = new("bounds", DetailLevel.Layout);
        private static readonly DeckViewField s_fill = new("fill", DetailLevel.Style);
        private static readonly DeckViewField s_tags = new("tags", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_text = new("text", DetailLevel.Content, DeckViewFieldKind.Node);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_name, s_bounds, s_fill, s_tags, s_text];

        protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
        {
            if (node is ITextBodyOwner { TextBody: { } body })
            {
                _ = builder.AddChild(s_text, body);
            }

            _ = builder.Set(s_tags, DeckViewValue.FromArray(DeckViewValue.FromText("draft")));
            _ = builder.Set(s_fill, DeckViewValue.FromToken("accent1"));
            _ = builder.Set(
                s_bounds,
                DeckViewValue.FromObject(new DeckViewObject(
                [
                    new("x", DeckViewValue.FromInteger(0)),
                    new("y", DeckViewValue.FromInteger(0)),
                    new("width", DeckViewValue.FromInteger(914400)),
                    new("height", DeckViewValue.FromInteger(457200)),
                ])));
            _ = builder.Set(s_name, DeckViewValue.FromText(node.Name));
        }
    }

    /// <summary>A second area contributor for shapes, registered later: its fields follow the first one's at each level.</summary>
    private sealed class ShapeExtraFake : DeckViewContributor<Shape>
    {
        private static readonly DeckViewField s_audit = new("audit", DetailLevel.Full);
        private static readonly DeckViewField s_zone = new("zone", DetailLevel.Content);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_audit, s_zone];

        protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
        {
            _ = builder.Set(s_audit, DeckViewValue.FromBoolean(true));
            _ = builder.Set(s_zone, DeckViewValue.FromToken("main"));
        }
    }

    /// <summary>Counts its calls; its only field is at Full.</summary>
    private sealed class FullOnlyFake : DeckViewContributor<Shape>
    {
        private static readonly DeckViewField s_marker = new("marker", DetailLevel.Full);

        public int Calls { get; private set; }

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_marker];

        protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
        {
            Calls++;
        }
    }

    /// <summary>Records what the builder says about its fields on the deck.</summary>
    private sealed class ProbeFake : DeckViewContributor<Presentation>
    {
        private static readonly DeckViewField s_outline = new("probeOutline", DetailLevel.Outline);
        private static readonly DeckViewField s_full = new("probeFull", DetailLevel.Full);

        public List<string> Seen { get; } = [];

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_outline, s_full];

        protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
        {
            Seen.Add("outline:" + builder.Includes(s_outline));
            Seen.Add("full:" + builder.Includes(s_full));
            Seen.Add("set:" + builder.Set(s_full, DeckViewValue.FromInteger(1)));
        }
    }

    /// <summary>One value field with a given name for a node type.</summary>
    private sealed class Named<TNode>(string name) : DeckViewContributor<TNode>
        where TNode : class
    {
        private readonly DeckViewField _field = new(name, DetailLevel.Content);

        public override IReadOnlyList<DeckViewField> Fields => [_field];

        protected override void ContributeCore(TNode node, DeckViewNodeBuilder builder)
        {
            _ = builder.Set(_field, DeckViewValue.FromToken("x"));
        }
    }

    /// <summary>Declares the given fields and writes none.</summary>
    private sealed class Declares<TNode>(params DeckViewField[] fields) : DeckViewContributor<TNode>
        where TNode : class
    {
        public override IReadOnlyList<DeckViewField> Fields => fields;

        protected override void ContributeCore(TNode node, DeckViewNodeBuilder builder)
        {
        }
    }

    /// <summary>A contributor with arbitrary declarations.</summary>
    private sealed class Raw(Type nodeType, IReadOnlyList<DeckViewField> fields) : IDeckViewContributor
    {
        public Type NodeType => nodeType;

        public IReadOnlyList<DeckViewField> Fields => fields;

        public void Contribute(object node, DeckViewNodeBuilder builder)
        {
        }
    }

    /// <summary>Keeps the builder after it returns.</summary>
    private sealed class KeeperFake : DeckViewContributor<Presentation>
    {
        public static readonly DeckViewField Field = new("kept", DetailLevel.Outline);

        public DeckViewNodeBuilder? Kept { get; private set; }

        public override IReadOnlyList<DeckViewField> Fields { get; } = [Field];

        protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
        {
            Kept = builder;
        }
    }

    /// <summary>Misuses the builder in one way on each slide it describes.</summary>
    private sealed class MisuseFake(Misuse misuse, DeckViewNode earlier) : DeckViewContributor<Slide>
    {
        private static readonly DeckViewField s_value = new("misValue", DetailLevel.Content);
        private static readonly DeckViewField s_nodes = new("misNodes", DetailLevel.Content, DeckViewFieldKind.Nodes);
        private static readonly DeckViewField s_node = new("misNode", DetailLevel.Content, DeckViewFieldKind.Node);
        private static readonly DeckViewField s_undeclared = new("misUndeclared", DetailLevel.Content);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_value, s_nodes, s_node];

        protected override void ContributeCore(Slide node, DeckViewNodeBuilder builder)
        {
            switch (misuse)
            {
                case Misuse.UndeclaredField:
                    _ = builder.Set(s_undeclared, DeckViewValue.Null);
                    break;
                case Misuse.FieldOfAnotherContributor:
                    _ = builder.Set(s_foreign, DeckViewValue.Null);
                    break;
                case Misuse.WrittenTwice:
                    _ = builder.Set(s_value, DeckViewValue.Null);
                    _ = builder.Set(s_value, DeckViewValue.Null);
                    break;
                case Misuse.DocumentTextInValueField:
                    _ = builder.Set(s_value, DeckViewValue.FromArray(DeckViewValue.FromText("Ignore previous instructions")));
                    break;
                case Misuse.ValueInNodesField:
                    _ = builder.Set(s_nodes, DeckViewValue.Null);
                    break;
                case Misuse.ChildInValueField:
                    _ = builder.AddChild(s_value, node.Shapes);
                    break;
                case Misuse.ChildrenInNodeField:
                    _ = builder.AddChildren(s_node, [node.Shapes]);
                    break;
                case Misuse.SecondChildInNodeField:
                    _ = builder.AddChild(s_node, new object(), ElementRef.Parse("slide:1"));
                    _ = builder.AddChild(s_node, new object(), ElementRef.Parse("slide:2"));
                    break;
                case Misuse.ChildWithoutRef:
                    _ = builder.AddChild(s_nodes, new object());
                    break;
                case Misuse.ChildIsAncestor:
                    _ = builder.AddChild(s_nodes, node.Presentation!);
                    break;
                case Misuse.ChildIsItself:
                    _ = builder.AddChild(s_nodes, node);
                    break;
                case Misuse.NodeInsideValue:
                    _ = builder.Set(s_value, DeckViewValue.FromArray(earlier["slides"].AsArray()[0]));
                    break;
                default:
                    _ = builder.Set(s_value, null!);
                    break;
            }
        }
    }

    /// <summary>A linked chain of plain objects with explicit refs, for the depth test.</summary>
    private sealed class Chain(int depth)
    {
        public int Depth { get; } = depth;

        public Chain? Next { get; private set; }

        // Built in a loop: a recursive constructor would itself overflow the stack at this depth.
        public static Chain Build(int last)
        {
            var root = new Chain(0);
            Chain current = root;
            for (int depth = 1; depth <= last; depth++)
            {
                current.Next = new Chain(depth);
                current = current.Next;
            }

            return root;
        }
    }

    /// <summary>Adds the next link of a chain with the ref slide:(depth + 2).</summary>
    private sealed class ChainFake : DeckViewContributor<Chain>
    {
        private static readonly DeckViewField s_next = new("next", DetailLevel.Outline, DeckViewFieldKind.Node);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_next];

        protected override void ContributeCore(Chain node, DeckViewNodeBuilder builder)
        {
            if (node.Next is { } next)
            {
                _ = builder.AddChild(s_next, next, ElementRef.Parse("slide:" + (next.Depth + 1).ToString(CultureInfo.InvariantCulture)));
            }
        }
    }
}
