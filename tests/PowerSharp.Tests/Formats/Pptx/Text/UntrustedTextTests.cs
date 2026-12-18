// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>
/// Tests of the guarantees that make the text of a document data and nothing else (T11.25.02, FR-TXT-343, FR-TXT-344, AI8): reading a body never evaluates a field, never
/// resolves, fetches or opens the target of a hyperlink, never runs an action, and keeps what the document says as the strings it says; and a numeric character reference to a
/// character that XML 1.0 forbids becomes U+FFFD, with PS0692 from the XML reader policy of chapter 06 and with PS1103 from the text reader when a reader stack hands it on.
/// The documents are written by hand; a hyperlink host whose every binding fails the test proves that no lookup beyond the relationships of the part was made.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-343")]
[Requirement("FR-TXT-344")]
public sealed class UntrustedTextTests
{
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";

    // ---- Fixtures ----------------------------------------------------------------------------------------------------------------------

    // A host over the relationships of the part whose every binding to the rest of the package or the model fails the test when it is asked: what the reader may do with an
    // external target is keep it, and what it may do with an action is read it.
    private static (RelationshipHyperlinkHost Host, RelationshipCollection Relationships, List<string> Lookups) NewHost()
    {
        var lookups = new List<string>();
        var relationships = new RelationshipCollection(PartName.Parse(TextReadHarness.PartName));
        var bindings = new HyperlinkPartBindings
        {
            SlideOfPart = part => Fail<Slide?>(lookups, "slide " + part.Value),
            PartOfSlide = _ => Fail<PartName?>(lookups, "part of slide"),
            CustomShowById = id => Fail<CustomShow?>(lookups, "custom show " + id),
            ReadAudio = part => Fail<ReadOnlyMemory<byte>?>(lookups, "audio " + part.Value),
            AddAudio = _ => Fail<PartName>(lookups, "add audio"),
        };
        return (new RelationshipHyperlinkHost(relationships, bindings), relationships, lookups);
    }

    private static T Fail<T>(List<string> lookups, string what)
    {
        lookups.Add(what);
        Assert.Fail("The reader asked the package or the model for " + what + "; text is data and nothing is looked up for it.");
        return default!;
    }

    private static string Body(string paragraphs)
    {
        return "<a:txBody><a:bodyPr/>" + paragraphs + "</a:txBody>";
    }

    // ---- Hyperlinks --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("file:///C:/Windows/win.ini")]
    [DataRow("\\\\attacker\\share\\payload.exe")]
    [DataRow("http://127.0.0.1:9/ping")]
    [DataRow("http://169.254.169.254/latest/meta-data/")]
    [DataRow("javascript:alert(1)")]
    [DataRow("ftp://example.invalid/pub/file")]
    [DataRow("mailto:someone@example.invalid")]
    [DataRow("C:\\Windows\\System32\\calc.exe")]
    public void ExternalHyperlinkTargets_AreKeptAsStrings_AndNeverResolvedOrOpened(string target)
    {
        (RelationshipHyperlinkHost host, RelationshipCollection relationships, List<string> lookups) = NewHost();
        Relationship relationship = relationships.Add(HyperlinkType, target, TargetMode.External, "rId1");
        using TextReadHarness harness = new(Body("<a:p><a:r><a:rPr><a:hlinkClick r:id=\"rId1\"/><a:hlinkMouseOver r:id=\"rId1\"/></a:rPr><a:t>click</a:t></a:r></a:p>"));

        TextBody body = TextBodyReader.Read(harness.Context, harness.Reader, host, out _, harness.Recorder);

        Run run = body.Paragraphs[0].Runs.Single();
        Assert.AreEqual("click", run.Text);
        Assert.IsNotNull(run.Properties.ClickHyperlink);
        Assert.IsNotNull(run.Properties.HoverHyperlink);
        foreach (Hyperlink link in new[] { run.Properties.ClickHyperlink!, run.Properties.HoverHyperlink! })
        {
            string?[] kept = [link.Url, link.Path, link.RawTarget];
            CollectionAssert.Contains(kept, target, "The target is data that the model keeps as it was written.");
        }

        // The relationship is the string that the document holds: external, unresolved, unchanged.
        Assert.AreEqual(TargetMode.External, relationship.TargetMode);
        Assert.AreEqual(target, relationship.Target);
        Assert.IsNull(relationship.ResolvedTarget);
        Assert.IsEmpty(lookups);
        harness.Sink.AssertNone("PS0511");
    }

    [TestMethod]
    [DataRow("ppaction://program")]
    [DataRow("ppaction://macro?name=Auto_Open")]
    [DataRow("ppaction://hlinkfile")]
    [DataRow("ppaction://ole?verb=0")]
    [DataRow("ppaction://noaction")]
    public void HyperlinkActions_AreReadAsData_AndNothingIsStarted(string action)
    {
        (RelationshipHyperlinkHost host, RelationshipCollection relationships, List<string> lookups) = NewHost();
        _ = relationships.Add(HyperlinkType, "file:///C:/Users/Public/run.exe", TargetMode.External, "rId1");
        using TextReadHarness harness = new(Body("<a:p><a:r><a:rPr><a:hlinkClick r:id=\"rId1\" action=\"" + action + "\"/></a:rPr><a:t>go</a:t></a:r></a:p>"));

        TextBody body = TextBodyReader.Read(harness.Context, harness.Reader, host, out _, harness.Recorder);

        Run run = body.Paragraphs[0].Runs.Single();
        Assert.AreEqual("go", run.Text);
        Assert.IsNotNull(run.Properties.ClickHyperlink);
        Assert.IsEmpty(lookups);
    }

    [TestMethod]
    public void AHyperlinkWithAnUnknownRelationship_IsDroppedWithoutALookup()
    {
        (RelationshipHyperlinkHost host, _, List<string> lookups) = NewHost();
        using TextReadHarness harness = new(Body("<a:p><a:r><a:rPr><a:hlinkClick r:id=\"rId99\"/></a:rPr><a:t>x</a:t></a:r></a:p>"));

        TextBody body = TextBodyReader.Read(harness.Context, harness.Reader, host, out _, harness.Recorder);

        Assert.AreEqual("x", body.Paragraphs[0].Runs.Single().Text);
        Assert.IsEmpty(lookups);
    }

    // ---- Fields ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("slidenum", "99", FieldKind.SlideNumber)]
    [DataRow("datetime1", "last Monday", FieldKind.DateTime)]
    [DataRow("datetimeFigureOut", "1/1/1999", FieldKind.DateTime)]
    [DataRow("footer", "see https://example.invalid/", FieldKind.Footer)]
    [DataRow("https://example.invalid/{id}", "stale", FieldKind.Unknown)]
    [DataRow("file:///C:/Windows/win.ini", "stale", FieldKind.Unknown)]
    [DataRow("\\\\attacker\\share", "stale", FieldKind.Unknown)]
    [DataRow("=cmd|' /C calc'!A0", "stale", FieldKind.Unknown)]
    public void Fields_AreNeverEvaluatedOnRead_TypeAndCachedTextStayAsWritten(string type, string cached, FieldKind kind)
    {
        (RelationshipHyperlinkHost host, _, List<string> lookups) = NewHost();
        string xml = "<a:p><a:fld id=\"{11111111-2222-3333-4444-555555555555}\" type=\"" + System.Security.SecurityElement.Escape(type) + "\"><a:t>"
            + System.Security.SecurityElement.Escape(cached) + "</a:t></a:fld></a:p>";
        using TextReadHarness harness = new(Body(xml));

        TextBody body = TextBodyReader.Read(harness.Context, harness.Reader, host, out _, harness.Recorder);

        var field = (TextField)body.Paragraphs[0].Items.Single();
        Assert.AreEqual(type, field.Type.Token);
        Assert.AreEqual(kind, field.Type.Kind);
        Assert.AreEqual(cached, field.CachedText, "The cached text is what the field showed; reading it computes nothing.");
        Assert.IsEmpty(lookups);
        harness.Sink.AssertNone("PS1111");
    }

    [TestMethod]
    [DataRow("=cmd|' /C calc'!A0")]
    [DataRow("<script>alert(1)</script>")]
    [DataRow("${jndi:ldap://example.invalid/a}")]
    [DataRow("{{7*7}} %USERPROFILE% $(whoami) `id`")]
    [DataRow("file:///etc/passwd http://127.0.0.1/")]
    [DataRow("ppaction://program")]
    public void TextContent_IsLiteral_WhateverItLooksLike(string text)
    {
        (RelationshipHyperlinkHost host, _, List<string> lookups) = NewHost();
        using TextReadHarness harness = new(Body("<a:p><a:r><a:t>" + System.Security.SecurityElement.Escape(text) + "</a:t></a:r></a:p>"));

        TextBody body = TextBodyReader.Read(harness.Context, harness.Reader, host, out _, harness.Recorder);

        Assert.AreEqual(text, body.Paragraphs[0].Runs.Single().Text);
        Assert.IsEmpty(lookups);
        Assert.IsFalse(body.Paragraphs[0].Runs.Single().Properties.HasPreserved);
        harness.Sink.AssertNone();
    }

    // ---- Invalid character references ----------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("&#1;", 1)]
    [DataRow("&#x8;", 1)]
    [DataRow("&#xFFFE;", 1)]
    [DataRow("&#xFFFF;", 1)]
    [DataRow("&#xD800;", 1)]
    [DataRow("&#xDFFF;", 1)]
    [DataRow("&#0;", 1)]
    [DataRow("&#1;&#2;&#3;", 3)]
    public void AnInvalidCharacterReference_BecomesU_FFFD_AccordingToTheXmlReaderPolicy(string reference, int count)
    {
        (RelationshipHyperlinkHost host, _, _) = NewHost();
        using TextReadHarness harness = new(Body("<a:p><a:r><a:t>a" + reference + "b</a:t></a:r></a:p>"));

        TextBody body = TextBodyReader.Read(harness.Context, harness.Reader, host, out _, harness.Recorder);
        harness.Finish();

        Assert.AreEqual("a" + new string('\uFFFD', count) + "b", body.Paragraphs[0].Runs.Single().Text);

        // Chapter 06 replaces the characters while it reads the part again, and says how many it replaced.
        harness.Sink.AssertArgument("PS0692", "count", count.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [DataRow("&#9;", "a\tb")]
    [DataRow("&#x20;", "a b")]
    [DataRow("&#xA0;", "a\u00A0b")]
    [DataRow("&#x10000;", "a\U00010000b")]
    [DataRow("&#xFFFD;", "a\uFFFDb")]
    public void AValidCharacterReference_IsKeptAndNothingIsReported(string reference, string expected)
    {
        (RelationshipHyperlinkHost host, _, _) = NewHost();
        using TextReadHarness harness = new(Body("<a:p><a:r><a:t>a" + reference + "b</a:t></a:r></a:p>"));

        TextBody body = TextBodyReader.Read(harness.Context, harness.Reader, host, out _, harness.Recorder);
        harness.Finish();

        Assert.AreEqual(expected, body.Paragraphs[0].Runs.Single().Text);
        harness.Sink.AssertNone();
    }

    [TestMethod]
    [DataRow("&#1;")]
    [DataRow("&#x1F;")]
    [DataRow("&#xFFFE;")]
    [DataRow("&#xD800;")]
    public void AReaderStackThatHandsOnTheReferences_GetsU_FFFD_WithPs1103FromTheTextReader(string reference)
    {
        // A reader without the recovery of chapter 06 (character checking off) hands the character on. The text reader never lets it into a run.
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        const string Part = "/ppt/slides/slide1.xml";
        string xml = "<root xmlns:a=\"" + TextReadHarness.A + "\"><a:txBody><a:bodyPr/><a:p><a:r><a:t>x" + reference + "y</a:t></a:r></a:p></a:txBody></root>";
        var settings = new XmlReaderSettings { CheckCharacters = false, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        var normalized = new NamespaceNormalizingReader(XmlReader.Create(new StringReader(xml), settings));
        var mce = new MceXmlReader(normalized, context.Mce, null, scope, Part);
        using var reader = new PptxPartReader(mce, context.Names, scope, Part, null, PptxReadContext.CancellationInterval);
        do
        {
            _ = reader.Read();
        }
        while (!(reader.NodeType == XmlNodeType.Element && reader.LocalName == "txBody"));
        (RelationshipHyperlinkHost host, _, _) = NewHost();

        TextBody body = TextBodyReader.Read(context, reader, host, out _);

        Run run = body.Paragraphs[0].Runs.Single();
        Assert.AreEqual("x\uFFFDy", run.Text);
        _ = sink.Only("PS1103");
        sink.AssertNone("PS1105");
    }

    [TestMethod]
    public void NoTextTheReaderKeeps_HoldsACharacterThatXmlForbids()
    {
        (RelationshipHyperlinkHost host, _, _) = NewHost();
        using TextReadHarness harness = new(Body("<a:p><a:r><a:t>&#1;&#2;&#xFFFF;&#xDC00;&#xD800;</a:t></a:r><a:r><a:t>\ud83d\ude00 ok</a:t></a:r></a:p>"));

        TextBody body = TextBodyReader.Read(harness.Context, harness.Reader, host, out _, harness.Recorder);

        foreach (Run run in body.Paragraphs[0].Runs)
        {
            Assert.IsFalse(run.Text.Any(c => c < ' ' && c != '\t' || c is '\uFFFE' or '\uFFFF' || (char.IsSurrogate(c) && !IsPaired(run.Text, c))));
        }

        Assert.AreEqual("\uFFFD\uFFFD\uFFFD\uFFFD\uFFFD", body.Paragraphs[0].Runs.First().Text);
        Assert.AreEqual("\ud83d\ude00 ok", body.Paragraphs[0].Runs.Last().Text);
    }

    private static bool IsPaired(string text, char surrogate)
    {
        int index = text.IndexOf(surrogate, StringComparison.Ordinal);
        return char.IsHighSurrogate(surrogate)
            ? index + 1 < text.Length && char.IsLowSurrogate(text[index + 1])
            : index > 0 && char.IsHighSurrogate(text[index - 1]);
    }
}
