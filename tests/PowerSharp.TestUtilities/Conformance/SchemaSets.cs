// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Schema;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Testing.Conformance;

/// <summary>A compiled schema set and the namespaces it covers.</summary>
public sealed class CompiledSchemas
{
    private CompiledSchemas(XmlSchemaSet set)
    {
        Set = set;
        Namespaces = [.. set.Schemas().Cast<XmlSchema>().Select(static schema => schema.TargetNamespace ?? string.Empty).Where(static ns => ns.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>Gets the compiled set. Validation holds a lock on it, because the class does not promise concurrent use.</summary>
    public XmlSchemaSet Set { get; }

    /// <summary>Gets the target namespaces, which are the ones the markup-compatibility reader understands (FR-TST-191).</summary>
    public IReadOnlyList<string> Namespaces { get; }

    /// <summary>Compiles schema documents. Imports are resolved among the given documents only; nothing is opened by its location.</summary>
    /// <param name="documents">The documents.</param>
    /// <returns>The set.</returns>
    /// <exception cref="XmlSchemaException">A document is not a schema, or the documents do not fit together.</exception>
    public static CompiledSchemas Compile(IEnumerable<SchemaDocument> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        XmlSchemaSet set = new() { XmlResolver = null };
        List<string> problems = [];
        set.ValidationEventHandler += (_, e) => problems.Add(e.Message);
        foreach (SchemaDocument document in documents)
        {
            using var reader = XmlReader.Create(new MemoryStream(document.Content, writable: false), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }, document.Name);
            XmlSchema schema = XmlSchema.Read(reader, (_, e) => problems.Add(document.Name + ": " + e.Message))!;
            foreach (XmlSchemaExternal external in schema.Includes)
            {
                // The import stays, only its location goes: the namespace is in the set, and a location must never be looked up.
                external.SchemaLocation = null;
            }

            _ = set.Add(schema);
        }

        set.Compile();
        return problems.Count == 0 ? new CompiledSchemas(set) : throw new XmlSchemaException("The schemas do not compile: " + string.Join("; ", problems.Take(5)));
    }
}

/// <summary>The schema sets of the two conformance classes of ECMA-376, each with the schemas of Part 2, compiled once (FR-TST-190).</summary>
public sealed class SchemaSets
{
    private static readonly Lazy<SchemaSets> s_default = new(static () => FromCache(new SchemaCache(ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory)))), LazyThreadSafetyMode.PublicationOnly);

    private readonly Lazy<CompiledSchemas> _transitional;
    private readonly Lazy<CompiledSchemas> _strict;
    private readonly Lazy<ExtensionSchemas?> _transitionalExtensions;
    private readonly Lazy<ExtensionSchemas?> _strictExtensions;

    /// <summary>Initializes the sets.</summary>
    /// <param name="transitional">Compiles the Transitional set on its first use.</param>
    /// <param name="strict">Compiles the Strict set on its first use.</param>
    /// <param name="extensions">Reads the extension schemas on their first use; an empty list when there are none.</param>
    public SchemaSets(Func<IReadOnlyList<SchemaDocument>> transitional, Func<IReadOnlyList<SchemaDocument>> strict, Func<IReadOnlyList<SchemaDocument>>? extensions = null)
    {
        ArgumentNullException.ThrowIfNull(transitional);
        ArgumentNullException.ThrowIfNull(strict);
        _transitional = new Lazy<CompiledSchemas>(() => CompiledSchemas.Compile(transitional()));
        _strict = new Lazy<CompiledSchemas>(() => CompiledSchemas.Compile(strict()));
        _transitionalExtensions = new Lazy<ExtensionSchemas?>(() => ExtensionSchemas.Compile([.. transitional().Select(OpenSpecificationSchemas.ForExtensions)], extensions?.Invoke() ?? []));
        _strictExtensions = new Lazy<ExtensionSchemas?>(() => ExtensionSchemas.Compile([.. strict().Select(OpenSpecificationSchemas.ForExtensions)], [.. (extensions?.Invoke() ?? []).Select(OpenSpecificationSchemas.ToStrict)]));
    }

    /// <summary>Gets the sets of the standards cache of the repository.</summary>
    /// <exception cref="SuiteNotCachedException">The schemas are not in the cache.</exception>
    /// <exception cref="InvalidDataException">A cached file does not have the recorded hash.</exception>
    public static SchemaSets Default => s_default.Value;

    /// <summary>Gets the sets of a cache.</summary>
    /// <param name="cache">The cache.</param>
    /// <returns>The sets, which are compiled on their first use.</returns>
    /// <exception cref="SuiteNotCachedException">The schemas are not in the cache.</exception>
    /// <exception cref="InvalidDataException">A cached file does not have the recorded hash.</exception>
    public static SchemaSets FromCache(SchemaCache cache)
    {
        ArgumentNullException.ThrowIfNull(cache);
        IReadOnlyList<SchemaDocument> shared = [.. cache.Read(SchemaCache.PackagingSuite), .. cache.Read(SchemaCache.XmlNamespaceSuite), Embedded("DublinCoreElements.xsd"), Embedded("DublinCoreTerms.xsd")];
        IReadOnlyList<SchemaDocument> transitional = [.. cache.Read(SchemaCache.TransitionalSuite).Select(Correct), .. shared];
        IReadOnlyList<SchemaDocument> strict = [.. cache.Read(SchemaCache.StrictSuite).Select(Correct), .. shared];
        return new SchemaSets(() => transitional, () => strict, cache.ReadExtensions);
    }

    /// <summary>Gets the set of a conformance class.</summary>
    /// <param name="conformance">The class.</param>
    /// <returns>The set.</returns>
    public CompiledSchemas For(ConformanceClass conformance)
    {
        return conformance == ConformanceClass.Strict ? _strict.Value : _transitional.Value;
    }

    /// <summary>Gets the extension schemas together with the set of a conformance class (FR-TST-193).</summary>
    /// <param name="conformance">The class.</param>
    /// <returns>The extension schemas, or <see langword="null"/> when the cache has none.</returns>
    public ExtensionSchemas? ExtensionsFor(ConformanceClass conformance)
    {
        return conformance == ConformanceClass.Strict ? _strictExtensions.Value : _transitionalExtensions.Value;
    }

    // The published files have two errors that would reject valid documents or the files themselves. They are corrected in memory; the cache keeps the published bytes.
    // 1. Strict wml.xsd declares three attributes (beforeAutospacing, afterAutospacing, nlCheck) with default="off", a value that the Strict ST_OnOff, a plain xsd:boolean,
    //    no longer has. A processor that checks defaults rejects the file. "false" is the same value in the words of the type.
    // 2. Transitional dml-main.xsd gives a:buSzPct/@val the type ST_TextBulletSizePercent ("80%"), but the numbers that every Transitional producer writes ("80000") need the
    //    union ST_TextBulletSize, which the file declares for that purpose and never uses (SR-TXT-058).
    private static SchemaDocument Correct(SchemaDocument document)
    {
        return Path.GetFileName(document.Name) switch
        {
            "wml.xsd" => Replace(document, "type=\"s:ST_OnOff\" use=\"optional\" default=\"off\"", "type=\"s:ST_OnOff\" use=\"optional\" default=\"false\""),
            "dml-main.xsd" when Encoding.UTF8.GetString(document.Content).Contains("name=\"ST_TextBulletSizeDecimal\"", StringComparison.Ordinal) =>
                Replace(document, "name=\"val\" type=\"ST_TextBulletSizePercent\"", "name=\"val\" type=\"ST_TextBulletSize\""),
            _ => document,
        };
    }

    private static SchemaDocument Replace(SchemaDocument document, string published, string corrected)
    {
        return document with { Content = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(document.Content).Replace(published, corrected, StringComparison.Ordinal)) };
    }

    private static SchemaDocument Embedded(string name)
    {
        using Stream stream = typeof(SchemaSets).Assembly.GetManifestResourceStream("Schemas/" + name) ?? throw new InvalidOperationException("The resource " + name + " is missing.");
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return new SchemaDocument(name, copy.ToArray());
    }
}
