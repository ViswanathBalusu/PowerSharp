// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// Tests of the inline items of a paragraph and of text validation: the closed hierarchy of runs, line breaks, fields, math and
/// preserved content, their agent lengths, the character rules of run text, deterministic field GUIDs and the item methods of
/// <see cref="Paragraph"/> and <see cref="TextBody"/> (T11.01.03, FR-TXT-002, FR-TXT-003, FR-TXT-004, FR-TXT-011, FR-TXT-012,
/// FR-TXT-013, spec 11 sections 3.2, 3.3 and 6.5).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-002")]
[Requirement("FR-TXT-003")]
[Requirement("FR-TXT-004")]
[Requirement("FR-TXT-010")]
[Requirement("FR-TXT-011")]
[Requirement("FR-TXT-012")]
[Requirement("FR-TXT-013")]
[Requirement("FR-TXT-014")]
public sealed class InlineItemTests
{
    private const string MathNamespace = "http://schemas.microsoft.com/office/drawing/2010/main";

    // ---- Fixtures ----

    /// <summary>Returns a body held by a node of <paramref name="presentation"/>, so that its mutations are versioned.</summary>
    private static TextBody NewAttachedBody(Presentation presentation)
    {
        var hosts = new TextHostCollection(presentation);
        TextHost host = hosts.Add(new TextHost());
        var body = new TextBody();
        host.SetBody(body);
        body.MarkLayoutClean();
        return body;
    }

    private static (Presentation Presentation, Paragraph Paragraph) NewAttachedParagraph()
    {
        var presentation = new Presentation();
        TextBody body = NewAttachedBody(presentation);
        return (presentation, body.Paragraphs[0]);
    }

    private static PreservedPayload MathPayload()
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            MathNamespace,
            "m",
            "<a14:m><m:oMath/></a14:m>",
            prefix: "a14");
    }

    private static PreservedPayload UnknownPayload()
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            "urn:example:inline",
            "marker",
            "<x:marker xmlns:x=\"urn:example:inline\"/>",
            prefix: "x");
    }

    private static string Hex(char c)
    {
        return "U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture);
    }

    private static string AgentText(InlineItem item)
    {
        var builder = new StringBuilder();
        item.AppendAgentText(builder);
        return builder.ToString();
    }

    // ---- Run text: separators (FR-TXT-003) ----

    [TestMethod]
    [DataRow('\n')]
    [DataRow('\r')]
    [DataRow('\u000B')]
    [DataRow('\u2028')]
    [DataRow('\u2029')]
    public void RunText_WithLineOrParagraphSeparator_ThrowsNamingCodePointAndIndex(char separator)
    {
        string text = "abc" + separator + "def";

        ArgumentException created = Assert.ThrowsExactly<ArgumentException>(() => new Run(text));
        StringAssert.Contains(created.Message, Hex(separator));
        StringAssert.Contains(created.Message, "index 3");
        Assert.AreEqual("text", created.ParamName);

        var run = new Run("keep");
        ArgumentException set = Assert.ThrowsExactly<ArgumentException>(() => run.Text = text);
        StringAssert.Contains(set.Message, Hex(separator));
        StringAssert.Contains(set.Message, "index 3");
        Assert.AreEqual("value", set.ParamName);
        Assert.AreEqual("keep", run.Text, "A refused value changes nothing.");
    }

    [TestMethod]
    [DataRow('\n')]
    [DataRow('\u2029')]
    public void AppendRun_WithSeparator_ThrowsAndAddsNothing(char separator)
    {
        (Presentation presentation, Paragraph paragraph) = NewAttachedParagraph();
        long version = presentation.Version;

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => paragraph.AppendRun("x" + separator));

        StringAssert.Contains(exception.Message, Hex(separator));
        StringAssert.Contains(exception.Message, "index 1");
        Assert.IsEmpty(paragraph.Items);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(paragraph.Body!.IsLayoutDirty);
    }

    // ---- Run text: XML characters and surrogates (FR-TXT-004) ----

    [TestMethod]
    [DataRow('\u0000')]
    [DataRow('\u0001')]
    [DataRow('\u0008')]
    [DataRow('\u000C')]
    [DataRow('\u000E')]
    [DataRow('\u001F')]
    [DataRow('\uFFFE')]
    [DataRow('\uFFFF')]
    public void RunText_WithCharacterXmlDoesNotAllow_ThrowsNamingCodePointAndIndex(char invalid)
    {
        string text = "ab" + invalid;

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new Run(text));

        StringAssert.Contains(exception.Message, Hex(invalid));
        StringAssert.Contains(exception.Message, "index 2");
        StringAssert.Contains(exception.Message, "XML 1.0");
    }

    [TestMethod]
    public void RunText_WithUnpairedSurrogates_ThrowsNamingCodePointAndIndex()
    {
        (string Text, char CodeUnit, int Index)[] cases =
        [
            ("a\uD83D", '\uD83D', 1),
            ("a\uD83Db", '\uD83D', 1),
            ("\uDE00a", '\uDE00', 0),
            ("ab\uDE00\uD83D", '\uDE00', 2),
            ("\uD83D\uD83D\uDE00", '\uD83D', 0),
        ];

        foreach ((string text, char codeUnit, int index) in cases)
        {
            ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new Run(text));
            StringAssert.Contains(exception.Message, Hex(codeUnit));
            StringAssert.Contains(exception.Message, "index " + index.ToString(CultureInfo.InvariantCulture));
            StringAssert.Contains(exception.Message, "unpaired surrogate");
        }
    }

    [TestMethod]
    public void RunText_AcceptsTabPairedSurrogatesAndOtherCharacters()
    {
        string text = "a\tb \u00A0\u0085\uD83D\uDE00\uE000\uFFFD\uD7FF  ";

        var run = new Run(text);
        run.Text = "\t";

        Assert.AreEqual("\t", run.Text);
        Assert.AreEqual(text, new Run(text).Text, "Text is kept exactly, white space included.");
        Assert.AreEqual(string.Empty, new Run(string.Empty).Text);
    }

    [TestMethod]
    public void RunText_Null_ThrowsArgumentNull()
    {
        Assert.AreEqual("text", Assert.ThrowsExactly<ArgumentNullException>(() => new Run(null!)).ParamName);
        var run = new Run("a");
        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentNullException>(() => run.Text = null!).ParamName);
    }

    [TestMethod]
    public void FieldCachedText_FollowsTheRulesOfRunText()
    {
        var field = new TextField(FieldType.SlideNumber) { CachedText = "4\t" };

        ArgumentException separator = Assert.ThrowsExactly<ArgumentException>(() => field.CachedText = "1\n2");
        ArgumentException invalid = Assert.ThrowsExactly<ArgumentException>(() => field.CachedText = "\u0001");

        StringAssert.Contains(separator.Message, "U+000A");
        StringAssert.Contains(invalid.Message, "U+0001");
        Assert.AreEqual("4\t", field.CachedText);
    }

    // ---- Agent length (spec 11 section 6.5) ----

    [TestMethod]
    public void AgentLength_OfEveryItemKind()
    {
        var run = new Run("Hi \uD83D\uDE00");
        var lineBreak = new LineBreak();
        var field = new TextField(FieldType.DateTime);
        var math = new MathItem(MathPayload());
        var preserved = new PreservedInline(UnknownPayload());

        Assert.AreEqual(5, run.AgentLength, "A run counts UTF-16 code units of its text.");
        Assert.AreEqual(1, lineBreak.AgentLength);
        Assert.AreEqual(0, field.AgentLength, "A field without cached text contributes nothing.");
        field.CachedText = "12/11/2026";
        Assert.AreEqual(10, field.AgentLength);
        Assert.AreEqual(1, math.AgentLength);
        Assert.AreEqual(1, preserved.AgentLength);

        Assert.AreEqual("Hi \uD83D\uDE00", AgentText(run));
        Assert.AreEqual("\n", AgentText(lineBreak));
        Assert.AreEqual("12/11/2026", AgentText(field));
        Assert.AreEqual("\uFFFC", AgentText(math));
        Assert.AreEqual("\uFFFC", AgentText(preserved));
    }

    [TestMethod]
    public void AgentLength_FollowsTextChanges()
    {
        var run = new Run("abc");

        run.Text = "abcdef";

        Assert.AreEqual(6, run.AgentLength);
    }

    // ---- Closed hierarchy (FR-TXT-002) ----

    [TestMethod]
    public void InlineItem_IsAClosedHierarchyOfFiveSealedKinds()
    {
        Type[] kinds =
        [
            .. typeof(InlineItem).Assembly.GetTypes()
                .Where(static type => type != typeof(InlineItem) && typeof(InlineItem).IsAssignableFrom(type))
                .OrderBy(static type => type.Name, StringComparer.Ordinal),
        ];

        CollectionAssert.AreEqual(
            new[] { typeof(LineBreak), typeof(MathItem), typeof(PreservedInline), typeof(Run), typeof(TextField) },
            kinds);
        Assert.IsTrue(kinds.All(static type => type.IsSealed));
        Assert.IsTrue(typeof(InlineItem).IsAbstract);
        Assert.IsTrue(typeof(ModelNode).IsAssignableFrom(typeof(InlineItem)));
        Assert.IsFalse(
            typeof(InlineItem).GetConstructors(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                .Any(static constructor => constructor.IsPublic || constructor.IsFamily || constructor.IsFamilyOrAssembly),
            "Only the assembly can derive from InlineItem.");
        Assert.AreEqual("PowerSharp.Equations", typeof(MathItem).Namespace, "MathItem is declared once, in PowerSharp.Equations (C5).");
        Assert.IsEmpty(typeof(MathItem).GetConstructors());
        Assert.IsEmpty(typeof(PreservedInline).GetConstructors());
    }

    [TestMethod]
    public void ExhaustiveSwitch_OverTheFiveKinds()
    {
        InlineItem[] items = [new Run("a"), new LineBreak(), new TextField(FieldType.Footer), new MathItem(MathPayload()), new PreservedInline(UnknownPayload())];

        string[] names = [.. items.Select(static item => item switch
        {
            Run => "run",
            LineBreak => "break",
            TextField => "field",
            MathItem => "math",
            PreservedInline => "preserved",
            _ => throw new InvalidOperationException("Unexpected kind."),
        })];

        string[] expected = ["run", "break", "field", "math", "preserved"];
        CollectionAssert.AreEqual(expected, names);
    }

    // ---- Math and preserved inline content (FR-TXT-012, FR-TXT-013) ----

    [TestMethod]
    public void MathItem_KeepsItsXmlVerbatim_AndRefusesOtherElements()
    {
        PreservedPayload xml = MathPayload();

        var math = new MathItem(xml);

        Assert.AreSame(xml, math.Xml);
        Assert.AreEqual("<a14:m><m:oMath/></a14:m>", math.Xml!.Text);
        Assert.ThrowsExactly<ArgumentNullException>(() => new MathItem(null!));
        Assert.AreEqual("xml", Assert.ThrowsExactly<ArgumentException>(() => new MathItem(UnknownPayload())).ParamName);
        Assert.ThrowsExactly<ArgumentException>(() => new MathItem(PreservedPayload.CreateRecord(PreservedAnchor.BeforeChild(0), "RT_Math", [1])));
    }

    [TestMethod]
    public void PreservedInline_KeepsItsPayload_AndRefusesBinaryAndAttributePayloads()
    {
        PreservedPayload payload = UnknownPayload();

        var preserved = new PreservedInline(payload);

        Assert.AreSame(payload, preserved.Payload);
        Assert.ThrowsExactly<ArgumentNullException>(() => new PreservedInline(null!));
        Assert.ThrowsExactly<ArgumentException>(() => new PreservedInline(PreservedPayload.CreateRecord(PreservedAnchor.BeforeChild(0), "RT_Unknown", [1])));
        var attribute = PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Attribute, PreservedAnchor.Attributes, null, "foo", "1");
        Assert.AreEqual("payload", Assert.ThrowsExactly<ArgumentException>(() => new PreservedInline(attribute)).ParamName);
    }

    [TestMethod]
    public void MathAndPreservedItems_CanBeInsertedMovedAndRemoved()
    {
        (Presentation presentation, Paragraph paragraph) = NewAttachedParagraph();
        paragraph.AppendRun("x = ");
        var math = new MathItem(MathPayload());
        var preserved = new PreservedInline(UnknownPayload());

        paragraph.InsertItem(1, math);
        paragraph.InsertItem(0, preserved);

        CollectionAssert.AreEqual(new object[] { preserved, paragraph.Items[1], math }, paragraph.Items.ToArray());
        Assert.AreSame(paragraph, math.Paragraph);
        long version = presentation.Version;
        paragraph.RemoveItemAt(2);
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsNull(math.Parent);
    }

    // ---- Field GUIDs (FR-TXT-011) ----

    [TestMethod]
    public void FieldIds_AreDeterministic_ForTwoPresentationsWithTheSameSeed()
    {
        var seed = new Guid("6f2b1c9e-0a4d-4b8e-9c3a-5d7e1f203a41");

        Guid[] first = CreateFieldIds(seed);
        Guid[] second = CreateFieldIds(seed);
        Guid[] other = CreateFieldIds(new Guid("11111111-2222-3333-4444-555555555555"));

        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AllItemsAreUnique(first);
        Assert.IsFalse(first.Contains(Guid.Empty));
        CollectionAssert.AreNotEqual(first, other);
        Assert.AreEqual(GuidIdAllocator.CreateNameBased(seed, "field:1"), first[0]);
        Assert.AreEqual(GuidIdAllocator.CreateNameBased(seed, "field:2"), first[1]);
    }

    private static Guid[] CreateFieldIds(Guid seed)
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = seed });
        TextBody body = NewAttachedBody(presentation);
        Paragraph paragraph = body.Paragraphs[0];
        TextField slideNumber = paragraph.AppendField(FieldType.SlideNumber);
        TextField date = paragraph.AppendField(FieldType.DateTime);
        var inserted = new TextField(FieldType.Footer);
        paragraph.InsertItem(0, inserted);
        return [slideNumber.Id, date.Id, inserted.Id];
    }

    [TestMethod]
    public void FieldId_FromTheFile_IsKept()
    {
        var fileId = new Guid("A1B2C3D4-0000-4000-8000-000000000001");
        (_, Paragraph paragraph) = NewAttachedParagraph();
        var field = new TextField(fileId, FieldType.SlideNumber);

        paragraph.InsertItem(0, field);

        Assert.AreEqual(fileId, field.Id);
    }

    [TestMethod]
    public void FieldId_OfADetachedField_IsEmptyUntilItBelongsToAPresentation()
    {
        var seed = new Guid("0f0e0d0c-0b0a-4908-8706-050403020100");
        var detached = new Paragraph();
        TextField field = detached.AppendField(FieldType.SlideNumber);

        Assert.AreEqual(Guid.Empty, field.Id);
        Assert.IsFalse(field.HasId);

        var presentation = Presentation.Create(new CreateOptions { IdSeed = seed });
        TextBody body = NewAttachedBody(presentation);
        body.AddParagraph(detached);

        Assert.AreEqual(GuidIdAllocator.CreateNameBased(seed, "field:1"), field.Id, "Reading the GUID inside a presentation assigns it.");
        Assert.AreEqual(field.Id, field.Id, "Once assigned it stays.");
    }

    [TestMethod]
    public void TextField_DefaultsAndTypeChanges()
    {
        (Presentation presentation, Paragraph paragraph) = NewAttachedParagraph();
        TextField field = paragraph.AppendField(FieldType.DateTimeFormat(3));
        paragraph.Body!.MarkLayoutClean();
        long version = presentation.Version;

        Assert.AreEqual(string.Empty, field.CachedText);
        Assert.IsNull(field.ParagraphProperties);
        Assert.AreEqual(3, field.Type.DateTimeFormatNumber);

        field.Type = FieldType.SlideNumber;
        field.Type = FieldType.SlideNumber;
        field.CachedText = "7";
        field.CachedText = "7";

        Assert.AreEqual(version + 2, presentation.Version, "Each change records once; setting the same value records nothing.");
        Assert.IsTrue(paragraph.Body.IsLayoutDirty);
    }

    [TestMethod]
    public void TextField_ParagraphProperties_AreOwnedWhenSet()
    {
        var field = new TextField(FieldType.Header);
        var properties = new ParagraphProperties { Level = 2 };

        field.SetParagraphProperties(properties);

        Assert.AreSame(properties, field.ParagraphProperties);
        Assert.AreSame(field, properties.Parent);
        field.SetParagraphProperties(null);
        Assert.IsNull(field.ParagraphProperties);
        Assert.IsNull(properties.Parent);
    }

    // ---- Paragraph items ----

    [TestMethod]
    public void AppendMethods_AddItemsInOrder_AndRunsSkipsOtherKinds()
    {
        var paragraph = new Paragraph();

        Run first = paragraph.AppendRun("Hello");
        LineBreak lineBreak = paragraph.AppendLineBreak();
        TextField field = paragraph.AppendField(FieldType.SlideNumber);
        Run last = paragraph.AppendRun("World");

        CollectionAssert.AreEqual(new InlineItem[] { first, lineBreak, field, last }, paragraph.Items.ToArray());
        CollectionAssert.AreEqual(new[] { first, last }, paragraph.Runs.ToArray());
        Assert.IsTrue(paragraph.Items.All(item => ReferenceEquals(item.Parent, paragraph)));
    }

    [TestMethod]
    public void AppendMethods_CopyThePropertiesTheyAreGiven()
    {
        (_, Paragraph paragraph) = NewAttachedParagraph();
        paragraph.EndProperties.Bold = true;

        Run run = paragraph.AppendRun("a", paragraph.EndProperties);
        LineBreak lineBreak = paragraph.AppendLineBreak(paragraph.EndProperties);
        TextField field = paragraph.AppendField(FieldType.Footer, paragraph.EndProperties);
        Run plain = paragraph.AppendRun("b");

        foreach (RunProperties properties in new[] { run.Properties, lineBreak.Properties, field.Properties })
        {
            Assert.AreNotSame(paragraph.EndProperties, properties);
            Assert.IsTrue(properties.Bold);
        }

        Assert.AreSame(run, run.Properties.Parent);
        Assert.IsNull(plain.Properties.Bold);
        paragraph.EndProperties.Bold = false;
        Assert.IsTrue(run.Properties.Bold, "The copy is independent of its source.");
    }

    [TestMethod]
    public void EveryItemMutation_IncrementsVersionOnce_AndMarksTheBodyLayoutDirty()
    {
        (Action<Paragraph> Mutate, string Name)[] mutations =
        [
            (static p => p.AppendRun("x"), "AppendRun"),
            (static p => p.AppendLineBreak(), "AppendLineBreak"),
            (static p => p.AppendField(FieldType.SlideNumber), "AppendField"),
            (static p => p.InsertItem(1, new Run("y")), "InsertItem"),
            (static p => p.RemoveItemAt(0), "RemoveItemAt"),
            (static p => ((Run)p.Items[0]).Text = "changed", "Run.Text"),
            (static p => ((Run)p.Items[0]).Properties.Italic = true, "Run.Properties"),
            (static p => ((LineBreak)p.Items[1]).Properties.Size = PowerSharp.Primitives.Length.FromPoints(20), "LineBreak.Properties"),
        ];

        foreach ((Action<Paragraph> mutate, string name) in mutations)
        {
            (Presentation presentation, Paragraph paragraph) = NewAttachedParagraph();
            paragraph.AppendRun("first");
            paragraph.AppendLineBreak();
            paragraph.Body!.MarkLayoutClean();
            long before = presentation.Version;

            mutate(paragraph);

            Assert.AreEqual(before + 1, presentation.Version, name);
            Assert.IsTrue(paragraph.Body.IsLayoutDirty, name);
        }
    }

    [TestMethod]
    public void RunText_SetToTheSameValue_RecordsNothing()
    {
        (Presentation presentation, Paragraph paragraph) = NewAttachedParagraph();
        Run run = paragraph.AppendRun("same");
        paragraph.Body!.MarkLayoutClean();
        long version = presentation.Version;

        run.Text = "same";

        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(paragraph.Body.IsLayoutDirty);
    }

    [TestMethod]
    public void InsertItem_ValidatesArgumentsAndOwnership()
    {
        (Presentation presentation, Paragraph paragraph) = NewAttachedParagraph();
        Run owned = paragraph.AppendRun("a");
        var other = new Paragraph();
        long version = presentation.Version;

        Assert.AreEqual("item", Assert.ThrowsExactly<ArgumentNullException>(() => paragraph.InsertItem(0, null!)).ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => paragraph.InsertItem(-1, new Run("b")));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => paragraph.InsertItem(2, new Run("b")));
        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => other.InsertItem(0, owned));
        StringAssert.Contains(exception.Message, "Run");
        Assert.ThrowsExactly<InvalidOperationException>(() => paragraph.InsertItem(0, owned));

        Assert.AreEqual(version, presentation.Version);
        Assert.HasCount(1, paragraph.Items);
        Assert.IsEmpty(other.Items);
    }

    [TestMethod]
    public void RemoveItemAt_DetachesTheItem_WhichCanBeInsertedElsewhere()
    {
        (_, Paragraph paragraph) = NewAttachedParagraph();
        Run run = paragraph.AppendRun("move me");
        var other = new Paragraph();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => paragraph.RemoveItemAt(1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => paragraph.RemoveItemAt(-1));
        paragraph.RemoveItemAt(0);
        other.InsertItem(0, run);

        Assert.IsEmpty(paragraph.Items);
        Assert.AreSame(other, run.Parent);
        Assert.AreEqual("move me", run.Text);
    }

    // ---- Paragraph text through the body (spec 11 section 6.6.1) ----

    [TestMethod]
    public void AddParagraph_WithText_CreatesRunsAndLineBreaksInOneChange()
    {
        var presentation = new Presentation();
        TextBody body = NewAttachedBody(presentation);
        body.Paragraphs[0].EndProperties.Bold = true;
        long version = presentation.Version;

        Paragraph paragraph = body.AddParagraph("One\u000BTwo\u2028\u2028Three\u000B");

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(body.IsLayoutDirty);
        string[] kinds = [.. paragraph.Items.Select(static item => item is Run run ? run.Text : "<br>")];
        string[] expected = ["One", "<br>", "Two", "<br>", "<br>", "Three", "<br>"];
        CollectionAssert.AreEqual(expected, kinds);
        foreach (InlineItem item in paragraph.Items)
        {
            RunProperties properties = item is Run run ? run.Properties : ((LineBreak)item).Properties;
            Assert.IsTrue(properties.Bold, "Text takes the end-of-paragraph properties copied from the neighbour.");
            Assert.AreNotSame(paragraph.EndProperties, properties);
        }
    }

    [TestMethod]
    public void InsertParagraph_WithText_AndNoFormatSource_DeclaresNothing()
    {
        var presentation = new Presentation();
        TextBody body = NewAttachedBody(presentation);
        body.Paragraphs[0].EndProperties.Bold = true;

        Paragraph paragraph = body.InsertParagraph(0, "Plain", FormatSource.None);

        Assert.AreSame(paragraph, body.Paragraphs[0]);
        Run run = paragraph.Runs.Single();
        Assert.AreEqual("Plain", run.Text);
        Assert.IsNull(run.Properties.Bold);
    }

    [TestMethod]
    public void AddParagraph_WithNullOrEmptyText_AddsAnEmptyParagraph()
    {
        var presentation = new Presentation();
        TextBody body = NewAttachedBody(presentation);

        Assert.IsEmpty(body.AddParagraph((string?)null).Items);
        Assert.IsEmpty(body.AddParagraph(string.Empty).Items);
        Assert.IsEmpty(body.InsertParagraph(0, text: null).Items);
        Assert.HasCount(4, body.Paragraphs);
    }

    [TestMethod]
    [DataRow('\n')]
    [DataRow('\r')]
    [DataRow('\u2029')]
    [DataRow('\u0002')]
    public void AddParagraph_WithParagraphSeparatorOrInvalidCharacter_ThrowsAndChangesNothing(char invalid)
    {
        var presentation = new Presentation();
        TextBody body = NewAttachedBody(presentation);
        long version = presentation.Version;

        ArgumentException added = Assert.ThrowsExactly<ArgumentException>(() => body.AddParagraph("ab" + invalid));
        ArgumentException inserted = Assert.ThrowsExactly<ArgumentException>(() => body.InsertParagraph(0, "ab" + invalid));

        StringAssert.Contains(added.Message, Hex(invalid));
        StringAssert.Contains(added.Message, "index 2");
        Assert.AreEqual("text", added.ParamName);
        Assert.AreEqual("text", inserted.ParamName);
        Assert.AreEqual(version, presentation.Version);
        Assert.HasCount(1, body.Paragraphs);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    // ---- Test host ----

    /// <summary>A node that holds one text body, standing in for a shape.</summary>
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
