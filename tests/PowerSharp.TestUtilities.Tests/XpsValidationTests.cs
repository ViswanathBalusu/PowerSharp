// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Testing.Tests;

/// <summary>Tests of <see cref="XpsValidation"/> with XPS packages that are built here (T36.14.05, FR-TST-347). They are inconclusive without the cached schemas of ECMA-388.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-347")]
public sealed class XpsValidationTests
{
    private const string Ns = XpsValidation.OpenXpsNamespace;

    private const string Sequence = "<FixedDocumentSequence xmlns=\"" + Ns + "\"><DocumentReference Source=\"/Documents/1/FixedDocument.fdoc\"/></FixedDocumentSequence>";

    private const string Document = "<FixedDocument xmlns=\"" + Ns + "\"><PageContent Source=\"Pages/1.fpage\"/></FixedDocument>";

    private const string Page = "<FixedPage xmlns=\"" + Ns + "\" Width=\"96\" Height=\"96\" xml:lang=\"und\"><Path Data=\"M 0,0 L 1,1 1,0 Z\" Fill=\"#FF000000\"/></FixedPage>";

    [TestMethod]
    public void AssertValid_ValidPackage_Passes()
    {
        using MemoryStream package = Build(Sequence, Document, Page);

        XpsValidation.AssertValid(package);
    }

    [TestMethod]
    [DataRow("<FixedPage xmlns=\"" + Ns + "\" Width=\"96\" Height=\"96\" xml:lang=\"und\" Injected=\"yes\"/>", DisplayName = "undeclared attribute")]
    [DataRow("<FixedPage xmlns=\"" + Ns + "\" Height=\"96\" xml:lang=\"und\"/>", DisplayName = "missing width")]
    [DataRow("<FixedPage xmlns=\"urn:other\" Width=\"96\" Height=\"96\"/>", DisplayName = "undeclared namespace")]
    [DataRow("<FixedPage xmlns=\"" + Ns + "\" Width=\"96\"", DisplayName = "not well-formed")]
    public void AssertValid_InvalidPage_Fails(string page)
    {
        using MemoryStream package = Build(Sequence, Document, page);
        _ = XpsValidation.RequireSchemas(openXps: true);

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => XpsValidation.AssertValid(package, "fixture"));

        Assert.Contains("Documents/1/Pages/1.fpage", failure.Message);
    }

    [TestMethod]
    public void AssertValid_PackageWithoutAPage_Fails()
    {
        using MemoryStream package = Build(Sequence, Document, page: null);
        _ = XpsValidation.RequireSchemas(openXps: true);

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => XpsValidation.AssertValid(package));

        Assert.Contains(".fpage", failure.Message);
    }

    // The markup of XPS 1.0, with the schemas that POWERSHARP_XPS_SCHEMAS names or those of ECMA-388 in its namespaces.
    [TestMethod]
    public void AssertValid_Xps10Package_IsReadInItsOwnNamespace()
    {
        using MemoryStream valid = Build(Xps10(Sequence), Xps10(Document), Xps10(Page));
        using MemoryStream invalid = Build(Xps10(Sequence), Xps10(Document), Xps10(Page).Replace("xml:lang", "Injected=\"yes\" xml:lang", StringComparison.Ordinal));

        XpsValidation.AssertValid(valid);
        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => XpsValidation.AssertValid(invalid));
        Assert.Contains("Injected", failure.Message);
    }

    private static string Xps10(string markup)
    {
        return markup.Replace(Ns, XpsValidation.Xps10Namespace, StringComparison.Ordinal);
    }

    private static MemoryStream Build(string sequence, string document, string? page)
    {
        var package = new MemoryStream();
        using (var zip = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "FixedDocumentSequence.fdseq", sequence);
            Add(zip, "Documents/1/FixedDocument.fdoc", document);
            if (page is not null)
            {
                Add(zip, "Documents/1/Pages/1.fpage", page);
            }
        }

        return package;

        static void Add(ZipArchive zip, string name, string content)
        {
            using Stream entry = zip.CreateEntry(name).Open();
            entry.Write(Encoding.UTF8.GetBytes(content));
        }
    }
}
