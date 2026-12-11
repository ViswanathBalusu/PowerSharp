// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Mce;

/// <summary>
/// Tests of the contexts of <see cref="MceXmlReader"/> (T06.03.01): inherited ignorable and process-content sets, prefix resolution in
/// scope (PS0650), the part context, <c>xml:lang</c> and <c>xml:space</c>, the hidden MCE attributes and the depth limit.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-230")]
[Requirement("FR-PKG-231")]
[Requirement("FR-PKG-240")]
[Requirement("FR-PKG-242")]
[Requirement("FR-PKG-244")]
public sealed class MceContextTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string McDeclaration = "xmlns:mc=\"" + Mc + "\"";

    private static readonly string[] s_undeclaredPrefix = ["PS0650"];
    private static readonly string[] s_limitExceeded = ["PS0511"];

    private static OperationScope NewScope(CollectingDiagnosticsSink sink, ResourceLimits? limits = null)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    // These tests are about the contexts, not about what is ignored: the made-up namespaces in them are all understood.
    private static bool UnderstandsEverything(string namespaceUri)
    {
        return true;
    }

    private static MceXmlReader Create(string xml, OperationScope scope)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        return new MceXmlReader(XmlReader.Create(new StringReader(xml), settings), scope, UnderstandsEverything, sink: null, PartName);
    }

    // Moves to the next element with the local name, failing the test when there is none.
    private static void ReadToElement(MceXmlReader reader, string localName)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == localName)
            {
                return;
            }
        }

        Assert.Fail("No element " + localName + ".");
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static string[] Pairs(IReadOnlyList<KeyValuePair<string, string>> values)
    {
        return [.. values.Select(static pair => pair.Key + "=" + pair.Value)];
    }

    private static string[] Namespaces(ReadOnlySpan<MceName> names)
    {
        string[] result = new string[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            result[i] = names[i].NamespaceUri;
        }

        return result;
    }

    private static void AssertItems(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    // ---- Inheritance ----

    [TestMethod]
    public void Ignorable_IsInheritedByDescendantsAndExtendedByTheirOwn()
    {
        string xml =
            "<r " + McDeclaration + " xmlns:a=\"urn:a\" xmlns:b=\"urn:b\" mc:Ignorable=\"a\">"
            + "<c1 mc:Ignorable=\"b\"><g><gg/></g></c1><c2/></r>";
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using MceXmlReader reader = Create(xml, scope);

        ReadToElement(reader, "r");
        Assert.IsTrue(reader.Contexts.IsIgnorable("urn:a"));
        Assert.IsFalse(reader.Contexts.IsIgnorable("urn:b"));

        ReadToElement(reader, "c1");
        Assert.IsTrue(reader.Contexts.IsIgnorable("urn:a"));
        Assert.IsTrue(reader.Contexts.IsIgnorable("urn:b"));

        ReadToElement(reader, "gg");
        Assert.AreEqual(4, reader.Contexts.Depth);
        Assert.IsTrue(reader.Contexts.IsIgnorable("urn:a"));
        Assert.IsTrue(reader.Contexts.IsIgnorable("urn:b"));

        ReadToElement(reader, "c2");
        Assert.AreEqual(2, reader.Contexts.Depth);
        Assert.IsTrue(reader.Contexts.IsIgnorable("urn:a"));
        Assert.IsFalse(reader.Contexts.IsIgnorable("urn:b"));
        AssertItems(Namespaces(reader.Contexts.InScope(MceAttributeKind.Ignorable)), "urn:a");

        while (reader.Read())
        {
        }

        Assert.AreEqual(0, reader.Contexts.Depth);
        Assert.IsFalse(reader.Contexts.IsIgnorable("urn:a"));
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Ignorable_OfAnEmptyElement_EndsWithIt()
    {
        string xml = "<r " + McDeclaration + "><e xmlns:a=\"urn:a\" mc:Ignorable=\"a\"/><f/></r>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope);

        ReadToElement(reader, "e");
        Assert.IsTrue(reader.Contexts.IsIgnorable("urn:a"));

        ReadToElement(reader, "f");
        Assert.IsFalse(reader.Contexts.IsIgnorable("urn:a"));
        Assert.AreEqual(2, reader.Contexts.Depth);
    }

    [TestMethod]
    public void Ignorable_OfASkippedElement_EndsWithIt()
    {
        string xml =
            "<r " + McDeclaration + " xmlns:a=\"urn:a\" xmlns:b=\"urn:b\" mc:Ignorable=\"a\">"
            + "<c1 mc:Ignorable=\"b\"><g><gg/></g>text</c1><c2/></r>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope);

        ReadToElement(reader, "c1");
        reader.Skip();

        Assert.AreEqual("c2", reader.LocalName);
        Assert.AreEqual(2, reader.Contexts.Depth);
        Assert.IsTrue(reader.Contexts.IsIgnorable("urn:a"));
        Assert.IsFalse(reader.Contexts.IsIgnorable("urn:b"));
    }

    [TestMethod]
    public void ProcessContent_IsInheritedByNameAndByWildcard()
    {
        string xml =
            "<r " + McDeclaration + " xmlns:a=\"urn:a\" mc:Ignorable=\"a\" mc:ProcessContent=\"a:wrap\">"
            + "<c1 mc:ProcessContent=\"a:*\"><g/></c1><c2/></r>";
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using MceXmlReader reader = Create(xml, scope);

        ReadToElement(reader, "r");
        Assert.IsTrue(reader.Contexts.IsProcessContent("urn:a", "wrap"));
        Assert.IsFalse(reader.Contexts.IsProcessContent("urn:a", "other"));
        Assert.IsFalse(reader.Contexts.IsProcessContent("urn:b", "wrap"));

        ReadToElement(reader, "g");
        Assert.IsTrue(reader.Contexts.IsProcessContent("urn:a", "wrap"));
        Assert.IsTrue(reader.Contexts.IsProcessContent("urn:a", "other"));

        ReadToElement(reader, "c2");
        Assert.IsTrue(reader.Contexts.IsProcessContent("urn:a", "wrap"));
        Assert.IsFalse(reader.Contexts.IsProcessContent("urn:a", "other"));
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void PreserveElementsAndAttributes_AreInheritedInScope()
    {
        string xml =
            "<r " + McDeclaration + " xmlns:a=\"urn:a\" mc:Ignorable=\"a\" mc:PreserveElements=\"a:keep\">"
            + "<c1 mc:PreserveAttributes=\"a:*\"><g/></c1><c2/></r>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope);

        ReadToElement(reader, "g");
        Assert.IsTrue(reader.Contexts.IsPreservedElement("urn:a", "keep"));
        Assert.IsFalse(reader.Contexts.IsPreservedElement("urn:a", "drop"));
        Assert.IsTrue(reader.Contexts.IsPreservedAttribute("urn:a", "any"));

        ReadToElement(reader, "c2");
        Assert.IsTrue(reader.Contexts.IsPreservedElement("urn:a", "keep"));
        Assert.IsFalse(reader.Contexts.IsPreservedAttribute("urn:a", "any"));
    }

    [TestMethod]
    public void MustUnderstand_AppliesToItsElementOnly()
    {
        string xml =
            "<r " + McDeclaration + " xmlns:a=\"urn:a\" xmlns:b=\"urn:b\" mc:MustUnderstand=\"b a\"><c/></r>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope);

        ReadToElement(reader, "r");
        AssertItems(Namespaces(reader.Contexts.CurrentMustUnderstand), "urn:b", "urn:a");

        ReadToElement(reader, "c");
        Assert.AreEqual(0, reader.Contexts.CurrentMustUnderstand.Length);
    }

    // ---- Prefix resolution ----

    [TestMethod]
    public void PrefixRedefinedInAChild_KeepsTheNamespaceItNamedWhereDeclared()
    {
        string xml =
            "<r " + McDeclaration + " xmlns:x=\"urn:one\" mc:Ignorable=\"x\">"
            + "<c xmlns:x=\"urn:two\"><g/></c>"
            + "<d xmlns:x=\"urn:two\" mc:Ignorable=\"x\"/>"
            + "</r>";
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using MceXmlReader reader = Create(xml, scope);

        ReadToElement(reader, "g");
        Assert.IsTrue(reader.Contexts.IsIgnorable("urn:one"));
        Assert.IsFalse(reader.Contexts.IsIgnorable("urn:two"));

        ReadToElement(reader, "d");
        Assert.IsTrue(reader.Contexts.IsIgnorable("urn:one"));
        Assert.IsTrue(reader.Contexts.IsIgnorable("urn:two"));

        AssertItems(Pairs(reader.PartContext.Ignorable), "x=urn:one", "x=urn:two");
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void PrefixDeclaredOnTheSameElement_AfterTheAttribute_Resolves()
    {
        string xml = "<r mc:Ignorable=\"a\" xmlns:a=\"urn:a\" " + McDeclaration + "/>";
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using MceXmlReader reader = Create(xml, scope);

        ReadToElement(reader, "r");

        Assert.IsTrue(reader.Contexts.IsIgnorable("urn:a"));
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void UndeclaredPrefix_IsReportedWithPs0650AndIgnored()
    {
        string xml = "<r " + McDeclaration + " xmlns:a=\"urn:a\"\n   mc:Ignorable=\"a zz\"/>";
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using MceXmlReader reader = Create(xml, scope);

        ReadToElement(reader, "r");

        CollectionAssert.AreEqual(s_undeclaredPrefix, Codes(sink));
        Diagnostic diagnostic = sink.Diagnostics[0];
        Assert.AreEqual(PartName, diagnostic.Location?.PartName);
        Assert.AreEqual(1, diagnostic.Location?.Line);
        Assert.AreEqual(2, diagnostic.Location?.Column);
        Assert.IsTrue(reader.Contexts.IsIgnorable("urn:a"));
        AssertItems(Namespaces(reader.Contexts.InScope(MceAttributeKind.Ignorable)), "urn:a");
        AssertItems(Pairs(reader.PartContext.Ignorable), "a=urn:a");
    }

    [TestMethod]
    public void PrefixDeclaredOnlyInASibling_IsUndeclared()
    {
        string xml = "<r " + McDeclaration + "><c1 xmlns:p=\"urn:p\"/><c2 mc:Ignorable=\"p\"/></r>";
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using MceXmlReader reader = Create(xml, scope);

        ReadToElement(reader, "c2");

        CollectionAssert.AreEqual(s_undeclaredPrefix, Codes(sink));
        Assert.IsFalse(reader.Contexts.IsIgnorable("urn:p"));
        Assert.IsTrue(reader.PartContext.IsEmpty);
    }

    [TestMethod]
    public void MalformedTokens_AreReportedWithPs0650AndIgnored()
    {
        string xml =
            "<r " + McDeclaration + " xmlns:a=\"urn:a\" mc:Ignorable=\"a:b a\" mc:ProcessContent=\"a:b:c :x a: a:w 1a:w\"/>";
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using MceXmlReader reader = Create(xml, scope);

        ReadToElement(reader, "r");

        AssertItems(Codes(sink), "PS0650", "PS0650", "PS0650", "PS0650", "PS0650");
        AssertItems(Pairs(reader.PartContext.Ignorable), "a=urn:a");
        AssertItems(Pairs(reader.PartContext.ProcessContent), "a:w=urn:a");
        Assert.IsTrue(reader.Contexts.IsProcessContent("urn:a", "w"));
    }

    [TestMethod]
    public void TokensSeparatedByAnyXmlWhiteSpace_AreAllRead()
    {
        string xml =
            "<r " + McDeclaration + " xmlns:a=\"urn:a\" xmlns:b=\"urn:b\" xmlns:c=\"urn:c\" mc:Ignorable=\"&#9; a&#10;b&#13;&#13; c  \"/>";
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using MceXmlReader reader = Create(xml, scope);

        ReadToElement(reader, "r");

        AssertItems(Pairs(reader.PartContext.Ignorable), "a=urn:a", "b=urn:b", "c=urn:c");
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void UnprefixedNames_FollowXmlNamespaces()
    {
        string xml =
            "<r xmlns=\"urn:d\" " + McDeclaration + " mc:ProcessContent=\"w\" mc:PreserveAttributes=\"at\"/>";
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using MceXmlReader reader = Create(xml, scope);

        ReadToElement(reader, "r");

        AssertItems(Pairs(reader.PartContext.ProcessContent), "w=urn:d");
        AssertItems(Pairs(reader.PartContext.PreserveAttributes), "at=");
        Assert.IsEmpty(sink.Diagnostics);
    }

    // ---- Part context ----

    [TestMethod]
    public void PartContext_KeepsEveryValueOnceInFirstSeenOrder()
    {
        string xml =
            "<r " + McDeclaration + " xmlns:a=\"urn:a\" xmlns:b=\"urn:b\" mc:Ignorable=\"b a\" mc:ProcessContent=\"a:w\""
            + " mc:MustUnderstand=\"b\" mc:PreserveElements=\"a:*\" mc:PreserveAttributes=\"b:x\">"
            + "<c mc:Ignorable=\"a\" mc:ProcessContent=\"a:w b:v\" mc:PreserveAttributes=\"b:x b:y\"/></r>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope);
        Assert.IsTrue(reader.PartContext.IsEmpty);

        while (reader.Read())
        {
        }

        McePartContext context = reader.PartContext;
        Assert.IsFalse(context.IsEmpty);
        AssertItems(Pairs(context.Ignorable), "b=urn:b", "a=urn:a");
        AssertItems(Pairs(context.ProcessContent), "a:w=urn:a", "b:v=urn:b");
        AssertItems(Pairs(context.MustUnderstand), "b=urn:b");
        AssertItems(Pairs(context.PreserveElements), "a:*=urn:a");
        AssertItems(Pairs(context.PreserveAttributes), "b:x=urn:b", "b:y=urn:b");
        Assert.IsNotInstanceOfType<List<KeyValuePair<string, string>>>(context.Ignorable);
    }

    // ---- Processed view of attributes ----

    [TestMethod]
    public void MceAttributes_AreNotShown()
    {
        string xml =
            "<e " + McDeclaration + " mc:Ignorable=\"a\" xmlns:a=\"urn:a\" id=\"1\" mc:ProcessContent=\"a:w\" a:x=\"2\" mc:Unknown=\"u\"/>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope);
        ReadToElement(reader, "e");

        Assert.AreEqual(4, reader.AttributeCount);
        var names = new List<string>();
        while (reader.MoveToNextAttribute())
        {
            names.Add(reader.Name + "=" + reader.Value);
        }

        AssertItems(names, "xmlns:mc=" + Mc, "xmlns:a=urn:a", "id=1", "a:x=2");
        Assert.IsTrue(reader.MoveToElement());

        Assert.IsNull(reader.GetAttribute("mc:Ignorable"));
        Assert.IsNull(reader.GetAttribute("Ignorable", Mc));
        Assert.IsNull(reader["mc:Unknown"]);
        Assert.IsFalse(reader.MoveToAttribute("mc:ProcessContent"));
        Assert.IsFalse(reader.MoveToAttribute("ProcessContent", Mc));
        Assert.AreEqual(XmlNodeType.Element, reader.NodeType);
        Assert.AreEqual("1", reader.GetAttribute("id"));
        Assert.AreEqual("2", reader.GetAttribute("x", "urn:a"));
        Assert.AreEqual("2", reader.GetAttribute(3));
        Assert.AreEqual("urn:a", reader[1]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reader.GetAttribute(4));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reader.GetAttribute(-1));

        Assert.IsTrue(reader.MoveToAttribute("id"));
        Assert.IsTrue(reader.MoveToNextAttribute());
        Assert.AreEqual("a:x", reader.Name);
        Assert.IsFalse(reader.MoveToNextAttribute());
        Assert.AreEqual("a:x", reader.Name);

        Assert.IsTrue(reader.MoveToAttribute("x", "urn:a"));
        Assert.AreEqual("2", reader.Value);
        Assert.IsTrue(reader.ReadAttributeValue());
        Assert.AreEqual(XmlNodeType.Text, reader.NodeType);
        Assert.IsFalse(reader.MoveToAttribute("missing"));
        Assert.IsTrue(reader.MoveToFirstAttribute());
        Assert.AreEqual("xmlns:mc", reader.Name);
        reader.MoveToAttribute(2);
        Assert.AreEqual("id", reader.Name);
        Assert.IsTrue(reader.MoveToNextAttribute());
        Assert.AreEqual("a:x", reader.Name);
    }

    [TestMethod]
    public void OuterXml_LeavesTheMceAttributesOut()
    {
        string xml = "<r " + McDeclaration + " xmlns:a=\"urn:a\" mc:Ignorable=\"a\" id=\"1\"><c a:x=\"2\"/></r>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope);
        ReadToElement(reader, "r");

        string outer = reader.ReadOuterXml();

        Assert.DoesNotContain("Ignorable", outer);
        Assert.Contains("id=\"1\"", outer);
        Assert.Contains("a:x=\"2\"", outer);
    }

    [TestMethod]
    public void ElementWithoutMceAttributes_ShowsEveryAttribute()
    {
        string xml = "<r " + McDeclaration + " a=\"1\"><c b=\"2\" d=\"3\"/></r>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope);

        ReadToElement(reader, "c");

        Assert.AreEqual(2, reader.AttributeCount);
        Assert.AreEqual("3", reader.GetAttribute(1));
        Assert.IsTrue(reader.MoveToAttribute("b"));
        Assert.IsTrue(reader.MoveToNextAttribute());
        Assert.AreEqual("d", reader.Name);
    }

    // ---- xml:lang and xml:space ----

    [TestMethod]
    public void XmlLangAndXmlSpace_AreCarriedFromTheContexts()
    {
        string xml =
            "<r xml:lang=\"en-US\" xml:space=\"preserve\"><a>t<b xml:lang=\"de-DE\"><c/></b></a><d xml:lang=\"\" xml:space=\"default\"/></r>";
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using MceXmlReader reader = Create(xml, scope);

        Assert.AreEqual(string.Empty, reader.XmlLang);
        Assert.AreEqual(XmlSpace.None, reader.XmlSpace);

        ReadToElement(reader, "r");
        Assert.AreEqual("en-US", reader.XmlLang);
        Assert.AreEqual(XmlSpace.Preserve, reader.XmlSpace);

        ReadToElement(reader, "a");
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(XmlNodeType.Text, reader.NodeType);
        Assert.AreEqual("en-US", reader.XmlLang);

        ReadToElement(reader, "c");
        Assert.AreEqual("de-DE", reader.XmlLang);
        Assert.AreEqual(XmlSpace.Preserve, reader.XmlSpace);
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(XmlNodeType.EndElement, reader.NodeType);
        Assert.AreEqual("de-DE", reader.XmlLang);
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(XmlNodeType.EndElement, reader.NodeType);
        Assert.AreEqual("a", reader.LocalName);
        Assert.AreEqual("en-US", reader.XmlLang);

        ReadToElement(reader, "d");
        Assert.AreEqual(string.Empty, reader.XmlLang);
        Assert.AreEqual(XmlSpace.Default, reader.XmlSpace);
    }

    // ---- Depth ----

    [TestMethod]
    public void DepthAtTheLimit_Succeeds()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlDepth = 4 };
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);
        using MceXmlReader reader = Create("<a><b><c><d/></c></b></a>", scope);

        ReadToElement(reader, "d");

        Assert.AreEqual(4, reader.Contexts.Depth);
    }

    [TestMethod]
    public void DepthOverTheLimit_FailsWithMaxXmlDepth()
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlDepth = 3 };
        using OperationScope scope = NewScope(sink, limits);
        using MceXmlReader reader = Create("<a><b><c><d/></c></b></a>", scope);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadToElement(reader, "never"));

        Assert.AreEqual(LimitIds.MaxXmlDepth, exception.LimitId);
        Assert.AreEqual(3L, exception.ConfiguredValue);
        Assert.AreEqual(4L, exception.ObservedValue);
        Assert.AreEqual(PartName, exception.Location?.PartName);
        Assert.AreEqual(1, exception.Location?.Line);
        Assert.AreEqual(11, exception.Location?.Column);
        CollectionAssert.AreEqual(s_limitExceeded, Codes(sink));
    }

    [TestMethod]
    public void Depth_CountsAlternateContentAndBranches()
    {
        string xml =
            "<a " + McDeclaration + "><mc:AlternateContent><mc:Choice Requires=\"x\"><x/></mc:Choice></mc:AlternateContent></a>";
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlDepth = 3 };
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);
        using MceXmlReader reader = Create(xml, scope);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadToElement(reader, "never"));

        Assert.AreEqual(LimitIds.MaxXmlDepth, exception.LimitId);
        Assert.AreEqual(4L, exception.ObservedValue);
    }

    [TestMethod]
    public void DeepNesting_FailsBeforeTheContextsGrowPastTheLimit()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlDepth = 64 };
        string xml = string.Concat(Enumerable.Repeat("<e>", 10_000)) + string.Concat(Enumerable.Repeat("</e>", 10_000));
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);
        using MceXmlReader reader = Create(xml, scope);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadToElement(reader, "never"));

        Assert.AreEqual(65L, exception.ObservedValue);
        Assert.AreEqual(64, reader.Contexts.Depth);
    }

    // ---- Over the safe reader ----

    [TestMethod]
    public void OverTheSafeReader_ReportsWithThePartName()
    {
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<r " + McDeclaration + " mc:Ignorable=\"zz\"><c/></r>";
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using var reader = new MceXmlReader(SafeXml.CreateReader(input, SafeXmlReaderOptions.Default, scope, PartName), scope, UnderstandsEverything, sink: null, PartName);

        while (reader.Read())
        {
        }

        CollectionAssert.AreEqual(s_undeclaredPrefix, Codes(sink));
        Assert.AreEqual(PartName, sink.Diagnostics[0].Location?.PartName);
        Assert.AreEqual(2, sink.Diagnostics[0].Location?.Line);
        Assert.AreEqual(ReadState.EndOfFile, reader.ReadState);
    }
}
