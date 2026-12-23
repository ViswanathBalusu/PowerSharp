// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Testing.Conformance;

/// <summary>A schema document: its name in messages and its bytes.</summary>
/// <param name="Name">The file name.</param>
/// <param name="Content">The document.</param>
public sealed record SchemaDocument(string Name, byte[] Content);

/// <summary>
/// The published schemas in the standards cache (FR-TST-190, FR-TST-195). Every read checks the hash that <c>tests/external-suites.json</c> records; nothing
/// is downloaded here. The schemas come from Ecma International and the W3C.
/// </summary>
public sealed class SchemaCache
{
    /// <summary>The suite of the Transitional schemas.</summary>
    public const string TransitionalSuite = "ecma-376-4-transitional-schemas";

    /// <summary>The suite of the Strict schemas.</summary>
    public const string StrictSuite = "ecma-376-1-strict-schemas";

    /// <summary>The suite of the schemas of the Open Packaging Conventions.</summary>
    public const string PackagingSuite = "ecma-376-2-opc-schemas";

    /// <summary>The suite of the schema of the XML namespace, which the others import.</summary>
    public const string XmlNamespaceSuite = "w3c-xml-namespace-schema";

    /// <summary>The suite of the OpenXPS schemas (ECMA-388).</summary>
    public const string OpenXpsSuite = "ecma-388-openxps-schemas";

    /// <summary>The suite of [MS-ODRAWXML], whose appendix holds the extension schemas of DrawingML.</summary>
    public const string DrawingExtensionSuite = "ms-odrawxml-extension-schemas";

    /// <summary>The suite of [MS-PPTX], whose appendix holds the extension schemas of PresentationML.</summary>
    public const string PresentationExtensionSuite = "ms-pptx-extension-schemas";

    private readonly ExternalSuites _suites;

    /// <summary>Initializes a cache.</summary>
    /// <param name="suites">The registry with its cache directory.</param>
    public SchemaCache(ExternalSuites suites)
    {
        ArgumentNullException.ThrowIfNull(suites);
        _suites = suites;
    }

    /// <summary>Gets the directory of the extension schemas, <c>suites/extensions</c> in the cache (FR-TST-193).</summary>
    public string ExtensionDirectory => Path.Combine(_suites.CacheDirectory, "suites", "extensions");

    /// <summary>Tells whether the schemas of ECMA-376 are in the cache.</summary>
    /// <returns><see langword="true"/> when both sets can be compiled without a download.</returns>
    public bool HasEcma376()
    {
        return _suites.AreCached(TransitionalSuite, StrictSuite, PackagingSuite, XmlNamespaceSuite);
    }

    /// <summary>Reads the extension schemas (FR-TST-193): those of [MS-PPTX] and [MS-ODRAWXML] when the cache has both documents, and every <c>.xsd</c> file of <see cref="ExtensionDirectory"/>.</summary>
    /// <returns>The schemas; none when the cache has none, because the pass that uses them is optional.</returns>
    /// <exception cref="InvalidDataException">A file does not have the recorded hash.</exception>
    public IReadOnlyList<SchemaDocument> ReadExtensions()
    {
        IReadOnlyList<SchemaDocument> files = ExtensionSchemas.ReadDirectory(ExtensionDirectory);
        return _suites.Names.Contains(PresentationExtensionSuite) && _suites.Names.Contains(DrawingExtensionSuite) && _suites.AreCached(PresentationExtensionSuite, DrawingExtensionSuite)
            ? [.. OpenSpecificationSchemas.Extract("[MS-PPTX]", _suites.Read(PresentationExtensionSuite)[0]), .. OpenSpecificationSchemas.Extract("[MS-ODRAWXML]", _suites.Read(DrawingExtensionSuite)[0]), .. files]
            : files;
    }

    /// <summary>Reads the schema documents of a suite.</summary>
    /// <param name="suite">The name of the suite.</param>
    /// <returns>The <c>.xsd</c> files in ordinal order of their names.</returns>
    /// <exception cref="SuiteNotCachedException">The suite is not in the cache.</exception>
    /// <exception cref="InvalidDataException">A file does not have the recorded hash.</exception>
    public IReadOnlyList<SchemaDocument> Read(string suite)
    {
        ArgumentNullException.ThrowIfNull(suite);
        List<SchemaDocument> documents = [];
        foreach (byte[] content in _suites.Read(suite))
        {
            if (!content.AsSpan().StartsWith("PK"u8))
            {
                documents.Add(new SchemaDocument(suite + ".xsd", content));
                continue;
            }

            using ZipArchive zip = new(new MemoryStream(content), ZipArchiveMode.Read);
            foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.Name.EndsWith(".xsd", StringComparison.OrdinalIgnoreCase)))
            {
                using Stream stream = entry.Open();
                using MemoryStream copy = new();
                stream.CopyTo(copy);
                documents.Add(new SchemaDocument(entry.Name, copy.ToArray()));
            }
        }

        documents.Sort(static (a, b) => string.CompareOrdinal(a.Name, b.Name));
        return documents;
    }
}
