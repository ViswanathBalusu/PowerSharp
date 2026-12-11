// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// Tests of the text-body owner contract through a test owner standing in for the shapes of E09 and the table cells of E13:
/// creation of a body with one empty paragraph, the helper behind <c>EnsureTextBody()</c>, single ownership, the one-paragraph
/// invariant and the text summary used for accessible names (T11.01.08, FR-TXT-001, FR-TXT-009, FR-TXT-010).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-001")]
[Requirement("FR-TXT-009")]
[Requirement("FR-TXT-010")]
public sealed class TextBodyOwnerTests
{
    private static (Presentation Presentation, TestOwner Owner) NewAttachedOwner()
    {
        var presentation = new Presentation();
        var owners = new OwnerCollection(presentation);
        return (presentation, owners.Add(new TestOwner()));
    }

    // ---- CreateFor ----

    [TestMethod]
    public void CreateFor_ReturnsADetachedBodyWithOneEmptyParagraph()
    {
        var owner = new TestOwner();

        var body = TextBody.CreateFor(owner);

        Assert.IsNull(body.Parent);
        Assert.IsNull(body.Owner);
        Assert.HasCount(1, body.Paragraphs);
        Assert.IsEmpty(body.Paragraphs[0].Items);
        Assert.IsTrue(body.ListStyle.IsEmpty);
        Assert.IsTrue(body.IsLayoutDirty, "A body created through the API is new content to lay out.");
        Assert.IsNull(owner.TextBody, "CreateFor does not store the body.");
    }

    [TestMethod]
    public void CreateFor_RejectsNullAndOwnersThatAreNotModelNodes()
    {
        Assert.AreEqual("owner", Assert.ThrowsExactly<ArgumentNullException>(() => TextBody.CreateFor(null!)).ParamName);
        Assert.AreEqual("owner", Assert.ThrowsExactly<ArgumentException>(() => TextBody.CreateFor(new NotANode())).ParamName);
    }

    // ---- Ensure (the helper behind EnsureTextBody) ----

    [TestMethod]
    public void Ensure_CreatesAndStoresTheBodyOnce_WithOneVersionIncrement()
    {
        (Presentation presentation, TestOwner owner) = NewAttachedOwner();
        long version = presentation.Version;

        TextBody body = owner.EnsureTextBody();

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreSame(body, owner.TextBody);
        Assert.AreSame(owner, body.Parent);
        Assert.AreSame(owner, body.Owner);
        Assert.AreSame(presentation, body.Presentation);
        Assert.HasCount(1, body.Paragraphs);

        Assert.AreSame(body, owner.EnsureTextBody(), "A second call returns the same body.");
        Assert.AreEqual(version + 1, presentation.Version, "A second call changes nothing.");
    }

    [TestMethod]
    public void Ensure_RejectsNullAndOwnersThatBreakTheContract()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => TextBodyOwner.Ensure(null!));
        Assert.ThrowsExactly<ArgumentException>(() => TextBodyOwner.Ensure(new NotANode()));
        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => TextBodyOwner.Ensure(new ForgetfulOwner()));
        StringAssert.Contains(exception.Message, nameof(ForgetfulOwner));
    }

    [TestMethod]
    public void BodyOfAnOwner_IsVersionedThroughTheOwner()
    {
        (Presentation presentation, TestOwner owner) = NewAttachedOwner();
        TextBody body = owner.EnsureTextBody();
        long version = presentation.Version;

        body.Paragraphs[0].AppendRun("Hello");
        body.AddParagraph("World");

        Assert.AreEqual(version + 2, presentation.Version);
    }

    // ---- Single ownership (FR-TXT-010) ----

    [TestMethod]
    public void BodyOfOneOwner_CannotBeGivenToAnother()
    {
        (_, TestOwner first) = NewAttachedOwner();
        (_, TestOwner second) = NewAttachedOwner();
        TextBody body = first.EnsureTextBody();

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => ((ITextBodyOwner)second).SetTextBody(body));

        StringAssert.Contains(exception.Message, "TextBody");
        Assert.IsNull(second.TextBody);
        Assert.AreSame(first, body.Owner);
    }

    [TestMethod]
    public void RemovingTheBody_DetachesIt_AndEnsureCreatesANewOne()
    {
        (_, TestOwner owner) = NewAttachedOwner();
        TextBody first = owner.EnsureTextBody();

        ((ITextBodyOwner)owner).SetTextBody(null);
        TextBody second = owner.EnsureTextBody();

        Assert.IsNull(first.Owner);
        Assert.AreNotSame(first, second);
        Assert.AreSame(owner, second.Owner);
    }

    // ---- One-paragraph invariant (FR-TXT-001) ----

    [TestMethod]
    public void BodyOfAnOwner_AlwaysKeepsOneParagraph()
    {
        (_, TestOwner owner) = NewAttachedOwner();
        TextBody body = owner.EnsureTextBody();
        body.Paragraphs[0].AppendRun("Only");

        body.RemoveParagraphAt(0);

        Assert.HasCount(1, body.Paragraphs);
        Assert.IsEmpty(body.Paragraphs[0].Items);
    }

    // ---- Text summary (spec 09 FR-SHP-030) ----

    [TestMethod]
    public void GetSummary_JoinsRunsFieldsAndBreaksOnOneLine()
    {
        (_, TestOwner owner) = NewAttachedOwner();
        TextBody body = owner.EnsureTextBody();
        Paragraph first = body.Paragraphs[0];
        first.AppendRun("  Quarterly");
        first.AppendLineBreak();
        first.AppendRun("results ");
        first.AppendField(FieldType.SlideNumber).CachedText = "3";
        first.InsertItem(0, new MathItem(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), MathItem.ElementNamespace, "m", "<a14:m/>")));
        body.AddParagraph("Next ");

        Assert.AreEqual("Quarterly results 3 Next", TextBodyOwner.GetSummary(body));
    }

    [TestMethod]
    public void GetSummary_IsNullWithoutText()
    {
        (_, TestOwner owner) = NewAttachedOwner();
        TextBody body = owner.EnsureTextBody();

        Assert.IsNull(TextBodyOwner.GetSummary(null));
        Assert.IsNull(TextBodyOwner.GetSummary(body));
        body.Paragraphs[0].AppendRun(" \t ");
        body.AddParagraph(string.Empty);
        Assert.IsNull(TextBodyOwner.GetSummary(body));
    }

    // ---- Test owners ----

    /// <summary>A model node that hosts a text body the way shapes and table cells do.</summary>
    private sealed class TestOwner : ModelNode, ITextBodyOwner
    {
        private TextBody? _textBody;

        public TextBody? TextBody => _textBody;

        public TextBody EnsureTextBody()
        {
            return TextBodyOwner.Ensure(this);
        }

        void ITextBodyOwner.SetTextBody(TextBody? body)
        {
            SetChild(ref _textBody, body);
        }
    }

    /// <summary>An owner that does not keep the body it is given.</summary>
    private sealed class ForgetfulOwner : ModelNode, ITextBodyOwner
    {
        public TextBody? TextBody => null;

        void ITextBodyOwner.SetTextBody(TextBody? body)
        {
        }
    }

    /// <summary>An implementer that is not a model node.</summary>
    private sealed class NotANode : ITextBodyOwner
    {
        public TextBody? TextBody => null;

        void ITextBodyOwner.SetTextBody(TextBody? body)
        {
        }
    }

    /// <summary>The owners of a presentation, so that the bodies they hold are versioned.</summary>
    private sealed class OwnerCollection : ModelCollection<TestOwner>
    {
        public OwnerCollection(Presentation owner)
            : base(owner)
        {
        }

        public TestOwner Add(TestOwner owner)
        {
            AttachLast(owner);
            return owner;
        }
    }
}
