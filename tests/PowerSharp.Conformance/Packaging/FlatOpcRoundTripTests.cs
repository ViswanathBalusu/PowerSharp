// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Packaging.FlatOpc;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Packaging;

/// <summary>
/// Flat OPC against PPTX (T06.05.04, TR-PKG-012). A deck is in the corpus in both forms when two entries carry the manual tag
/// <c>flat-opc-pair:&lt;key&gt;</c> with the same key, one with <c>flat-opc-form:xml</c> and one with <c>flat-opc-form:zip</c>. The two package
/// models are compared by writing both as ZIP packages and comparing those, and each form is read, written in its own form and compared.
/// </summary>
/// <remarks>
/// PowerPoint saves the two forms one after the other, so the modification time in the core properties can differ between them; that element and
/// the revision number are the only differences that are ignored, and only between the two forms.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PKG-012")]
public sealed class FlatOpcRoundTripTests
{
    private const string PairPrefix = "flat-opc-pair:";
    private const string CoreProperties = "/docProps/core.xml";

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void FlatAndZipForms_OfTheCorpusDecks_HaveEqualModelsAndRoundTrip()
    {
        var pairs = CorpusApi.Query("not hostile and not malformed")
            .Where(static f => f.IsCached)
            .SelectMany(static f => f.ManualTags.Where(static t => t.StartsWith(PairPrefix, StringComparison.Ordinal)).Select(t => (Key: t[PairPrefix.Length..], File: f)))
            .GroupBy(static p => p.Key, static p => p.File, StringComparer.Ordinal)
            .Select(static g => (g.Key, Xml: g.FirstOrDefault(static f => f.HasTag("flat-opc-form:xml")), Zip: g.FirstOrDefault(static f => f.HasTag("flat-opc-form:zip"))))
            .Where(static p => p.Xml is not null && p.Zip is not null)
            .ToList();
        if (pairs.Count == 0)
        {
            Assert.Inconclusive("The cache has no deck of the corpus in both the flat OPC and the ZIP form (tags flat-opc-pair:<key>).");
        }

        var failures = new List<string>();
        foreach ((string key, CorpusFile? xml, CorpusFile? zip) in pairs)
        {
            byte[] flatInput = xml!.ReadAllBytes();
            byte[] zipInput = zip!.ReadAllBytes();

            byte[] fromZip = WithPackage(zipInput, flat: false, static (p, s) => WriteModel(p, s));
            byte[] fromFlat = WithPackage(flatInput, flat: true, static (p, s) => WriteModel(p, s));
            Add(failures, key + " flat against ZIP", PackageComparer.Compare(fromZip, fromFlat), ignoreSaveTimes: true);

            byte[] zipSaved = WithPackage(zipInput, flat: false, static (p, s) => Save(p, s));
            Add(failures, key + " ZIP round trip", PackageComparer.Compare(zipInput, zipSaved), ignoreSaveTimes: false);

            // A package that was read from flat OPC is saved as flat OPC.
            byte[] flatSaved = WithPackage(flatInput, flat: true, static (p, s) => Save(p, s));
            byte[] reread = WithPackage(flatSaved, flat: true, static (p, s) => WriteModel(p, s));
            Add(failures, key + " flat round trip", PackageComparer.Compare(fromFlat, reread), ignoreSaveTimes: false);
            CollectionAssert.AreEqual(flatSaved, WithPackage(flatSaved, flat: true, static (p, s) => Save(p, s)), key + ": a second flat save differs.");
        }

        TestContext.WriteLine($"{pairs.Count} pairs.");
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    private static void Add(List<string> failures, string what, PackageComparison comparison, bool ignoreSaveTimes)
    {
        failures.AddRange(comparison.Failures
            .Where(f => !(ignoreSaveTimes && f.ToString() is { } text && text.Contains(CoreProperties, StringComparison.Ordinal) && (text.Contains("modified", StringComparison.Ordinal) || text.Contains("revision", StringComparison.Ordinal))))
            .Take(10)
            .Select(f => what + ": " + f));
    }

    private static byte[] WithPackage(byte[] input, bool flat, Action<OpcPackage, Stream> save)
    {
        using var scope = new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(DiagnosticsSinks.Null));
        var source = new MemoryStream(input, writable: false);
        using OpcPackage package = flat ? FlatOpcReader.Read(source, PackageReadOptions.Default, scope) : OpcPackage.Open(source, PackageReadOptions.Default, scope);
        using var output = new MemoryStream();
        save(package, output);
        return output.ToArray();
    }

    private static void Save(OpcPackage package, Stream output)
    {
        using var scope = new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(DiagnosticsSinks.Null));
        package.Save(output, new PackageWriteOptions(), partOrder: null, scope);
    }

    // The model of a package as a ZIP archive that the test writes itself from the public model, so that the comparison of two models does not
    // depend on a writer of the library. Every part has an Override, and each relationships part lists what the model holds.
    private static void WriteModel(OpcPackage package, Stream output)
    {
        XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        var list = new XElement(
            types + "Types",
            new XElement(types + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")));
        WriteRelationships(zip, "_rels/.rels", package.Relationships);
        foreach (OpcPart part in package.Parts.OrderBy(static p => p.Name.Value, StringComparer.Ordinal))
        {
            string name = part.Name.Value;
            list.Add(new XElement(types + "Override", new XAttribute("PartName", name), new XAttribute("ContentType", part.ContentType)));
            using (Stream source = part.OpenRead())
            using (Stream target = zip.CreateEntry(name[1..]).Open())
            {
                source.CopyTo(target);
            }

            int slash = name.LastIndexOf('/');
            WriteRelationships(zip, name[1..(slash + 1)] + "_rels/" + name[(slash + 1)..] + ".rels", part.Relationships);
        }

        using Stream typesStream = zip.CreateEntry(PackageComparer.ContentTypesPlace).Open();
        list.Save(typesStream);
    }

    private static void WriteRelationships(ZipArchive zip, string entry, RelationshipCollection relationships)
    {
        if (relationships.Count == 0)
        {
            return;
        }

        XNamespace ns = "http://schemas.openxmlformats.org/package/2006/relationships";
        var root = new XElement(ns + "Relationships", relationships.Select(r => new XElement(
            ns + "Relationship",
            new XAttribute("Id", r.Id),
            new XAttribute("Type", r.Type),
            new XAttribute("Target", r.Target),
            r.TargetMode == TargetMode.External ? new XAttribute("TargetMode", "External") : null)));
        using Stream stream = zip.CreateEntry(entry).Open();
        root.Save(stream);
    }
}
