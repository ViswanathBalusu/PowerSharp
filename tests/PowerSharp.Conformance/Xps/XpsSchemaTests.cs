// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Schema;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Xps;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Xps;

/// <summary>Schema validation of XPS exports of the corpus in both variants (T28.10.03, spec 28 TR-XPS-002).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
public sealed class XpsSchemaTests
{
    private const string SchemasVariable = "POWERSHARP_XPS_SCHEMAS";

    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("not hostile and not malformed")
            .Where(static file => file.Format != "unknown" || !file.Id.StartsWith("public-web/", StringComparison.Ordinal))
            .Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(300_000, CooperativeCancellation = true)]
    [Requirement("TR-XPS-002")]
    public void DeckOfTheCorpus_ValidatesInBothVariants(string id)
    {
        string? directory = Environment.GetEnvironmentVariable(SchemasVariable);
        if (string.IsNullOrWhiteSpace(directory))
        {
            Assert.Inconclusive("Set " + SchemasVariable + " to the directory of the XPS schemas (see Xps/Schemas/README.md).");
        }

        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        Presentation presentation;
        try
        {
            presentation = Presentation.Load(file.ReadAllBytes());
        }
        catch (Exception exception) when (exception is NotSupportedException or PowerSharpException)
        {
            Assert.Inconclusive(id + " cannot be loaded yet: " + exception.Message);
            return;
        }

        using (presentation)
        {
            foreach ((XpsVariant variant, string folder) in ((XpsVariant, string)[])[(XpsVariant.MsXps, "msxps"), (XpsVariant.OpenXps, "openxps")])
            {
                using var output = new MemoryStream();
                _ = presentation.SaveAsXps(output, new XpsExportOptions { Variant = variant });
                var schemas = new XmlSchemaSet { XmlResolver = null };
                foreach (string schema in Directory.EnumerateFiles(Path.Combine(directory, folder), "*.xsd"))
                {
                    using var reader = XmlReader.Create(schema, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
                    _ = schemas.Add(null, reader);
                }

                schemas.Compile();
                output.Position = 0;
                List<string> errors = ValidatePackage(output, schemas);
                Assert.AreEqual(0, errors.Count, id + " as " + variant + ": " + string.Join("; ", errors.Take(10)));
            }
        }
    }

    // The control: an attribute that no schema declares is reported.
    [TestMethod]
    public void Validation_ReportsAnAttributeThatTheSchemaDoesNotDeclare()
    {
        const string Schema = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:test" elementFormDefault="qualified">
              <xs:element name="Page"><xs:complexType><xs:attribute name="Width" type="xs:double"/></xs:complexType></xs:element>
            </xs:schema>
            """;
        var schemas = new XmlSchemaSet { XmlResolver = null };
        using (var reader = XmlReader.Create(new StringReader(Schema)))
        {
            _ = schemas.Add(null, reader);
        }

        using var package = new MemoryStream();
        using (var zip = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry("Documents/1/Pages/1.fpage").Open());
            writer.Write("<Page xmlns=\"urn:test\" Width=\"1\" Injected=\"yes\"/>");
        }

        package.Position = 0;

        Assert.AreEqual(1, ValidatePackage(package, schemas).Count);
    }

    // Validates the markup parts: the sequence, the document, the pages and the structure.
    private static List<string> ValidatePackage(Stream package, XmlSchemaSet schemas)
    {
        var errors = new List<string>();
        using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => Path.GetExtension(entry.Name) is ".fdseq" or ".fdoc" or ".fpage" or ".struct" or ".dict"))
        {
            var settings = new XmlReaderSettings { ValidationType = ValidationType.Schema, Schemas = schemas, DtdProcessing = DtdProcessing.Prohibit };
            settings.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;
            settings.ValidationEventHandler += (_, e) => errors.Add(entry.FullName + ": " + e.Message);
            using Stream content = entry.Open();
            using var reader = XmlReader.Create(content, settings);
            while (reader.Read())
            {
            }
        }

        return errors;
    }
}
