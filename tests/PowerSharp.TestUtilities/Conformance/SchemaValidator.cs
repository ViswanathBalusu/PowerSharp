// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Testing.Conformance;

/// <summary>
/// Validates the XML parts of a ZIP package against the ECMA-376 schemas of its conformance class (FR-TST-190 to FR-TST-193, spec 36 section 6.5). The
/// archive and its content types are read with code of the harness, so that a fault of the package reader cannot hide a fault of the writer; only markup
/// compatibility goes through the reader of chapter 06, with the namespaces of the schemas as the understood ones.
/// </summary>
public sealed class SchemaValidator
{
    /// <summary>The rule of the errors of the second pass, over the content of extensions (FR-TST-193).</summary>
    public const string ExtensionRule = "PSH-SC-003";

    private const string ContentTypesItem = "[Content_Types].xml";
    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string PackageRelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";
    private const string SchemaRule = "PSH-SC-001";
    private const string CompatibilityRule = "PSH-SC-002";

    // A broken writer repeats its error on every shape; the first ones are enough to find it.
    private const int MaxFindingsPerPart = 100;

    private readonly SchemaSets _sets;
    private readonly ContentTypeRoots _roots;

    /// <summary>Initializes a validator.</summary>
    /// <param name="sets">The schemas; <see langword="null"/> for those of the standards cache.</param>
    /// <param name="roots">The root elements of the content types; <see langword="null"/> for <see cref="ContentTypeRoots.Default"/>.</param>
    /// <exception cref="Suites.SuiteNotCachedException"><paramref name="sets"/> is <see langword="null"/> and the schemas are not in the cache.</exception>
    public SchemaValidator(SchemaSets? sets = null, ContentTypeRoots? roots = null)
    {
        _sets = sets ?? SchemaSets.Default;
        _roots = roots ?? ContentTypeRoots.Default;
    }

    /// <summary>Validates a package against the schemas of the standards cache.</summary>
    /// <param name="package">The package, a seekable stream; it stays open.</param>
    /// <returns>The result.</returns>
    /// <exception cref="Suites.SuiteNotCachedException">The schemas are not in the cache.</exception>
    public static SchemaValidationResult ValidatePackage(Stream package)
    {
        return new SchemaValidator().Validate(package);
    }

    /// <summary>Validates a package.</summary>
    /// <param name="package">The package, a seekable stream; it stays open.</param>
    /// <returns>The result. A package that cannot be read gives a finding, not an exception.</returns>
    public SchemaValidationResult Validate(Stream package)
    {
        ArgumentNullException.ThrowIfNull(package);
        List<SchemaFinding> findings = [];
        List<string> validated = [];
        List<string> notes = [];
        ConformanceClass conformance = ConformanceClass.Transitional;
        try
        {
            package.Position = 0;
            using ZipArchive zip = new(package, ZipArchiveMode.Read, leaveOpen: true);
            byte[] contentTypes = ReadEntry(zip.GetEntry(ContentTypesItem) ?? throw new InvalidDataException("The package has no " + ContentTypesItem + "."));
            Func<string, string?> typeOf = ParseContentTypes(contentTypes);
            var parts = zip.Entries.Where(static entry => entry.Name.Length > 0 && entry.FullName != ContentTypesItem).ToDictionary(static entry => "/" + entry.FullName, StringComparer.OrdinalIgnoreCase);
            conformance = DetectConformance(parts);
            CompiledSchemas schemas = _sets.For(conformance);
            ExtensionSchemas? extensions = _sets.ExtensionsFor(conformance);
            if (extensions is null)
            {
                notes.Add("The extension pass was skipped: the cache has no extension schemas.");
            }

            ValidatePart("/" + ContentTypesItem, contentTypes, new XmlQualifiedName("Types", ContentTypesNamespace), schemas, findings);
            validated.Add("/" + ContentTypesItem);
            foreach ((string name, ZipArchiveEntry entry) in parts)
            {
                string? contentType = typeOf(name);
                if (contentType is null)
                {
                    findings.Add(new SchemaFinding(SchemaRule, name, 0, 0, string.Empty, "The part has no content type."));
                    continue;
                }

                XmlQualifiedName? root = _roots.Find(contentType, conformance);
                if (root is null && !IsXml(contentType))
                {
                    continue;
                }

                byte[] content = ReadEntry(entry);
                if (root is null)
                {
                    notes.Add(name + ": no schema root is known for " + contentType + ".");
                }
                else
                {
                    validated.Add(name);
                    ValidatePart(name, content, root, schemas, findings);
                }

                if (extensions is not null)
                {
                    ValidateExtensions(name, content, extensions, findings);
                }
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or XmlException or ArgumentException)
        {
            findings.Add(new SchemaFinding(CompatibilityRule, "/", 0, 0, string.Empty, "The package cannot be read: " + exception.Message));
        }

        return new SchemaValidationResult(conformance, findings, validated, notes);
    }

    private static bool IsXml(string contentType)
    {
        return contentType.EndsWith("+xml", StringComparison.OrdinalIgnoreCase) || contentType.EndsWith("/xml", StringComparison.OrdinalIgnoreCase);
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static Func<string, string?> ParseContentTypes(byte[] content)
    {
        XElement root = Load(content).Root!;
        Dictionary<string, string> defaults = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> overrides = new(StringComparer.OrdinalIgnoreCase);
        foreach (XElement element in root.Elements())
        {
            string type = (string?)element.Attribute("ContentType") ?? string.Empty;
            if (element.Name.LocalName == "Default")
            {
                defaults[(string?)element.Attribute("Extension") ?? string.Empty] = type;
            }
            else
            {
                overrides[(string?)element.Attribute("PartName") ?? string.Empty] = type;
            }
        }

        return name => overrides.TryGetValue(name, out string? type) || defaults.TryGetValue(Path.GetExtension(name).TrimStart('.'), out type) ? type : null;
    }

    private static XDocument Load(byte[] content)
    {
        using XmlReader reader = CreateReader(content);
        return XDocument.Load(reader);
    }

    private static XmlReader CreateReader(byte[] content)
    {
        return XmlReader.Create(new MemoryStream(content, writable: false), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
    }

    private static ConformanceClass DetectConformance(Dictionary<string, ZipArchiveEntry> parts)
    {
        if (!parts.TryGetValue("/_rels/.rels", out ZipArchiveEntry? relationships))
        {
            return ConformanceClass.Transitional;
        }

        string? target = Load(ReadEntry(relationships)).Root!.Elements(XName.Get("Relationship", PackageRelationshipsNamespace))
            .Where(static relationship => ((string?)relationship.Attribute("Type"))?.EndsWith("/officeDocument", StringComparison.Ordinal) == true)
            .Select(static relationship => (string?)relationship.Attribute("Target"))
            .FirstOrDefault();
        if (target is null || !parts.TryGetValue("/" + target.TrimStart('/'), out ZipArchiveEntry? main))
        {
            return ConformanceClass.Transitional;
        }

        using XmlReader reader = CreateReader(ReadEntry(main));
        _ = reader.MoveToContent();
        return ConformanceDetector.Classify(reader.NamespaceURI, reader.GetAttribute("conformance"));
    }

    // The understood namespaces are exactly those of the schemas (FR-TST-191). The default set cannot be listed, so what the part declares and the schemas do
    // not know is taken out of it.
    private static MceXmlReader Process(byte[] content, IEnumerable<string> known, string part, OperationScope scope)
    {
        HashSet<string> understood = [.. known];
        HashSet<string> declared = [];
        using (XmlReader scan = CreateReader(content))
        {
            while (scan.Read())
            {
                while (scan.NodeType is XmlNodeType.Element or XmlNodeType.Attribute && scan.MoveToNextAttribute())
                {
                    if (scan.NamespaceURI == XmlnsNamespace && scan.Value.Length > 0 && !understood.Contains(scan.Value))
                    {
                        _ = declared.Add(scan.Value);
                    }
                }
            }
        }

        MceOptions options = new()
        {
            Understood = UnderstoodNamespaces.Default.With([.. understood]).Without([.. declared]),
            ExtensionListsAreApplicationDefined = true,
        };
        return new MceXmlReader(CreateReader(content), options, null, scope, part);
    }

    private static OperationScope CreateScope()
    {
        return new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(DiagnosticsSinks.Null));
    }

    private static void ValidatePart(string part, byte[] content, XmlQualifiedName root, CompiledSchemas schemas, List<SchemaFinding> findings)
    {
        PartFindings own = new(part, findings);
        ElementPath path = new();
        Guard(own, path, () =>
        {
            using OperationScope scope = CreateScope();
            using MceXmlReader reader = Process(content, schemas.Namespaces, part, scope);
            _ = reader.MoveToContent();
            if (reader.LocalName != root.Name || reader.NamespaceURI != root.Namespace)
            {
                own.Add(SchemaRule, reader.LineNumber, reader.LinePosition, "/" + reader.Name, $"The root element is '{reader.NamespaceURI}:{reader.LocalName}', but the content type requires '{root.Namespace}:{root.Name}'.");
                return;
            }

            ValidateTree(reader, schemas, path, SchemaRule, own);
        });
    }

    // The second pass (FR-TST-193): every outermost element of an extension namespace is validated as a tree of its own, and extension attributes of base elements
    // by their type. The base elements around them were validated in the first pass, whose schemas do not allow the extension there.
    private static void ValidateExtensions(string part, byte[] content, ExtensionSchemas extensions, List<SchemaFinding> findings)
    {
        PartFindings own = new(part, findings);
        ElementPath path = new();
        XmlSchemaSet set = extensions.Schemas.Set;
        Guard(own, path, () =>
        {
            using OperationScope scope = CreateScope();
            using MceXmlReader reader = Process(content, extensions.Schemas.Namespaces, part, scope);
            while (reader.Read() && !own.IsFull)
            {
                if (reader.NodeType == XmlNodeType.EndElement)
                {
                    path.Leave();
                    continue;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                bool isEmpty = reader.IsEmptyElement;
                path.Enter(reader.Name);
                if (extensions.Namespaces.Contains(reader.NamespaceURI))
                {
                    path.Leave(undo: true);
                    if (set.GlobalElements.Contains(new XmlQualifiedName(reader.LocalName, reader.NamespaceURI)))
                    {
                        using XmlReader subtree = reader.ReadSubtree();
                        ValidateTree(subtree, extensions.Schemas, path, ExtensionRule, own);
                    }
                    else
                    {
                        path.Enter(reader.Name);
                        own.Add(ExtensionRule, reader.LineNumber, reader.LinePosition, path.ToString(), $"The extension schema does not declare the element '{reader.NamespaceURI}:{reader.LocalName}'.");
                        if (isEmpty)
                        {
                            path.Leave();
                        }
                    }

                    continue;
                }

                while (reader.MoveToNextAttribute())
                {
                    if (extensions.Namespaces.Contains(reader.NamespaceURI))
                    {
                        ValidateAttribute(reader, set, path, own);
                    }
                }

                _ = reader.MoveToElement();
                if (isEmpty)
                {
                    path.Leave();
                }
            }
        });
    }

    private static void ValidateAttribute(MceXmlReader reader, XmlSchemaSet set, ElementPath path, PartFindings own)
    {
        string where = path + "/@" + reader.Name;
        if (set.GlobalAttributes[new XmlQualifiedName(reader.LocalName, reader.NamespaceURI)] is not XmlSchemaAttribute declaration)
        {
            own.Add(ExtensionRule, reader.LineNumber, reader.LinePosition, where, "The extension schema does not declare the attribute.");
            return;
        }

        try
        {
            _ = declaration.AttributeSchemaType?.Datatype?.ParseValue(reader.Value, reader.NameTable, null);
        }
        catch (XmlSchemaException exception)
        {
            own.Add(ExtensionRule, reader.LineNumber, reader.LinePosition, where, exception.Message);
        }
    }

    // Validates from the current element (or the start of the reader) to its end. A message arrives while the validating reader reads a node; the path is complete
    // only after that, so messages wait until the node is known.
    private static void ValidateTree(XmlReader source, CompiledSchemas schemas, ElementPath path, string rule, PartFindings own)
    {
        List<XmlSchemaException> pending = [];
        XmlReaderSettings settings = new() { ValidationType = ValidationType.Schema, Schemas = schemas.Set, XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit };
        settings.ValidationFlags = XmlSchemaValidationFlags.ProcessIdentityConstraints | XmlSchemaValidationFlags.AllowXmlAttributes;
        settings.ValidationEventHandler += (_, e) => pending.Add(e.Exception);
        lock (schemas.Set)
        {
            using var reader = XmlReader.Create(source, settings);
            bool inside = reader.Read(); // a source that is on an element already starts with this element
            while (inside && !own.IsFull)
            {
                bool leave = reader.NodeType == XmlNodeType.EndElement || (reader.NodeType == XmlNodeType.Element && reader.IsEmptyElement);
                if (reader.NodeType == XmlNodeType.Element)
                {
                    path.Enter(reader.Name);
                }

                Flush(pending, path, rule, own);
                if (leave)
                {
                    path.Leave();
                }

                inside = reader.Read();
            }

            Flush(pending, path, rule, own);
        }
    }

    private static void Flush(List<XmlSchemaException> pending, ElementPath path, string rule, PartFindings own)
    {
        foreach (XmlSchemaException exception in pending)
        {
            own.Add(rule, exception.LineNumber, exception.LinePosition, path.ToString(), exception.Message);
        }

        pending.Clear();
    }

    private static void Guard(PartFindings own, ElementPath path, Action validate)
    {
        try
        {
            validate();
        }
        catch (XmlException exception)
        {
            own.Add(CompatibilityRule, exception.LineNumber, exception.LinePosition, path.ToString(), "The part is not well-formed: " + exception.Message);
        }
        catch (PowerSharpException exception)
        {
            own.Add(CompatibilityRule, 0, 0, path.ToString(), "Markup compatibility: " + exception.Message);
        }
    }

    // The findings of one part, up to the maximum.
    private sealed class PartFindings(string part, List<SchemaFinding> findings)
    {
        private int _count;

        public bool IsFull => _count >= MaxFindingsPerPart;

        public void Add(string rule, int line, int column, string path, string message)
        {
            if (IsFull)
            {
                return;
            }

            findings.Add(new SchemaFinding(rule, part, line, column, path, message));
            _count++;
        }
    }

    // The path of the current element; an index counts the siblings of the same name in the processed view.
    private sealed class ElementPath
    {
        private readonly Stack<(string Step, Dictionary<string, int> Children)> _steps = new([(string.Empty, [])]);

        public void Enter(string name)
        {
            Dictionary<string, int> siblings = _steps.Peek().Children;
            int index = siblings.GetValueOrDefault(name) + 1;
            siblings[name] = index;
            _steps.Push((string.Create(CultureInfo.InvariantCulture, $"/{name}[{index}]"), []));
        }

        public void Leave(bool undo = false)
        {
            string step = _steps.Pop().Step;
            if (undo)
            {
                _steps.Peek().Children[step[1..step.IndexOf('[', StringComparison.Ordinal)]]--;
            }
        }

        public override string ToString()
        {
            return string.Concat(_steps.Reverse().Select(static step => step.Step));
        }
    }
}
