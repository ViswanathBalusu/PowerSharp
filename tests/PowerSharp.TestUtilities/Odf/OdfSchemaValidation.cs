// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Testing.Odf;

/// <summary>
/// Validates OpenDocument files against the RELAX NG schemas of OASIS from the standards cache (T23.22.01, spec 23 FR-ODP-430, FR-ODP-431, TR-ODP-007): the
/// content, style, meta and settings files of the document and of the documents inside it, the manifest, and the signature files. The package is read with code
/// of the harness, not of the library.
/// </summary>
/// <remarks>
/// Each file is validated against the schema of the edition that its version attribute names. Elements and attributes of other namespaces are removed before, as
/// ODF 1.3 Part 3 sections 2.2.2 and 3.17 say for an extended document. A strict document may not have any: <see cref="Validate"/> reports them when asked.
/// </remarks>
public static class OdfSchemaValidation
{
    private const string OdfNamespaces = "urn:oasis:names:tc:opendocument:xmlns:";
    private const int ShownErrors = 20;

    private static readonly XNamespace s_office = OdfNamespaces + "office:1.0";
    private static readonly XNamespace s_text = OdfNamespaces + "text:1.0";
    private static readonly XNamespace s_manifest = OdfNamespaces + "manifest:1.0";
    private static readonly XNamespace s_signature = OdfNamespaces + "digitalsignature:1.0";

    // The namespaces of ODF 1.3 Part 3 section 1.5 that do not begin with the one of OpenDocument.
    private static readonly HashSet<string> s_known = new(StringComparer.Ordinal)
    {
        string.Empty,
        XNamespace.Xml.NamespaceName,
        "http://www.w3.org/1999/xlink",
        "http://purl.org/dc/elements/1.1/",
        "http://www.w3.org/1998/Math/MathML",
        "http://www.w3.org/2002/xforms",
        "http://www.w3.org/2003/g/data-view#",
        "http://www.w3.org/1999/xhtml",
    };

    // The elements whose content is text, so that a foreign element in them, below a paragraph, only loses its tags (section 3.17).
    private static readonly HashSet<string> s_textual = new(StringComparer.Ordinal) { "p", "h", "span", "a", "meta", "meta-field", "ruby-base", "ruby-text" };

    private static readonly ConcurrentDictionary<string, Lazy<RelaxNgSchema[]>> s_schemas = new(StringComparer.Ordinal);

    private static readonly Lazy<ExternalSuites> s_suites = new(static () => ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory)));

    /// <summary>Gets a value indicating whether the schemas of all editions are in the cache.</summary>
    public static bool IsCached => s_suites.Value.AreCached(SuiteOf("1.2"), SuiteOf("1.3"), SuiteOf("1.4"));

    /// <summary>Makes the test inconclusive when the schemas are not in the cache.</summary>
    public static void RequireSchemas()
    {
        if (!IsCached)
        {
            Assert.Inconclusive("The OpenDocument schemas are not in the cache. Fetch them with: " + ExternalSuites.FetchCommand);
        }
    }

    /// <summary>Fails the test when a file is not valid. Without the schemas in the cache nothing is checked, for tests that are about something else.</summary>
    /// <param name="file">The bytes of a package or a flat document.</param>
    /// <param name="isStrict">Whether foreign content is an error.</param>
    /// <param name="message">What was written, for the message.</param>
    public static void AssertValidWhenCached(byte[] file, bool isStrict = false, string? message = null)
    {
        if (!IsCached)
        {
            return;
        }

        IReadOnlyList<string> errors = Validate(file, isStrict);
        if (errors.Count != 0)
        {
            Assert.Fail($"{(message is null ? string.Empty : message + ": ")}{errors.Count} schema errors:\n{string.Join("\n", errors.Take(ShownErrors))}");
        }
    }

    /// <summary>Validates a package or a flat document.</summary>
    /// <param name="file">The bytes.</param>
    /// <param name="isStrict">Whether foreign content is an error.</param>
    /// <returns>The errors, each with the name of its file. Encrypted files are passed over: only the manifest and the files that are not encrypted are checked.</returns>
    /// <exception cref="SuiteNotCachedException">The schemas are not in the cache.</exception>
    public static IReadOnlyList<string> Validate(byte[] file, bool isStrict = false)
    {
        ArgumentNullException.ThrowIfNull(file);
        var errors = new List<string>();
        if (!file.AsSpan().StartsWith("PK"u8))
        {
            ValidatePart("(flat)", new MemoryStream(file, writable: false), isStrict, errors);
            return errors;
        }

        using var archive = new ZipArchive(new MemoryStream(file, writable: false), ZipArchiveMode.Read);
        HashSet<string> encrypted = Encrypted(archive);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            bool isPart = entry.Name is "content.xml" or "styles.xml" or "meta.xml" or "settings.xml";
            bool isSignature = entry.FullName.StartsWith("META-INF/", StringComparison.Ordinal) && entry.Name.Contains("signatures", StringComparison.Ordinal);
            if ((isPart || isSignature || entry.FullName == "META-INF/manifest.xml") && !encrypted.Contains(entry.FullName))
            {
                using Stream content = entry.Open();
                ValidatePart(entry.FullName, content, isStrict, errors);
            }
        }

        return errors;
    }

    private static HashSet<string> Encrypted(ZipArchive archive)
    {
        if (archive.GetEntry("META-INF/manifest.xml") is not { } entry)
        {
            return [];
        }

        using Stream content = entry.Open();
        return [.. XElement.Load(content).Elements(s_manifest + "file-entry")
            .Where(static file => file.Element(s_manifest + "encryption-data") is not null)
            .Select(static file => (string)file.Attribute(s_manifest + "full-path")!)];
    }

    private static void ValidatePart(string name, Stream content, bool isStrict, List<string> errors)
    {
        XElement root;
        try
        {
            using var reader = XmlReader.Create(content, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            root = XElement.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException exception)
        {
            errors.Add(name + ": " + exception.Message);
            return;
        }

        if (root.Name.NamespaceName == "http://www.w3.org/1998/Math/MathML")
        {
            // A formula is a MathML document, which the schemas of ODF do not describe.
            return;
        }

        (int schema, XNamespace ns) = root.Name.Namespace == s_manifest ? (1, s_manifest) : root.Name.Namespace == s_signature ? (2, s_signature) : (0, s_office);
        string? version = (string?)root.Attribute(ns + "version");
        if (version is not ("1.2" or "1.3" or "1.4"))
        {
            errors.Add(name + ": there is no schema for the version '" + version + "'");
            return;
        }

        if (schema == 0)
        {
            var foreign = new SortedSet<string>(StringComparer.Ordinal);
            RemoveForeign(root, isInParagraph: false, foreign);
            if (isStrict)
            {
                errors.AddRange(foreign.Select(item => name + ": foreign content in a strict document: " + item));
            }
        }

        RelaxNgSchema[] schemas = s_schemas.GetOrAdd(version, static edition => new Lazy<RelaxNgSchema[]>(() => [.. s_suites.Value.Read(SuiteOf(edition)).Select(RelaxNgSchema.Load)])).Value;
        errors.AddRange(schemas[schema].Validate(root).Select(error => name + ": " + error));
    }

    private static string SuiteOf(string version)
    {
        return "odf-" + version + "-schemas";
    }

    private static bool IsForeign(XName name)
    {
        return !s_known.Contains(name.NamespaceName) && !name.NamespaceName.StartsWith(OdfNamespaces, StringComparison.Ordinal);
    }

    private static void RemoveForeign(XElement element, bool isInParagraph, SortedSet<string> found)
    {
        // The content of a formula is markup of any kind.
        if (element.Name.NamespaceName == "http://www.w3.org/1998/Math/MathML")
        {
            return;
        }

        foreach (XAttribute attribute in element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration && IsForeign(attribute.Name)).ToArray())
        {
            _ = found.Add("@" + attribute.Name);
            attribute.Remove();
        }

        isInParagraph |= element.Name == s_text + "p" || element.Name == s_text + "h";
        foreach (XElement child in element.Elements().ToArray())
        {
            RemoveForeign(child, isInParagraph, found);
            if (!IsForeign(child.Name))
            {
                continue;
            }

            _ = found.Add(child.Name.ToString());
            if (isInParagraph && element.Name.Namespace == s_text && s_textual.Contains(element.Name.LocalName))
            {
                child.ReplaceWith(child.Nodes());
            }
            else
            {
                child.Remove();
            }
        }
    }
}
