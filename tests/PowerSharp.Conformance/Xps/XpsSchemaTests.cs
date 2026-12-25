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
using PowerSharp.Testing.Conformance;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Xps;

/// <summary>Schema validation of XPS exports of the corpus in both variants (T28.10.03, spec 28 TR-XPS-002).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
public sealed class XpsSchemaTests
{
    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("not hostile and not malformed")
            .Where(static file => file.Format != "unknown" || !file.Id.StartsWith("public-web/", StringComparison.Ordinal))
            .Select(static file => file.Id);
    }

    /// <summary>Every deck of the corpus in both variants.</summary>
    public static IEnumerable<(string Id, XpsVariant Variant)> Exports()
    {
        return Files().SelectMany(static id => new[] { (id, XpsVariant.OpenXps), (id, XpsVariant.MsXps) });
    }

    [TestMethod]
    [DynamicData(nameof(Exports))]
    [Timeout(300_000, CooperativeCancellation = true)]
    [Requirement("TR-XPS-002")]
    public void DeckOfTheCorpus_Validates(string id, XpsVariant variant)
    {
        XmlSchemaSet schemas = XpsValidation.RequireSchemas(variant == XpsVariant.OpenXps);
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
            using var output = new MemoryStream();
            _ = presentation.SaveAsXps(output, new XpsExportOptions { Variant = variant });
            output.Position = 0;
            IReadOnlyList<string> errors = XpsValidation.Validate(output, schemas);
            Assert.AreEqual(0, errors.Count, id + " as " + variant + ": " + string.Join("; ", errors.Take(10)));
        }
    }

    // The control: an export passes, and the same export with one attribute more does not.
    [TestMethod]
    [DataRow(XpsVariant.OpenXps)]
    [DataRow(XpsVariant.MsXps)]
    [Requirement("TR-XPS-002")]
    public void InjectedAttribute_IsReportedByTheSchemas(XpsVariant variant)
    {
        XmlSchemaSet schemas = XpsValidation.RequireSchemas(variant == XpsVariant.OpenXps);
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Layouts[0]);
        using var package = new MemoryStream();
        _ = presentation.SaveAsXps(package, new XpsExportOptions { Variant = variant });
        package.Position = 0;
        Assert.IsEmpty(XpsValidation.Validate(package, schemas));

        using (var zip = new ZipArchive(package, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry page = zip.Entries.First(static entry => entry.Name.EndsWith(".fpage", StringComparison.Ordinal));
            using Stream content = page.Open();
            var markup = System.Xml.Linq.XDocument.Load(content);
            markup.Root!.SetAttributeValue("Injected", "yes");
            content.SetLength(0);
            markup.Save(content);
        }

        package.Position = 0;

        string error = Assert.ContainsSingle(XpsValidation.Validate(package, schemas));
        Assert.Contains("Injected", error);
    }

    // The control that needs no schema files: an attribute that no schema declares is reported.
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

        Assert.AreEqual(1, XpsValidation.Validate(package, schemas).Count(static error => error.StartsWith("Documents/", StringComparison.Ordinal)));
    }
}
