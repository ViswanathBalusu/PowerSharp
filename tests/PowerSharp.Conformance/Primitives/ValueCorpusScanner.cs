// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing.Conformance;

// Not "Primitives": the tests of this project name PowerSharp.Primitives by its last part.
namespace PowerSharp.Conformance.SimpleValues;

/// <summary>A value that a codec refused.</summary>
/// <param name="Part">The part.</param>
/// <param name="Line">The line in the part.</param>
/// <param name="Place">The element and the attribute.</param>
/// <param name="Type">The simple type.</param>
/// <param name="Value">The value.</param>
public sealed record InvalidValue(string Part, int Line, string Place, string Type, string Value);

/// <summary>What a scan found: the number of values of each type and status, and the values that are invalid.</summary>
public sealed class ValueScanResult
{
    private readonly SortedDictionary<(string Type, ValueParseStatus Status), int> _counts = [];
    private readonly List<InvalidValue> _invalid = [];

    /// <summary>Gets the count of each (type, status), in the order of the types.</summary>
    public IReadOnlyDictionary<(string Type, ValueParseStatus Status), int> Counts => _counts;

    /// <summary>Gets the invalid values.</summary>
    public IReadOnlyList<InvalidValue> Invalid => _invalid;

    /// <summary>Gets the number of XML parts that were read.</summary>
    public int Parts { get; internal set; }

    /// <summary>Gets the elements of the Office vocabularies that the schemas do not declare where they stand, so that the types of their attributes are unknown.</summary>
    public ISet<string> Undeclared { get; } = new SortedSet<string>(StringComparer.Ordinal);

    /// <summary>Adds the counts and the invalid values of another result.</summary>
    /// <param name="other">The other result.</param>
    public void Add(ValueScanResult other)
    {
        ArgumentNullException.ThrowIfNull(other);
        foreach (((string Type, ValueParseStatus Status) key, int count) in other.Counts)
        {
            _counts[key] = _counts.GetValueOrDefault(key) + count;
        }

        _invalid.AddRange(other.Invalid);
        Undeclared.UnionWith(other.Undeclared);
        Parts += other.Parts;
    }

    /// <summary>Writes the counts as lines of type, status and count.</summary>
    /// <returns>The text.</returns>
    public string ToReport()
    {
        return string.Join('\n', _counts.Select(static row => string.Create(CultureInfo.InvariantCulture, $"{row.Key.Type}\t{row.Key.Status}\t{row.Value}")));
    }

    internal void Count(string type, ValueParseStatus status)
    {
        _counts[(type, status)] = _counts.GetValueOrDefault((type, status)) + 1;
    }

    internal void Refuse(InvalidValue value)
    {
        _invalid.Add(value);
    }
}

/// <summary>
/// Parses every color element and every attribute whose type is a simple type of spec 04 section 5.3 in the parts of a package, with the codecs that the readers use (T04.12.01, TR-CORE-006).
/// </summary>
/// <remarks>
/// The type of an attribute comes from the published schemas: the scan walks each part beside its schema type. Blocks of markup compatibility are walked with every branch, not only the one a
/// consumer selects, and the content of extensions with the extension schemas when these are in the cache.
/// </remarks>
public sealed class ValueCorpusScanner
{
    private const string XmlSchema = "http://www.w3.org/2001/XMLSchema";
    private const string Compatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private readonly SchemaSets _sets;
    private readonly Dictionary<XmlSchemaComplexType, Dictionary<XmlQualifiedName, XmlSchemaElement>> _children = [];

    /// <summary>Initializes a scanner.</summary>
    /// <param name="sets">The schemas.</param>
    public ValueCorpusScanner(SchemaSets sets)
    {
        ArgumentNullException.ThrowIfNull(sets);
        _sets = sets;
    }

    /// <summary>Scans a package.</summary>
    /// <param name="package">The bytes of the package.</param>
    /// <returns>The counts and the invalid values.</returns>
    /// <exception cref="InvalidDataException">The package is not a ZIP archive.</exception>
    public ValueScanResult Scan(byte[] package)
    {
        ArgumentNullException.ThrowIfNull(package);
        var result = new ValueScanResult();
        using ZipArchive zip = new(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            if (Load(entry) is { Root: { } root })
            {
                result.Parts++;
                ConformanceClass conformance = root.DescendantsAndSelf().Any(static element => element.Name.NamespaceName.StartsWith("http://purl.oclc.org/ooxml/", StringComparison.Ordinal)) ? ConformanceClass.Strict : ConformanceClass.Transitional;
                XmlSchemaSet schemas = (_sets.ExtensionsFor(conformance)?.Schemas ?? _sets.For(conformance)).Set;
                Walk(root, null, new Part(entry.FullName, schemas, conformance == ConformanceClass.Strict ? OoxmlValueSyntax.Strict : OoxmlValueSyntax.Transitional, result));
            }
        }

        return result;
    }

    // Parts that are no XML, and the VML drawings of old writers, which need not be well-formed, have no simple types of the table.
    private static XDocument? Load(ZipArchiveEntry entry)
    {
        if (!entry.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        using Stream stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XDocument.Load(reader, System.Xml.Linq.LoadOptions.SetLineInfo);
    }

    private void Walk(XElement element, XmlSchemaComplexType? parent, Part part)
    {
        if (element.Name.NamespaceName == Compatibility)
        {
            foreach (XElement child in element.Elements())
            {
                Walk(child, parent, part);
            }

            return;
        }

        var name = new XmlQualifiedName(element.Name.LocalName, element.Name.NamespaceName);
        XmlSchemaElement? declaration = parent is not null && Children(parent).TryGetValue(name, out XmlSchemaElement? local) ? local : part.Schemas.GlobalElements[name] as XmlSchemaElement;
        if (declaration is null && (element.Name.NamespaceName.Contains("/ooxml/", StringComparison.Ordinal) || element.Name.NamespaceName.Contains("openxmlformats.org", StringComparison.Ordinal)))
        {
            _ = part.Result.Undeclared.Add((parent?.Name ?? "(none)") + "/" + element.Name.LocalName);
        }

        var type = declaration?.ElementSchemaType as XmlSchemaComplexType;
        if (type is not null)
        {
            ReadAttributes(element, type, part);
        }

        foreach (XElement child in element.Elements())
        {
            Walk(child, type, part);
        }
    }

    private static void ReadAttributes(XElement element, XmlSchemaComplexType type, Part part)
    {
        ValueParseStatus? color = ColorStatus(element);
        foreach (XAttribute attribute in element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration))
        {
            if (type.AttributeUses[new XmlQualifiedName(attribute.Name.LocalName, attribute.Name.NamespaceName)] is not XmlSchemaAttribute { AttributeSchemaType: { } simple } || TypeName(simple) is not { } typeName)
            {
                continue;
            }

            ValueParseStatus status = Parse(typeName, attribute.Value, part.Syntax)!.Value;
            part.Result.Count(typeName, status);
            if (color is { } worst)
            {
                color = status > worst && status != ValueParseStatus.Empty ? status : worst;
            }

            if (status is ValueParseStatus.Invalid or ValueParseStatus.Empty)
            {
                part.Result.Refuse(new InvalidValue(part.Name, ((IXmlLineInfo)element).LineNumber, element.Name.LocalName + "/@" + attribute.Name.LocalName, typeName, attribute.Value));
            }
        }

        if (color is { } colorStatus)
        {
            part.Result.Count("color " + element.Name.LocalName, colorStatus);
            if (colorStatus == ValueParseStatus.Invalid)
            {
                part.Result.Refuse(new InvalidValue(part.Name, ((IXmlLineInfo)element).LineNumber, element.Name.LocalName, "color", (string?)element.Attribute("val") ?? string.Empty));
            }
        }
    }

    // The nearest type of the table on the way from the declared type to its base, by name.
    private static string? TypeName(XmlSchemaSimpleType simple)
    {
        for (XmlSchemaType? type = simple; type is not null; type = type.BaseXmlSchemaType)
        {
            XmlQualifiedName name = type.QualifiedName;
            string candidate = name.Namespace == XmlSchema ? "xsd:" + name.Name : name.Name;
            if (Parse(candidate, "0", OoxmlValueSyntax.Transitional) is not null)
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Parses a value of a type of spec 04 section 5.3.</summary>
    /// <param name="type">The name of the type.</param>
    /// <param name="value">The value.</param>
    /// <param name="syntax">The syntax of the conformance class.</param>
    /// <returns>The status, or <see langword="null"/> for a type that is not in the table.</returns>
    internal static ValueParseStatus? Parse(string type, string value, OoxmlValueSyntax syntax)
    {
        return type switch
        {
            "ST_CoordinateUnqualified" => OoxmlValues.ParseCoordinate(value, CoordinateType.CoordinateUnqualified, ParseStrictness.Strict).Status,
            "ST_Coordinate" => OoxmlValues.ParseCoordinate(value, CoordinateType.Coordinate, ParseStrictness.Strict).Status,
            "ST_Coordinate32Unqualified" => OoxmlValues.ParseCoordinate(value, CoordinateType.Coordinate32Unqualified, ParseStrictness.Strict).Status,
            "ST_Coordinate32" => OoxmlValues.ParseCoordinate(value, CoordinateType.Coordinate32, ParseStrictness.Strict).Status,
            "ST_PositiveCoordinate" => OoxmlValues.ParseCoordinate(value, CoordinateType.PositiveCoordinate, ParseStrictness.Strict).Status,
            "ST_PositiveCoordinate32" => OoxmlValues.ParseCoordinate(value, CoordinateType.PositiveCoordinate32, ParseStrictness.Strict).Status,
            "ST_LineWidth" => OoxmlValues.ParseCoordinate(value, CoordinateType.LineWidth, ParseStrictness.Strict).Status,
            "ST_UniversalMeasure" => OoxmlValues.ParseUniversalMeasure(value, positiveOnly: false).Status,
            "ST_PositiveUniversalMeasure" => OoxmlValues.ParseUniversalMeasure(value, positiveOnly: true).Status,
            "ST_Angle" => OoxmlValues.ParseAngle(value, AngleType.Angle).Status,
            "ST_FixedAngle" => OoxmlValues.ParseAngle(value, AngleType.FixedAngle).Status,
            "ST_PositiveFixedAngle" => OoxmlValues.ParseAngle(value, AngleType.PositiveFixedAngle).Status,
            "ST_FOVAngle" => OoxmlValues.ParseAngle(value, AngleType.FovAngle).Status,
            "ST_Percentage" => OoxmlValues.ParsePercentage(value, PercentageType.Percentage, syntax).Status,
            "ST_PositivePercentage" => OoxmlValues.ParsePercentage(value, PercentageType.PositivePercentage, syntax).Status,
            "ST_FixedPercentage" => OoxmlValues.ParsePercentage(value, PercentageType.FixedPercentage, syntax).Status,
            "ST_PositiveFixedPercentage" => OoxmlValues.ParsePercentage(value, PercentageType.PositiveFixedPercentage, syntax).Status,
            "ST_OnOff" => OoxmlValues.ParseOnOff(value, syntax).Status,
            "ST_HexColorRGB" => OoxmlValues.ParseHexColorRgb(value).Status,
            "ST_Guid" => OoxmlValues.ParseGuid(value).Status,
            "ST_Xstring" => OoxmlValues.DecodeXstring(value).Status,
            "xsd:boolean" => OoxmlValues.ParseBoolean(value).Status,
            _ => null,
        };
    }

    // Whether the token of a color is known; null for an element that is no color. Attributes with a type of the table are added by the caller.
    private static ValueParseStatus? ColorStatus(XElement element)
    {
        if (!element.Name.NamespaceName.EndsWith("/drawingml/2006/main", StringComparison.Ordinal) && !element.Name.NamespaceName.EndsWith("/ooxml/drawingml/main", StringComparison.Ordinal))
        {
            return null;
        }

        string token = (string?)element.Attribute("val") ?? string.Empty;
        return element.Name.LocalName switch
        {
            "srgbClr" or "scrgbClr" or "hslClr" => ValueParseStatus.Ok,
            "schemeClr" => ColorTokens.GetSchemeColor(token) == SchemeColor.Unknown ? ValueParseStatus.Invalid : ValueParseStatus.Ok,
            "sysClr" => ColorTokens.GetSystemColor(token) == SystemColor.Unknown ? ValueParseStatus.Invalid : ValueParseStatus.Ok,
            "prstClr" => PresetColors.FromToken(token) == PresetColor.Unknown ? ValueParseStatus.Invalid : ValueParseStatus.Ok,
            _ => null,
        };
    }

    private Dictionary<XmlQualifiedName, XmlSchemaElement> Children(XmlSchemaComplexType type)
    {
        if (!_children.TryGetValue(type, out Dictionary<XmlQualifiedName, XmlSchemaElement>? children))
        {
            children = [];
            Collect(type.ContentTypeParticle, children);
            _children.Add(type, children);
        }

        return children;
    }

    private static void Collect(XmlSchemaParticle particle, Dictionary<XmlQualifiedName, XmlSchemaElement> children)
    {
        if (particle is XmlSchemaElement element)
        {
            _ = children.TryAdd(element.QualifiedName, element);
        }
        else if (particle is XmlSchemaGroupBase group)
        {
            foreach (XmlSchemaParticle item in group.Items.OfType<XmlSchemaParticle>())
            {
                Collect(item, children);
            }
        }
    }

    private sealed record Part(string Name, XmlSchemaSet Schemas, OoxmlValueSyntax Syntax, ValueScanResult Result);
}
