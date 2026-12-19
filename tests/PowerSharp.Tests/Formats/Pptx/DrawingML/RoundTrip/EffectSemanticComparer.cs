// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML.RoundTrip;

/// <summary>
/// The semantic XML comparison of the effects round trip (T10.03.08): the rules of spec 36 section 6.1 that the effect elements need, applied to two XML fragments, with a path for
/// every difference. It stands in for <c>XmlSemanticDiff.Compare</c> of S36.03 (T36.03.03), which does not exist yet, and is meant to be replaced by it.
/// </summary>
/// <remarks>
/// <para>
/// Rules applied, by the number of spec 36 section 6.2: elements are compared by expanded name (NR-36-01), so prefixes and the place of namespace declarations do not matter; attributes
/// are compared as a set (NR-36-02), after an attribute whose value equals its schema default has been dropped from both sides (NR-36-03, table <see cref="Defaults"/>) and
/// after the typed values have been normalized (NR-36-04: a boolean is <c>1</c> or <c>0</c> for <c>true</c> or <c>false</c>, a hexadecimal colour is upper case); relationship
/// identifiers are compared through the key that the caller gives each (NR-36-05: type, mode and target); whitespace-only text in element-only content, comments and processing
/// instructions are ignored (NR-36-08, NR-36-09). Child order is significant everywhere (no rule of NR-36-06 applies to these elements). Numbers are compared exactly, as written
/// (FR-TST-118): the fixtures use canonical integers, so a writer that changes a lexical form is a difference.
/// </para>
/// <para>
/// The defaults are those of the schema (ECMA-376 Part 1 section 20.1.8, spec 10 SR-FMT-062 to SR-FMT-069), written out here, not taken from the code under test. No default is
/// listed for the <c>a14</c> elements of the image layer, which are written verbatim or with every attribute.
/// </para>
/// </remarks>
internal static class EffectSemanticComparer
{
    /// <summary>The most differences that one comparison reports.</summary>
    public const int MaxDifferences = 25;

    private const string RelationshipNamespace = EffectFixtureCatalog.R;

    // Element@attribute, with the schema default in the normalized lexical form (booleans as 1 and 0). Keys are local names in the DrawingML namespace.
    private static readonly Dictionary<string, string> s_defaults = new(StringComparer.Ordinal)
    {
        ["blur@rad"] = "0",
        ["blur@grow"] = "1",
        ["glow@rad"] = "0",
        ["innerShdw@blurRad"] = "0",
        ["innerShdw@dist"] = "0",
        ["innerShdw@dir"] = "0",
        ["outerShdw@blurRad"] = "0",
        ["outerShdw@dist"] = "0",
        ["outerShdw@dir"] = "0",
        ["outerShdw@sx"] = "100000",
        ["outerShdw@sy"] = "100000",
        ["outerShdw@kx"] = "0",
        ["outerShdw@ky"] = "0",
        ["outerShdw@algn"] = "b",
        ["outerShdw@rotWithShape"] = "1",
        ["prstShdw@dist"] = "0",
        ["prstShdw@dir"] = "0",
        ["reflection@blurRad"] = "0",
        ["reflection@stA"] = "100000",
        ["reflection@stPos"] = "0",
        ["reflection@endA"] = "0",
        ["reflection@endPos"] = "100000",
        ["reflection@dist"] = "0",
        ["reflection@dir"] = "0",
        ["reflection@fadeDir"] = "5400000",
        ["reflection@sx"] = "100000",
        ["reflection@sy"] = "100000",
        ["reflection@kx"] = "0",
        ["reflection@ky"] = "0",
        ["reflection@algn"] = "b",
        ["reflection@rotWithShape"] = "1",
        ["alphaModFix@amt"] = "100000",
        ["alphaOutset@rad"] = "0",
        ["clrChange@useA"] = "1",
        ["hsl@hue"] = "0",
        ["hsl@sat"] = "0",
        ["hsl@lum"] = "0",
        ["lum@bright"] = "0",
        ["lum@contrast"] = "0",
        ["relOff@tx"] = "0",
        ["relOff@ty"] = "0",
        ["tint@hue"] = "0",
        ["tint@amt"] = "0",
        ["xfrm@sx"] = "100000",
        ["xfrm@sy"] = "100000",
        ["xfrm@kx"] = "0",
        ["xfrm@ky"] = "0",
        ["xfrm@tx"] = "0",
        ["xfrm@ty"] = "0",
        ["cont@type"] = "sib",
        ["effectDag@type"] = "sib",
    };

    private static readonly HashSet<string> s_booleans = new(StringComparer.Ordinal) { "grow", "rotWithShape", "useA", "scaled", "visible" };

    private static readonly HashSet<string> s_relationshipAttributes = new(StringComparer.Ordinal) { "embed", "link", "id", "pict" };

    /// <summary>Gets the schema defaults that count as an absent attribute, as <c>element@attribute</c> (local names in the DrawingML namespace) with the default as normalized text.</summary>
    public static IReadOnlyDictionary<string, string> Defaults => s_defaults;

    /// <summary>Parses a fragment with the prefixes of <see cref="EffectFixtureCatalog.NamespaceDeclarations"/> declared on a wrapper element.</summary>
    /// <param name="inner">The fragment: any number of elements.</param>
    /// <returns>The wrapper element, whose children are the elements of the fragment.</returns>
    public static XElement Parse(string inner)
    {
        using var reader = XmlReader.Create(new StringReader("<w " + EffectFixtureCatalog.NamespaceDeclarations + ">" + inner + "</w>"), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XElement.Load(reader);
    }

    /// <summary>Compares two fragments.</summary>
    /// <param name="expected">The fragment that was read.</param>
    /// <param name="actual">The fragment that was written.</param>
    /// <param name="expectedRelationship">Gives the key (type, mode and target) of a relationship identifier of <paramref name="expected"/>, or <see langword="null"/> to compare the identifiers as written.</param>
    /// <param name="actualRelationship">The same for <paramref name="actual"/>.</param>
    /// <returns>The differences, each as a path and the two values; empty when the fragments are semantically equal.</returns>
    public static IReadOnlyList<string> Compare(string expected, string actual, Func<string, string>? expectedRelationship = null, Func<string, string>? actualRelationship = null)
    {
        var differences = new List<string>();
        var context = new Context(differences, expectedRelationship, actualRelationship);
        CompareContent(Parse(expected), Parse(actual), string.Empty, context);
        return differences;
    }

    private sealed class Context
    {
        public Context(List<string> differences, Func<string, string>? expectedRelationship, Func<string, string>? actualRelationship)
        {
            Differences = differences;
            ExpectedRelationship = expectedRelationship;
            ActualRelationship = actualRelationship;
        }

        public List<string> Differences { get; }

        public Func<string, string>? ExpectedRelationship { get; }

        public Func<string, string>? ActualRelationship { get; }

        public bool Full => Differences.Count >= MaxDifferences;

        public void Report(string path, string expected, string actual)
        {
            if (!Full)
            {
                Differences.Add(path + ": expected " + expected + ", actual " + actual);
            }
        }
    }

    private static void CompareContent(XElement expected, XElement actual, string path, Context context)
    {
        List<XNode> e = Content(expected);
        List<XNode> a = Content(actual);
        if (e.Count != a.Count)
        {
            context.Report(path + "/*", Describe(e), Describe(a));
        }

        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < Math.Min(e.Count, a.Count) && !context.Full; i++)
        {
            if (e[i] is XElement ee && a[i] is XElement ae)
            {
                string name = ShortName(ee.Name);
                int index = seen.GetValueOrDefault(name);
                seen[name] = index + 1;
                CompareElement(ee, ae, path + "/" + name + "[" + index.ToString(CultureInfo.InvariantCulture) + "]", context);
            }
            else if (e[i] is XText et && a[i] is XText at)
            {
                if (!string.Equals(et.Value, at.Value, StringComparison.Ordinal))
                {
                    context.Report(path + "/text()", "\"" + et.Value + "\"", "\"" + at.Value + "\"");
                }
            }
            else
            {
                context.Report(path + "/node()[" + i.ToString(CultureInfo.InvariantCulture) + "]", Describe([e[i]]), Describe([a[i]]));
            }
        }
    }

    private static void CompareElement(XElement expected, XElement actual, string path, Context context)
    {
        if (expected.Name != actual.Name)
        {
            context.Report(path, ShortName(expected.Name), ShortName(actual.Name));
            return;
        }

        SortedDictionary<string, string> e = Attributes(expected, context.ExpectedRelationship);
        SortedDictionary<string, string> a = Attributes(actual, context.ActualRelationship);
        foreach (string key in e.Keys.Union(a.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            bool hasExpected = e.TryGetValue(key, out string? expectedValue);
            bool hasActual = a.TryGetValue(key, out string? actualValue);
            if (hasExpected != hasActual || !string.Equals(expectedValue, actualValue, StringComparison.Ordinal))
            {
                context.Report(path + "/@" + key, hasExpected ? "\"" + expectedValue + "\"" : "(absent)", hasActual ? "\"" + actualValue + "\"" : "(absent)");
            }
        }

        CompareContent(expected, actual, path, context);
    }

    // The attributes as a set keyed by expanded name, without the namespace declarations and without the attributes that hold their schema default, with normalized values.
    private static SortedDictionary<string, string> Attributes(XElement element, Func<string, string>? relationship)
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (XAttribute attribute in element.Attributes())
        {
            if (attribute.IsNamespaceDeclaration)
            {
                continue;
            }

            string local = attribute.Name.LocalName;
            string value = attribute.Value;
            if (attribute.Name.Namespace == XNamespace.Get(RelationshipNamespace) && s_relationshipAttributes.Contains(local))
            {
                value = relationship is null ? value : relationship(value);
            }
            else if (attribute.Name.Namespace == XNamespace.None)
            {
                if (s_booleans.Contains(local))
                {
                    value = value switch
                    {
                        "true" => "1",
                        "false" => "0",
                        _ => value,
                    };
                }
                else if ((local == "val" && element.Name.LocalName == "srgbClr") || (local == "lastClr" && element.Name.LocalName == "sysClr"))
                {
                    value = value.ToUpperInvariant();
                }

                if (element.Name.Namespace == XNamespace.Get(EffectFixtureCatalog.A) && s_defaults.TryGetValue(element.Name.LocalName + "@" + local, out string? schemaDefault)
                    && string.Equals(schemaDefault, value, StringComparison.Ordinal))
                {
                    continue;
                }
            }

            result[ShortName(attribute.Name)] = value;
        }

        return result;
    }

    private static List<XNode> Content(XElement element)
    {
        // Comments and processing instructions are not content; whitespace-only text is dropped where there are elements (element-only content), as in these fragments.
        var nodes = new List<XNode>();
        bool hasElements = element.Elements().Any();
        foreach (XNode node in element.Nodes())
        {
            switch (node)
            {
                case XElement:
                    nodes.Add(node);
                    break;
                case XText text when !(hasElements && string.IsNullOrWhiteSpace(text.Value)) && text.Value.Length > 0:
                    nodes.Add(node);
                    break;
            }
        }

        return nodes;
    }

    private static string Describe(List<XNode> nodes)
    {
        return "[" + string.Join(", ", nodes.Select(static n => n is XElement element ? ShortName(element.Name) : "text")) + "]";
    }

    private static string ShortName(XName name)
    {
        string prefix = name.Namespace.NamespaceName switch
        {
            EffectFixtureCatalog.A => "a:",
            EffectFixtureCatalog.R => "r:",
            EffectFixtureCatalog.A14 => "a14:",
            EffectFixtureCatalog.P => "p:",
            EffectFixtureCatalog.Mc => "mc:",
            EffectFixtureCatalog.X => "x:",
            "" => string.Empty,
            _ => "{" + name.Namespace.NamespaceName + "}",
        };
        return prefix + name.LocalName;
    }
}
