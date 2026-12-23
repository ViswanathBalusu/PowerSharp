// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Schema;

namespace PowerSharp.Testing.Conformance;

/// <summary>
/// The extension schemas of the second pass (FR-TST-193): those of [MS-PPTX] and [MS-ODRAWXML], which <see cref="OpenSpecificationSchemas"/> reads, and <c>.xsd</c> files in the
/// folder <c>suites/extensions</c> of the cache. They are optional: without any, the pass is skipped with a note.
/// </summary>
public sealed class ExtensionSchemas
{
    private ExtensionSchemas(CompiledSchemas schemas, IReadOnlySet<string> namespaces)
    {
        Schemas = schemas;
        Namespaces = namespaces;
    }

    /// <summary>Gets the set of the base schemas and the extension schemas.</summary>
    public CompiledSchemas Schemas { get; }

    /// <summary>Gets the namespaces that only the extension schemas define.</summary>
    public IReadOnlySet<string> Namespaces { get; }

    /// <summary>Reads the schemas of a directory.</summary>
    /// <param name="directory">The directory.</param>
    /// <returns>The documents in ordinal order of their names; none when the directory does not exist.</returns>
    public static IReadOnlyList<SchemaDocument> ReadDirectory(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        return Directory.Exists(directory)
            ? [.. Directory.EnumerateFiles(directory, "*.xsd").Order(StringComparer.Ordinal).Select(static path => new SchemaDocument(Path.GetFileName(path), File.ReadAllBytes(path)))]
            : [];
    }

    /// <summary>Compiles extension schemas together with the base schemas that they refer to.</summary>
    /// <param name="baseSchemas">The base schemas.</param>
    /// <param name="extensions">The extension schemas.</param>
    /// <returns>The sets, or <see langword="null"/> when there are no extension schemas.</returns>
    /// <exception cref="XmlSchemaException">The schemas do not fit together.</exception>
    public static ExtensionSchemas? Compile(IReadOnlyList<SchemaDocument> baseSchemas, IReadOnlyList<SchemaDocument> extensions)
    {
        ArgumentNullException.ThrowIfNull(baseSchemas);
        ArgumentNullException.ThrowIfNull(extensions);
        if (extensions.Count == 0)
        {
            return null;
        }

        var all = CompiledSchemas.Compile([.. baseSchemas, .. extensions]);
        HashSet<string> own = [.. all.Namespaces];
        own.ExceptWith(CompiledSchemas.Compile(baseSchemas).Namespaces);
        return new ExtensionSchemas(all, own);
    }
}
