// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// Tests of the <see cref="TextBody"/> and <see cref="Paragraph"/> containers: paragraph add, insert, remove and move, the
/// last-paragraph rule, single ownership, one version increment per call and the layout-dirty flag (T11.01.02, FR-TXT-001,
/// FR-TXT-002, FR-TXT-010, FR-TXT-014, IR-TXT-001, IR-TXT-003, spec 11 sections 3.2 and 3.3).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-001")]
[Requirement("FR-TXT-002")]
[Requirement("FR-TXT-010")]
[Requirement("FR-TXT-014")]
[Requirement("IR-TXT-001")]
[Requirement("IR-TXT-003")]
public sealed class TextBodyTests
{
    // ---- Fixtures ----

    /// <summary>Returns a body held by a node of a presentation, so that its mutations are versioned.</summary>
    private static (Presentation Presentation, TextBody Body) NewAttachedBody()
    {
        var presentation = new Presentation();
        var hosts = new TextHostCollection(presentation);
        TextHost host = hosts.Add(new TextHost());
        var body = new TextBody();
        host.SetBody(body);
        body.MarkLayoutClean();
        return (presentation, body);
    }

    /// <summary>Returns an attached body with <paramref name="count"/> paragraphs, not layout-dirty.</summary>
    private static (Presentation Presentation, TextBody Body, Paragraph[] Paragraphs) NewBodyWith(int count)
    {
        (Presentation presentation, TextBody body) = NewAttachedBody();
        for (int i = 1; i < count; i++)
        {
            body.AddParagraph();
        }

        body.MarkLayoutClean();
        return (presentation, body, [.. body.Paragraphs]);
    }

    private static void AssertOrder(TextBody body, params Paragraph[] expected)
    {
        Assert.AreEqual(expected.Length, body.Paragraphs.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreSame(expected[i], body.Paragraphs[i], "Paragraph " + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    // ---- Construction ----

    [TestMethod]
    public void NewBody_HasOneEmptyOwnedParagraph_AndIsNotLayoutDirty()
    {
        var body = new TextBody();

        Assert.AreEqual(1, body.Paragraphs.Count);
        Assert.AreSame(body, body.Paragraphs[0].Parent);
        Assert.AreSame(body, body.Paragraphs[0].Body);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    [TestMethod]
    public void NewParagraph_IsDetached()
    {
        var paragraph = new Paragraph();

        Assert.IsNull(paragraph.Parent);
        Assert.IsNull(paragraph.Body);
        Assert.IsNull(paragraph.Presentation);
    }

    [TestMethod]
    public void Paragraphs_IsReadOnlyList_NotMutableFromOutside()
    {
        var body = new TextBody();

        Assert.IsInstanceOfType<IReadOnlyList<Paragraph>>(body.Paragraphs);
        Assert.IsNotInstanceOfType<IList<Paragraph>>(body.Paragraphs);
        Assert.IsNotInstanceOfType<ICollection<Paragraph>>(body.Paragraphs);
    }

    // ---- Add and insert ----

    [TestMethod]
    public void AddParagraph_AppendsNewOwnedParagraph()
    {
        (_, TextBody body, Paragraph[] before) = NewBodyWith(2);

        Paragraph added = body.AddParagraph();

        AssertOrder(body, before[0], before[1], added);
        Assert.AreSame(body, added.Parent);
        Assert.AreNotSame(before[1], added);
    }

    [TestMethod]
    public void AddParagraph_Detached_AppendsThatInstance()
    {
        (_, TextBody body, Paragraph[] before) = NewBodyWith(1);
        var paragraph = new Paragraph();

        Paragraph result = body.AddParagraph(paragraph);

        Assert.AreSame(paragraph, result);
        AssertOrder(body, before[0], paragraph);
        Assert.AreSame(body, paragraph.Parent);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void InsertParagraph_AtIndex_PlacesNewParagraphThere(int index)
    {
        (_, TextBody body, Paragraph[] before) = NewBodyWith(2);

        Paragraph inserted = body.InsertParagraph(index);

        Assert.AreEqual(3, body.Paragraphs.Count);
        Assert.AreSame(inserted, body.Paragraphs[index]);
        Assert.AreSame(body, inserted.Parent);
        Assert.IsFalse(before.Contains(inserted));
    }

    [TestMethod]
    [DataRow(FormatSource.Neighbor)]
    [DataRow(FormatSource.None)]
    public void InsertParagraph_EitherFormatSource_CreatesNewEmptyParagraph(FormatSource formatFrom)
    {
        (_, TextBody body, Paragraph[] before) = NewBodyWith(1);

        Paragraph inserted = body.InsertParagraph(0, formatFrom: formatFrom);

        AssertOrder(body, inserted, before[0]);
        Assert.IsFalse(inserted.HasPreserved);
    }

    [TestMethod]
    public void InsertParagraph_Detached_InsertsThatInstance()
    {
        (_, TextBody body, Paragraph[] before) = NewBodyWith(2);
        var paragraph = new Paragraph();

        Paragraph result = body.InsertParagraph(1, paragraph);

        Assert.AreSame(paragraph, result);
        AssertOrder(body, before[0], paragraph, before[1]);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(3)]
    public void InsertParagraph_IndexOutOfRange_ThrowsAndChangesNothing(int index)
    {
        (Presentation presentation, TextBody body, Paragraph[] before) = NewBodyWith(2);
        long version = presentation.Version;

        ArgumentOutOfRangeException created = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.InsertParagraph(index));
        ArgumentOutOfRangeException given = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.InsertParagraph(index, new Paragraph()));

        Assert.AreEqual("index", created.ParamName);
        Assert.AreEqual("index", given.ParamName);
        AssertOrder(body, before);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    [TestMethod]
    public void InsertParagraph_UndefinedFormatSource_Throws()
    {
        (_, TextBody body, Paragraph[] before) = NewBodyWith(1);

        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.InsertParagraph(0, formatFrom: (FormatSource)7));

        Assert.AreEqual("formatFrom", exception.ParamName);
        AssertOrder(body, before);
    }

    [TestMethod]
    public void AddAndInsertParagraph_Null_Throws()
    {
        var body = new TextBody();

        Assert.AreEqual("paragraph", Assert.ThrowsExactly<ArgumentNullException>(() => body.AddParagraph((Paragraph)null!)).ParamName);
        Assert.AreEqual("paragraph", Assert.ThrowsExactly<ArgumentNullException>(() => body.InsertParagraph(0, (Paragraph)null!)).ParamName);
    }

    // ---- Remove ----

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void RemoveParagraphAt_DetachesThatParagraph(int index)
    {
        (_, TextBody body, Paragraph[] before) = NewBodyWith(3);

        body.RemoveParagraphAt(index);

        AssertOrder(body, [.. before.Where((_, i) => i != index)]);
        Assert.IsNull(before[index].Parent);
        Assert.IsNull(before[index].Presentation);
    }

    [TestMethod]
    public void RemoveParagraphAt_LastParagraph_LeavesNewEmptyParagraph()
    {
        (_, TextBody body, Paragraph[] before) = NewBodyWith(1);
        Paragraph removed = before[0];

        body.RemoveParagraphAt(0);

        Assert.AreEqual(1, body.Paragraphs.Count);
        Paragraph replacement = body.Paragraphs[0];
        Assert.AreNotSame(removed, replacement);
        Assert.AreSame(body, replacement.Parent);
        Assert.IsNull(removed.Parent);
        Assert.IsFalse(replacement.HasPreserved);
    }

    [TestMethod]
    public void RemoveParagraphAt_LastParagraph_RemovedParagraphCanJoinAnotherBody()
    {
        (_, TextBody source, Paragraph[] before) = NewBodyWith(1);
        (_, TextBody target) = NewAttachedBody();

        source.RemoveParagraphAt(0);
        target.AddParagraph(before[0]);

        Assert.AreSame(target, before[0].Parent);
        Assert.AreEqual(1, source.Paragraphs.Count);
        Assert.AreEqual(2, target.Paragraphs.Count);
    }

    [TestMethod]
    public void RemoveParagraphAt_RepeatedOnLastParagraph_AlwaysKeepsOne()
    {
        (_, TextBody body, _) = NewBodyWith(3);

        for (int i = 0; i < 5; i++)
        {
            body.RemoveParagraphAt(0);
        }

        Assert.AreEqual(1, body.Paragraphs.Count);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(2)]
    public void RemoveParagraphAt_IndexOutOfRange_ThrowsAndChangesNothing(int index)
    {
        (Presentation presentation, TextBody body, Paragraph[] before) = NewBodyWith(2);
        long version = presentation.Version;

        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.RemoveParagraphAt(index));

        Assert.AreEqual("index", exception.ParamName);
        AssertOrder(body, before);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    // ---- Move ----

    [TestMethod]
    public void MoveParagraph_Forward_ShiftsTheOthersBack()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(4);

        body.MoveParagraph(0, 2);

        AssertOrder(body, p[1], p[2], p[0], p[3]);
        Assert.AreSame(body, p[0].Parent);
    }

    [TestMethod]
    public void MoveParagraph_Backward_ShiftsTheOthersForward()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(4);

        body.MoveParagraph(3, 1);

        AssertOrder(body, p[0], p[3], p[1], p[2]);
    }

    [TestMethod]
    public void MoveParagraph_ToSamePosition_ChangesNothing()
    {
        (Presentation presentation, TextBody body, Paragraph[] p) = NewBodyWith(3);
        long version = presentation.Version;

        body.MoveParagraph(1, 1);

        AssertOrder(body, p);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    [TestMethod]
    [DataRow(-1, 0, "fromIndex")]
    [DataRow(3, 0, "fromIndex")]
    [DataRow(0, -1, "toIndex")]
    [DataRow(0, 3, "toIndex")]
    public void MoveParagraph_IndexOutOfRange_ThrowsAndChangesNothing(int fromIndex, int toIndex, string paramName)
    {
        (Presentation presentation, TextBody body, Paragraph[] p) = NewBodyWith(3);
        long version = presentation.Version;

        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.MoveParagraph(fromIndex, toIndex));

        Assert.AreEqual(paramName, exception.ParamName);
        AssertOrder(body, p);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    // ---- Single ownership ----

    [TestMethod]
    public void InsertParagraph_OwnedByAnotherBody_ThrowsNamingTheOwner()
    {
        (_, TextBody first, Paragraph[] owned) = NewBodyWith(1);
        (Presentation presentation, TextBody second, Paragraph[] before) = NewBodyWith(1);
        long version = presentation.Version;

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => second.AddParagraph(owned[0]));

        StringAssert.Contains(exception.Message, "owned by TextBody", StringComparison.Ordinal);
        Assert.AreSame(first, owned[0].Parent);
        AssertOrder(second, before);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(second.IsLayoutDirty);
    }

    [TestMethod]
    public void InsertParagraph_AlreadyInThisBody_Throws()
    {
        (Presentation presentation, TextBody body, Paragraph[] before) = NewBodyWith(2);
        long version = presentation.Version;

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => body.InsertParagraph(0, before[1]));

        StringAssert.Contains(exception.Message, "already owned", StringComparison.Ordinal);
        AssertOrder(body, before);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    [TestMethod]
    public void RemovedParagraph_CanBeInsertedAgain()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(3);

        body.RemoveParagraphAt(0);
        body.AddParagraph(p[0]);

        AssertOrder(body, p[1], p[2], p[0]);
    }

    // ---- Version: exactly one increment per call ----

    [TestMethod]
    public void EveryMutation_IncrementsVersionExactlyOnce()
    {
        (Action<TextBody> Mutate, string Name)[] mutations =
        [
            (static body => body.AddParagraph(), "AddParagraph()"),
            (static body => body.AddParagraph(new Paragraph()), "AddParagraph(Paragraph)"),
            (static body => body.InsertParagraph(0), "InsertParagraph(0)"),
            (static body => body.InsertParagraph(1, formatFrom: FormatSource.None), "InsertParagraph(1, None)"),
            (static body => body.InsertParagraph(2, new Paragraph()), "InsertParagraph(2, Paragraph)"),
            (static body => body.RemoveParagraphAt(1), "RemoveParagraphAt(1)"),
            (static body => body.MoveParagraph(0, 2), "MoveParagraph(0, 2)"),
        ];

        foreach ((Action<TextBody> mutate, string name) in mutations)
        {
            (Presentation presentation, TextBody body, _) = NewBodyWith(3);
            long before = presentation.Version;

            mutate(body);

            Assert.AreEqual(before + 1, presentation.Version, name);
        }
    }

    [TestMethod]
    public void RemoveParagraphAt_LastParagraph_IncrementsOnceAndRecordsOneReplace()
    {
        (Presentation presentation, TextBody body, Paragraph[] before) = NewBodyWith(1);
        long version = presentation.Version;
        var changes = new List<PresentationChange>();
        presentation.VersionStamp.Changed += changes.Add;

        body.RemoveParagraphAt(0);

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual(1, changes.Count);
        Assert.AreEqual(ChangeKind.Replace, changes[0].Kind);
        Assert.AreSame(body, changes[0].Scope);
        Assert.AreSame(body.Paragraphs[0], changes[0].Node);
        Assert.AreSame(before[0], changes[0].Previous);
        Assert.AreEqual(0, changes[0].Index);
    }

    [TestMethod]
    public void Mutations_OfDetachedBody_AreNotVersionedButMarkLayoutDirty()
    {
        var body = new TextBody();

        body.AddParagraph();

        Assert.IsNull(body.Presentation);
        Assert.AreEqual(2, body.Paragraphs.Count);
        Assert.IsTrue(body.IsLayoutDirty);
    }

    // ---- Layout-dirty flag ----

    [TestMethod]
    public void EveryMutation_SetsIsLayoutDirty()
    {
        (Action<TextBody> Mutate, string Name)[] mutations =
        [
            (static body => body.AddParagraph(), "AddParagraph()"),
            (static body => body.AddParagraph(new Paragraph()), "AddParagraph(Paragraph)"),
            (static body => body.InsertParagraph(0, formatFrom: FormatSource.Neighbor), "InsertParagraph(0, Neighbor)"),
            (static body => body.InsertParagraph(0, new Paragraph()), "InsertParagraph(0, Paragraph)"),
            (static body => body.RemoveParagraphAt(0), "RemoveParagraphAt(0)"),
            (static body => body.MoveParagraph(1, 0), "MoveParagraph(1, 0)"),
        ];

        foreach ((Action<TextBody> mutate, string name) in mutations)
        {
            (_, TextBody body, _) = NewBodyWith(2);

            mutate(body);

            Assert.IsTrue(body.IsLayoutDirty, name);
        }
    }

    [TestMethod]
    public void RemoveParagraphAt_LastParagraph_SetsIsLayoutDirty()
    {
        (_, TextBody body, _) = NewBodyWith(1);

        body.RemoveParagraphAt(0);

        Assert.IsTrue(body.IsLayoutDirty);
    }

    [TestMethod]
    public void IsLayoutDirty_SetBeforeObserversRun()
    {
        (Presentation presentation, TextBody body, _) = NewBodyWith(1);
        bool? seen = null;
        presentation.VersionStamp.Changed += _ => seen = body.IsLayoutDirty;

        body.AddParagraph();

        Assert.IsTrue(seen);
    }

    [TestMethod]
    public void MarkLayoutClean_ClearsTheFlag_WithoutAVersion()
    {
        (Presentation presentation, TextBody body, _) = NewBodyWith(1);
        body.AddParagraph();
        long version = presentation.Version;

        body.MarkLayoutClean();

        Assert.IsFalse(body.IsLayoutDirty);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void RecordChange_OnParagraph_MarksItsBodyAndIncrementsOnce()
    {
        (Presentation presentation, TextBody body, Paragraph[] p) = NewBodyWith(2);
        long version = presentation.Version;

        TextBody.RecordChange(p[1]);

        Assert.IsTrue(body.IsLayoutDirty);
        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void MarkLayoutDirty_OnDetachedParagraph_ChangesNothing()
    {
        (_, TextBody body, Paragraph[] p) = NewBodyWith(2);
        body.RemoveParagraphAt(1);
        body.MarkLayoutClean();

        TextBody.MarkLayoutDirty(p[1]);

        Assert.IsFalse(body.IsLayoutDirty);
    }

    // ---- Layering (IR-TXT-003) ----

    [TestMethod]
    public void TextModelAssembly_DoesNotReferenceTextOrRendering()
    {
        AssemblyName[] references = typeof(TextBody).Assembly.GetReferencedAssemblies();

        foreach (AssemblyName reference in references)
        {
            Assert.AreNotEqual("PowerSharp.Text", reference.Name, StringComparer.Ordinal);
            Assert.AreNotEqual("PowerSharp.Rendering", reference.Name, StringComparer.Ordinal);
        }
    }

    [TestMethod]
    public void ContainerTypes_AreSealedModelNodes()
    {
        Assert.IsTrue(typeof(TextBody).IsSealed);
        Assert.IsTrue(typeof(Paragraph).IsSealed);
        Assert.IsTrue(typeof(ModelNode).IsAssignableFrom(typeof(TextBody)));
        Assert.IsTrue(typeof(ModelNode).IsAssignableFrom(typeof(Paragraph)));
        Assert.IsEmpty(typeof(TextBody).GetConstructors());
    }

    // ---- Test host ----

    /// <summary>A node that holds one text body, standing in for the shapes and table cells of T11.01.08.</summary>
    private sealed class TextHost : ModelNode
    {
        private TextBody? _body;

        public void SetBody(TextBody body)
        {
            SetChild(ref _body, body);
        }
    }

    /// <summary>The hosts of a presentation, so that the bodies they hold are versioned.</summary>
    private sealed class TextHostCollection : ModelCollection<TextHost>
    {
        public TextHostCollection(Presentation owner)
            : base(owner)
        {
        }

        public TextHost Add(TextHost host)
        {
            AttachLast(host);
            return host;
        }
    }
}
