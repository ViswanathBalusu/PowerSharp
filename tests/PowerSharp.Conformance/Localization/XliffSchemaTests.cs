// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Schema;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Suites;
using PowerSharp.Tests.Inspection.Fixtures;

namespace PowerSharp.Conformance.Localization;

/// <summary>
/// Exported XLIFF documents against the core schema of the standard (T40.19.06, TR-ENH-008). OASIS publishes the schema with XLIFF 2.1; the repository does not have it, and the variable
/// <c>POWERSHARP_XLIFF_SCHEMAS</c> names the folder that has it. Without the folder the tests that need it are inconclusive.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-ENH-008")]
public sealed class XliffSchemaTests
{
    private const string SchemasVariable = "POWERSHARP_XLIFF_SCHEMAS";
    private const string CoreSchema = "xliff_core_2.0.xsd";
    private const string CoreNamespace = "urn:oasis:names:tc:xliff:document:2.0";

    public static IEnumerable<(string Deck, string? Language, string Granularity)> Exports()
    {
        return
            from deck in (string[])["seeded", "formatted", "empty"]
            from language in (string?[])[null, "de-DE", "ar"]
            from granularity in (string[])["paragraph", "shape"]
            select (deck, language, granularity);
    }

    [TestMethod]
    [DynamicData(nameof(Exports))]
    public void AnExport_IsValidAgainstTheCoreSchema(string deck, string? language, string granularity)
    {
        XmlSchemaSet schemas = Schemas();

        IReadOnlyList<string> errors = Validate(Export(deck, language, granularity), schemas);

        Assert.IsEmpty(errors, string.Join("\n", errors.Take(20)));
    }

    // What the core of XLIFF 2.1 (sections 4.2 and 4.3) says about the order, the needed attributes and the IDs, checked without the schema.
    [TestMethod]
    [DynamicData(nameof(Exports))]
    public void AnExport_HasTheStructureOfTheCore(string deck, string? language, string granularity)
    {
        var document = new XmlDocument { XmlResolver = null };
        document.LoadXml(Export(deck, language, granularity));

        XmlElement root = document.DocumentElement!;
        Assert.AreEqual(("xliff", CoreNamespace, "2.1"), (root.LocalName, root.NamespaceURI, root.GetAttribute("version")));
        Assert.AreNotEqual(string.Empty, root.GetAttribute("srcLang"));
        Assert.AreEqual(language ?? string.Empty, root.GetAttribute("trgLang"));
        XmlElement[] files = Children(root);
        Assert.IsNotEmpty(files);
        Assert.IsTrue(files.All(static file => file.LocalName == "file"));
        AssertUnique(files);
        foreach (XmlElement file in files)
        {
            XmlElement[] all = [.. file.GetElementsByTagName("*").Cast<XmlElement>().Where(static element => element.NamespaceURI == CoreNamespace)];
            Assert.IsNotEmpty(all.Where(static element => element.LocalName is "unit" or "group").ToArray(), "A file has at least one unit or group.");
            AssertUnique(all.Where(static element => element.LocalName == "unit"));
            AssertUnique(all.Where(static element => element.LocalName == "group"));
            foreach (XmlElement unit in all.Where(static element => element.LocalName == "unit"))
            {
                AssertUnit(unit);
            }
        }
    }

    // The validation itself is checked with a small schema, so that it cannot pass everything.
    [TestMethod]
    public void TheValidation_FindsAnErrorAndAnUnknownDocument()
    {
        byte[] schema = Encoding.UTF8.GetBytes(
            """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:test" elementFormDefault="qualified">
              <xs:element name="a"><xs:complexType><xs:attribute name="b" type="xs:int" use="required"/></xs:complexType></xs:element>
            </xs:schema>
            """);
        XmlSchemaSet schemas = CompiledSchemas.Compile([new SchemaDocument("test.xsd", schema)]).Set;

        Assert.IsEmpty(Validate("<a xmlns='urn:test' b='1'/>", schemas));
        Assert.IsNotEmpty(Validate("<a xmlns='urn:test'/>", schemas));
        Assert.IsNotEmpty(Validate("<a xmlns='urn:other'/>", schemas));
    }

    // Notes, originalData, then segments and ignorables; codes that refer to data that is there; pairs that are complete.
    private static void AssertUnit(XmlElement unit)
    {
        string id = unit.GetAttribute("id");
        string[] order = [.. Children(unit).Where(static child => child.NamespaceURI == CoreNamespace).Select(static child => child.LocalName is "ignorable" ? "segment" : child.LocalName)];
        string[] sorted = [.. order.OrderBy(static name => Array.IndexOf(["notes", "originalData", "segment"], name))];
        CollectionAssert.AreEqual(sorted, order, id);
        Assert.Contains("segment", order, id);
        XmlElement[] inside = [.. unit.GetElementsByTagName("*").Cast<XmlElement>()];
        HashSet<string> data = [.. inside.Where(static element => element.LocalName == "data").Select(static element => element.GetAttribute("id"))];
        foreach (XmlElement segment in Children(unit).Where(static child => child.LocalName is "segment" or "ignorable"))
        {
            Assert.AreEqual("source", Children(segment)[0].LocalName, id);
        }

        XmlElement[] codes = [.. inside.Where(static element => element.LocalName is "ph" or "pc" or "sc" or "ec")];
        AssertUnique(codes.Where(static code => code.LocalName is not "ec" && !IsInTarget(code)));
        foreach (XmlAttribute reference in codes.SelectMany(static code => code.Attributes.Cast<XmlAttribute>()).Where(static attribute => attribute.Name is "dataRef" or "dataRefStart" or "dataRefEnd"))
        {
            Assert.Contains(reference.Value, data, id);
        }
    }

    private static bool IsInTarget(XmlNode node)
    {
        for (XmlNode? parent = node.ParentNode; parent is not null; parent = parent.ParentNode)
        {
            if (parent.LocalName == "target")
            {
                return true;
            }
        }

        return false;
    }

    private static XmlElement[] Children(XmlElement element)
    {
        return [.. element.ChildNodes.OfType<XmlElement>()];
    }

    private static void AssertUnique(IEnumerable<XmlElement> elements)
    {
        string[] ids = [.. elements.Select(static element => element.GetAttribute("id"))];
        Assert.IsTrue(ids.All(static id => id.Length > 0 && !id.Any(char.IsWhiteSpace)), "An id is an NMTOKEN: " + string.Join(", ", ids));
        CollectionAssert.AllItemsAreUnique(ids);
    }

    private static string Export(string name, string? language, string granularity)
    {
        using Presentation deck = name switch
        {
            "seeded" => Presentation.Load(new MemoryStream(SeededDeckBuilder.Build(), writable: false)),
            "formatted" => Formatted(),
            _ => Presentation.Create(),
        };
        if (name == "empty")
        {
            _ = deck.Slides.Add(deck.Layouts[0]);
        }

        ExportXliffResult result = ExportXliffTool.Run(deck, language, granularity);
        Assert.IsNull(result.ErrorMessage);
        return result.Xliff!;
    }

    private static Presentation Formatted()
    {
        var deck = Presentation.Create();
        ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(
            deck,
            """
            {"ops":[
              {"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"Plan < goal & \"cost\""},"as":"new"},
              {"op":"addShape","parent":"$new","kind":"textBox","bounds":{"x":"1in","y":"2in","width":"5in","height":"2in"},"text":"One\nTwo words\n\nThree","as":"box"},
              {"op":"formatText","target":"$box/text/para:1@4..9","format":{"bold":true,"italic":true}},
              {"op":"setHyperlink","target":"$box","event":"click","link":{"url":"https://example.com/?a=1&b=2"}},
              {"op":"setNotes","slide":"$new","text":"Say it\nslowly"}
            ]}
            """);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Message)));
        return deck;
    }

    private static List<string> Validate(string xml, XmlSchemaSet schemas)
    {
        var errors = new List<string>();
        var settings = new XmlReaderSettings { ValidationType = ValidationType.Schema, Schemas = schemas, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        settings.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;
        settings.ValidationEventHandler += (_, e) => errors.Add(e.Message);
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        while (reader.Read())
        {
        }

        return errors;
    }

    private static XmlSchemaSet Schemas()
    {
        string? folder = Environment.GetEnvironmentVariable(SchemasVariable);
        if (string.IsNullOrWhiteSpace(folder))
        {
            Assert.Inconclusive("Set " + SchemasVariable + " to the folder with " + CoreSchema + " of XLIFF 2.1, which OASIS publishes.");
        }

        var cache = new SchemaCache(ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory)));
        try
        {
            return CompiledSchemas.Compile([new SchemaDocument(CoreSchema, File.ReadAllBytes(Path.Combine(folder, CoreSchema))), .. cache.Read(SchemaCache.XmlNamespaceSuite)]).Set;
        }
        catch (SuiteNotCachedException exception)
        {
            Assert.Inconclusive(exception.Message);
            throw;
        }
    }
}
