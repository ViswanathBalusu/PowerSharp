// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Docs;

/// <summary>
/// Compiles and runs the code of <c>docs/articles/packaging/markup-compatibility.md</c> (T06.15.02). The blocks of the article are one program,
/// copied here in their order, and the sink type that the article shows first is declared beside the program. The test compares the console
/// output with the output that the article shows. The expected text is written out from the behaviour that the article describes, not taken
/// from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MarkupCompatibilityArticleTests
{
    private const string ExpectedOutput = """
        view p:sld p:cSld a16:creationId p:note
        ignorable bd urn:example:badge
        element 0 <bd:Badge kind="new" xmlns:bd="urn:example:badge"><bd:Label>New</bd:Label></bd:Badge>
        block 0 choice 0 <mc:AlternateContent xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" xmlns:bd="urn:example:badge" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main"><mc:Choice Requires="a16"><a16:creationId id="7" /></mc:Choice><mc:Fallback><p:note>old</p:note></mc:Fallback></mc:AlternateContent>
        block 1 choice -1 <mc:AlternateContent xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" xmlns:bd="urn:example:badge" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main"><mc:Choice Requires="p14"><p14:ext uri="x" /></mc:Choice><mc:Fallback><p:note>fallback</p:note></mc:Fallback></mc:AlternateContent>
        <p:sld xmlns:bd="urn:example:badge" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" mc:Ignorable="bd"><p:cSld><bd:Badge kind="new" xmlns:bd="urn:example:badge"><bd:Label>New</bd:Label></bd:Badge><mc:AlternateContent xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" xmlns:bd="urn:example:badge" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main"><mc:Choice Requires="a16"><a16:creationId id="7" /></mc:Choice><mc:Fallback><p:note>old</p:note></mc:Fallback></mc:AlternateContent><mc:AlternateContent xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" xmlns:bd="urn:example:badge" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main"><mc:Choice Requires="p14"><p14:ext uri="x" /></mc:Choice><mc:Fallback><p:note>fallback</p:note></mc:Fallback></mc:AlternateContent><mc:AlternateContent><mc:Choice xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" Requires="a16"><a16:creationId>8</a16:creationId></mc:Choice><mc:Fallback><p:note>new</p:note></mc:Fallback></mc:AlternateContent><bd:Tag>t</bd:Tag></p:cSld></p:sld>
        a16 True a14 False
        a14 added True default False
        a16 removed False mce True
        class Strict
        read p:presentation http://schemas.openxmlformats.org/presentationml/2006/main
        attr rId1
        map http://purl.oclc.org/ooxml/presentationml/main
        type http://purl.oclc.org/ooxml/officeDocument/relationships/slide
        syntax Strict

        """;

    // Runs the program and compares the console output with the article.
    // Console is redirected, so the test does not run in parallel with other console output.
    [TestMethod]
    [DoNotParallelize]
    public void MarkupCompatibilityProgram_RunsInOrderAndPrintsTheOutputOfTheArticle()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        TextWriter previous = Console.Out;
        Console.SetOut(output);
        try
        {
            RunMarkupCompatibilityProgram();
        }
        finally
        {
            Console.SetOut(previous);
        }

        Assert.AreEqual(
            ExpectedOutput.Replace("\r\n", "\n", StringComparison.Ordinal),
            output.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    // The sink of the article. Keep it in step with docs/articles/packaging/markup-compatibility.md.
    internal sealed class PreservedContent : IMcePreservationSink
    {
        public List<(int Index, string RawXml)> Elements { get; } = [];

        public List<(int Index, AlternateContentRecord Record)> Blocks { get; } = [];

        public void OnIgnoredElement(string rawXml, int childIndex)
        {
            Elements.Add((childIndex, rawXml));
        }

        public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
        {
        }

        public void OnAlternateContent(AlternateContentRecord record, int childIndex)
        {
            Blocks.Add((childIndex, record));
        }

        public void OnProcessContentWrapper(string rawStartTag, int childIndex)
        {
        }
    }

    // The program of the article, block by block. Keep it in step with docs/articles/packaging/markup-compatibility.md.
    private static void RunMarkupCompatibilityProgram()
    {
        // Section 2: read a part through the processed view.
        const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
        const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        const string Badge = "urn:example:badge";
        const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
        const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
        const string PartPath = "/ppt/slides/slide1.xml";
        const string Part =
            "<p:sld xmlns:mc=\"" + Mc + "\" xmlns:p=\"" + P + "\" xmlns:bd=\"" + Badge + "\" xmlns:a16=\"" + A16
            + "\" xmlns:p14=\"" + P14 + "\" mc:Ignorable=\"bd\">"
            + "<p:cSld>"
            + "<bd:Badge kind=\"new\"><bd:Label>New</bd:Label></bd:Badge>"
            + "<mc:AlternateContent><mc:Choice Requires=\"a16\"><a16:creationId id=\"7\"/></mc:Choice>"
            + "<mc:Fallback><p:note>old</p:note></mc:Fallback></mc:AlternateContent>"
            + "<mc:AlternateContent><mc:Choice Requires=\"p14\"><p14:ext uri=\"x\"/></mc:Choice>"
            + "<mc:Fallback><p:note>fallback</p:note></mc:Fallback></mc:AlternateContent>"
            + "</p:cSld></p:sld>";

        var diagnostics = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(diagnostics));
        var preserved = new PreservedContent();
        using var source = new MemoryStream(Encoding.UTF8.GetBytes(Part));
        using var reader = new MceXmlReader(
            SafeXml.CreateReader(source, new SafeXmlReaderOptions(), scope, PartPath),
            new MceOptions { Understood = UnderstoodNamespaces.Default },
            preserved,
            scope,
            PartPath);

        var names = new List<string>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                names.Add(reader.Name);
            }
        }

        Console.WriteLine($"view {string.Join(' ', names)}");
        foreach (KeyValuePair<string, string> token in reader.PartContext.Ignorable)
        {
            Console.WriteLine($"ignorable {token.Key} {token.Value}");
        }

        foreach ((int index, string rawXml) in preserved.Elements)
        {
            Console.WriteLine($"element {index} {rawXml}");
        }

        foreach ((int index, AlternateContentRecord record) in preserved.Blocks)
        {
            Console.WriteLine($"block {index} choice {record.SelectedChoice} {record.RawXml}");
        }

        // Section 3: write the part back.
        using var output = new MemoryStream();
        using (XmlWriter writer = SafeXml.CreateWriter(output, new SafeXmlWriterOptions(WriteDeclaration: false)))
        {
            var mceWriter = new MceWriter(scope, reader.PartContext, PartPath);
            mceWriter.UseIgnorable("bd", Badge);
            writer.WriteStartElement("p", "sld", P);
            var declarations = new NamespaceDeclarations();
            _ = declarations.Add("p", P);
            mceWriter.WriteRootDeclarations(writer, declarations);
            writer.WriteStartElement("p", "cSld", P);
            foreach ((_, string rawXml) in preserved.Elements)
            {
                writer.WriteRaw(rawXml);
            }

            foreach ((_, AlternateContentRecord record) in preserved.Blocks)
            {
                MceWriter.WriteAlternateContent(writer, record);
            }

            MceWriter.WriteNewAlternateContent(
                writer,
                "a16",
                A16,
                choice => choice.WriteElementString("a16", "creationId", A16, "8"),
                fallback => fallback.WriteElementString("p", "note", P, "new"));
            mceWriter.WriteIgnorable(writer, Badge, tag => tag.WriteElementString("bd", "Tag", Badge, "t"));
            writer.WriteEndElement();
            writer.WriteEndElement();
        }

        Console.WriteLine(Encoding.UTF8.GetString(output.ToArray()));

        // Section 4: the understood set, by release.
        const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
        UnderstoodNamespaces defaults = UnderstoodNamespaces.Default;
        Console.WriteLine($"a16 {defaults.IsUnderstood(A16)} a14 {defaults.IsUnderstood(A14)}");
        Console.WriteLine($"a14 added {defaults.With(A14).IsUnderstood(A14)} default {defaults.IsUnderstood(A14)}");
        Console.WriteLine($"a16 removed {defaults.Without(A16).IsUnderstood(A16)} mce {defaults.Without(Mc).IsUnderstood(Mc)}");

        // Section 5: a Strict root, read through the normalizing reader, and the mapping functions.
        const string StrictP = "http://purl.oclc.org/ooxml/presentationml/main";
        const string StrictR = "http://purl.oclc.org/ooxml/officeDocument/relationships";
        string strictXml = "<p:presentation xmlns:p=\"" + StrictP + "\" xmlns:r=\"" + StrictR + "\" r:id=\"rId1\"/>";
        Console.WriteLine($"class {ConformanceDetector.Classify(StrictP, null)}");

        using var strictSource = new MemoryStream(Encoding.UTF8.GetBytes(strictXml));
        using var strict = new NamespaceNormalizingReader(SafeXml.CreateReader(strictSource, new SafeXmlReaderOptions(), scope, "/ppt/presentation.xml"));
        strict.MoveToContent();
        Console.WriteLine($"read {strict.Name} {strict.NamespaceURI}");
        string? relationshipId = strict.GetAttribute("id", OoxmlNamespaces.RelationshipsTransitional);
        Console.WriteLine($"attr {relationshipId}");
        Console.WriteLine($"map {OoxmlNamespaces.ToStrict(OoxmlNamespaces.PresentationMlTransitional)}");
        Console.WriteLine($"type {OoxmlNamespaces.ToStrictRelationshipType(OoxmlNamespaces.TransitionalRelationshipTypePrefix + "slide")}");
        Console.WriteLine($"syntax {ConformanceDetector.GetValueSyntax(ConformanceClass.Strict)}");
    }
}
