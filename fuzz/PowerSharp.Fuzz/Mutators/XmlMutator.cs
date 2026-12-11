// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// The structure-aware mutator for <see cref="FuzzInputFormat.Xml"/> inputs (FR-TST-212): it reads a document into a tree of elements,
/// attributes and raw nodes and deletes, duplicates and reorders elements, mutates attributes with the boundary values of the simple types of
/// spec 04 section 5.3 (<see cref="SimpleTypeBoundaries"/>), changes namespaces and prefixes, inserts markup-compatibility (MCE) constructs,
/// character data, comments, processing instructions, CDATA sections and entity declarations, nests elements deeply, and changes the encoding
/// of the document, then writes the tree back.
/// </summary>
/// <remarks>
/// <para>
/// Each call applies one operation, sometimes two. With the probability of <c>wellFormedPercent</c> the operations are the ones that keep a
/// well-formed document well-formed (and namespace-valid); otherwise they are the ones that break it in a way parsers get wrong (a missing or
/// mismatched end tag, a malformed or duplicate attribute, an undeclared prefix, an illegal character or reference, a bad declaration,
/// a truncated document). Input without an element is replaced by a small OPC-style document.
/// </para>
/// <para>
/// The mutator is stateless; the output is a function of the input and of the generator.
/// </para>
/// </remarks>
public sealed class XmlMutator : IMutator
{
    /// <summary>The probability, in percent, that a call keeps the document well-formed.</summary>
    public const int DefaultWellFormedPercent = 70;

    private const string MceNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private static readonly XmlOperation[] s_wellFormed =
    [
        Operations.DeleteElement,
        Operations.DuplicateElement,
        Operations.ReorderElements,
        Operations.BoundaryAttribute,
        Operations.BoundaryAttribute,
        Operations.BoundaryAttribute,
        Operations.AddAttribute,
        Operations.DeleteAttribute,
        Operations.RenamePrefix,
        Operations.ChangeNamespace,
        Operations.SwitchElementPrefix,
        Operations.InsertMce,
        Operations.DeepNesting,
        Operations.ChangeText,
        Operations.InsertNode,
        Operations.DeclareEntities,
        Operations.ChangeEncoding,
        Operations.WideElement,
        Operations.Requote,
    ];

    private static readonly XmlOperation[] s_malformed =
    [
        Operations.RemoveEndTag,
        Operations.RemoveStartTag,
        Operations.MismatchEndTag,
        Operations.BreakAttribute,
        Operations.BreakAttribute,
        Operations.IllegalCharacter,
        Operations.BreakComment,
        Operations.TruncateDocument,
        Operations.BreakStructure,
        Operations.BreakDeclaration,
        Operations.BreakName,
        Operations.BreakDocumentType,
        Operations.UnbalancedNesting,
    ];

    private readonly int _wellFormedPercent;

    /// <summary>Initializes a mutator with <see cref="DefaultWellFormedPercent"/>.</summary>
    public XmlMutator()
        : this(DefaultWellFormedPercent)
    {
    }

    /// <summary>Initializes a mutator.</summary>
    /// <param name="wellFormedPercent">The probability, from 0 to 100, that a call keeps the document well-formed. 100 gives only mutations that keep a well-formed, namespace-valid document so; 0 gives only malforming ones.</param>
    public XmlMutator(int wellFormedPercent)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(wellFormedPercent);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(wellFormedPercent, 100);
        _wellFormedPercent = wellFormedPercent;
    }

    private delegate void XmlOperation(XmlModel model, MutationContext context);

    /// <inheritdoc/>
    public string Name => "xml-structure";

    /// <inheritdoc/>
    public MutatorKind Kind => MutatorKind.Structure;

    /// <inheritdoc/>
    public bool AppliesTo(FuzzInputFormat format)
    {
        return format == FuzzInputFormat.Xml;
    }

    /// <inheritdoc/>
    public byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        FuzzRandom random = context.Random;
        ReadOnlySpan<byte> bounded = input[..Math.Min(input.Length, context.MaxLength)];
        var model = XmlModel.Parse(bounded);
        if (model.Root is null)
        {
            model = XmlModel.CreateDefault(random);
        }

        bool wellFormed = random.Next(100) < _wellFormedPercent;
        XmlOperation[] set = wellFormed ? s_wellFormed : s_malformed;
        int count = random.OneIn(4) ? 2 : 1;
        for (int i = 0; i < count; i++)
        {
            set[random.Next(set.Length)](model, context);
        }

        byte[] output = model.Serialize();
        if (output.Length > context.MaxLength)
        {
            return wellFormed ? ByteMutators.Copy(bounded, context.MaxLength) : output[..context.MaxLength];
        }

        return output;
    }

    /// <summary>The operations on the model.</summary>
    private static class Operations
    {
        private static readonly string[] s_namespaces =
        [
            "http://schemas.openxmlformats.org/drawingml/2006/main", "http://schemas.openxmlformats.org/presentationml/2006/main",
            "http://purl.oclc.org/ooxml/drawingml/main", "http://purl.oclc.org/ooxml/presentationml/main",
            "http://schemas.openxmlformats.org/officeDocument/2006/relationships", "http://purl.oclc.org/ooxml/officeDocument/relationships",
            MceNamespace, "http://schemas.openxmlformats.org/package/2006/relationships", "http://schemas.openxmlformats.org/package/2006/content-types",
            "urn:oasis:names:tc:opendocument:xmlns:office:1.0", "http://www.w3.org/1999/xhtml", string.Empty, "urn:x",
            "http://schemas.microsoft.com/office/powerpoint/2010/main",
        ];

        private static readonly string[] s_prefixes = ["a", "p", "r", "mc", "x", "w", "dgm", "c", "pic", "ns1", "ns2", "p14", "a14", "v", "o", "office", "text", "draw", "fz"];

        private static readonly string[] s_attributeNames =
        [
            "val", "x", "y", "cx", "cy", "w", "h", "rot", "ang", "id", "idx", "lvl", "sz", "spc", "b", "i", "alpha", "name", "type", "algn", "dir", "flipH", "flipV",
            "l", "t", "r", "dur", "delay", "fill",
        ];

        private static readonly string[] s_texts =
        [
            string.Empty, " ", "\t\n", "  leading and trailing  ", "&amp;&lt;&gt;&quot;&apos;", "&#x41;", "&#65;", "_x0000_", "_x005F_x0041_", "_x000D_", "\u00E9", "e\u0301",
            "\u202E", "\u200B", "\uFEFF", "\U0001F600", "\uFFFD", "line1\r\nline2", "]]&gt;", "0", "-1", "2147483648", "1e309", "NaN",
            "http://example.com/a b", "../../x", "{00000000-0000-0000-0000-000000000000}",
        ];

        private static readonly string[] s_comments = [" c ", string.Empty, " <a/> ", " x ", " &amp; "];

        private static readonly string[] s_processingInstructions = ["<?target?>", "<?target data?>", "<?xml-stylesheet href=\"a.css\" type=\"text/css\"?>", "<?fz a=\"b\"?>"];

        private static readonly string[] s_cdata = ["<![CDATA[<x>&]]>", "<![CDATA[]]>", "<![CDATA[ ]] > ]]>", "<![CDATA[\u00E9]]>"];

        private static readonly string[] s_illegal =
        [
            "\u0001", "\u0000", "\uFFFE", "\uFFFF", "\u0008", "&#0;", "&#x110000;", "&#xD800;", "&#x1;", "&#xFFFE;", "&undefined;", "&", "&;", "&#;", "&#x;", "]]>", "<", "&#xZZ;", "&#99999999999;",
        ];

        private static readonly string[] s_rawNodes =
        [
            "<!-- a -- b -->", "<!-- unclosed", "<![CDATA[ unclosed", "<?xml version=\"1.0\"?>", "<?pi", "<!>", "<!--->", "<!---->", "<?target ?>", "<?xml-stylesheet?>",
            "<!ELEMENT a ANY>", "</>", "< a>", "<a", "<1a/>", "<!-- -->-->", "<![CDATA[]]]]><![CDATA[>]]>", "<!DOCTYPE>",
        ];

        private static readonly string[] s_badNames =
        [
            "1a", "a$", "a b", "-x", ":", "a:b:c", ":a", "a:", "xmlns:x", "xml:x", "\u00D7", "a.b-c_d", "\u00E9", "xml", "XML", "xmlns", "a\u0301", "\u2028",
        ];

        public static void DeleteElement(XmlModel model, MutationContext context)
        {
            XmlElementInfo? info = Pick(model.Flatten(), context.Random, includeRoot: false, model);
            _ = info?.Siblings.Remove(info.Element);
        }

        public static void DuplicateElement(XmlModel model, MutationContext context)
        {
            XmlElementInfo? info = Pick(model.Flatten(), context.Random, includeRoot: false, model);
            if (info is not null)
            {
                info.Siblings.Insert(info.Siblings.IndexOf(info.Element) + 1, info.Element.Clone());
            }
        }

        public static void ReorderElements(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            List<XmlElementInfo> infos = [.. model.Flatten().Where(static info => info.Element.Children.OfType<XmlElement>().Count() >= 2)];
            if (infos.Count == 0)
            {
                return;
            }

            List<XmlNode> children = infos[random.Next(infos.Count)].Element.Children;
            int[] positions = [.. Enumerable.Range(0, children.Count).Where(i => children[i] is XmlElement)];
            int first = positions[random.Next(positions.Length)];
            int second = positions[random.Next(positions.Length)];
            (children[first], children[second]) = (children[second], children[first]);
        }

        public static void BoundaryAttribute(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            List<(XmlElement Element, XmlAttribute Attribute)> candidates = ValueAttributes(model);
            if (candidates.Count == 0)
            {
                return;
            }

            XmlAttribute attribute = candidates[random.Next(candidates.Count)].Attribute;
            string value = SimpleTypeBoundaries.Pick(random, LocalOf(attribute.Name));
            attribute.Value = model.Fit(XmlModel.EscapeAttribute(value, attribute.Quote));
        }

        public static void AddAttribute(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            XmlElementInfo? info = Pick(model.Flatten(), random, includeRoot: true, model);
            if (info is null)
            {
                return;
            }

            string name = s_attributeNames[random.Next(s_attributeNames.Length)];
            if (info.Element.Attributes.Any(attribute => attribute.Name == name))
            {
                return;
            }

            string value = SimpleTypeBoundaries.Pick(random, LocalOf(name));
            info.Element.Attributes.Insert(random.Next(info.Element.Attributes.Count + 1), new XmlAttribute(name, model.Fit(XmlModel.EscapeAttribute(value, '"'))));
        }

        public static void DeleteAttribute(XmlModel model, MutationContext context)
        {
            List<(XmlElement Element, XmlAttribute Attribute)> candidates = ValueAttributes(model);
            if (candidates.Count == 0)
            {
                return;
            }

            (XmlElement element, XmlAttribute attribute) = candidates[context.Random.Next(candidates.Count)];
            _ = element.Attributes.Remove(attribute);
        }

        public static void RenamePrefix(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            List<XmlElementInfo> infos = model.Flatten();
            List<(XmlElement Element, XmlAttribute Declaration)> declarations =
            [
                .. infos.SelectMany(static info => info.Element.Attributes.Where(static attribute => attribute.IsNamespaceDeclaration && attribute.Name.Length > 6 && attribute.Name[6..] is not ("xml" or "xmlns"))
                    .Select(attribute => (info.Element, attribute))),
            ];
            if (declarations.Count == 0)
            {
                return;
            }

            (XmlElement scopeElement, XmlAttribute declaration) = declarations[random.Next(declarations.Count)];
            string oldPrefix = declaration.Name[6..];
            HashSet<string> used = [.. infos.SelectMany(static info => info.Scope.Keys)];
            string[] free = [.. s_prefixes.Where(prefix => !used.Contains(prefix) && prefix != oldPrefix)];
            if (free.Length == 0)
            {
                return;
            }

            string newPrefix = free[random.Next(free.Length)];
            declaration.Name = "xmlns:" + newPrefix;
            RenameInSubtree(scopeElement, oldPrefix, newPrefix);
        }

        public static void ChangeNamespace(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            List<XmlAttribute> declarations = [.. model.Flatten().SelectMany(static info => info.Element.Attributes.Where(static attribute => attribute.IsNamespaceDeclaration))];
            if (declarations.Count == 0)
            {
                return;
            }

            XmlAttribute declaration = declarations[random.Next(declarations.Count)];

            // Two prefixes bound to one namespace could make two attributes the same by expanded name, and a prefix cannot be bound to the
            // empty namespace (an unbinding is only legal for the default namespace).
            string[] free = [.. s_namespaces.Where(uri => !declarations.Any(other => other != declaration && other.Value == uri) && (uri.Length > 0 || declaration.Name == "xmlns"))];
            if (free.Length > 0)
            {
                declaration.Value = free[random.Next(free.Length)];
            }
        }

        public static void SwitchElementPrefix(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            List<XmlElementInfo> candidates = [.. model.Flatten().Where(static info => info.Element.Prefix.Length > 0 && info.Scope.Keys.Count(static key => key.Length > 0) >= 2)];
            if (candidates.Count == 0)
            {
                return;
            }

            XmlElementInfo info = candidates[random.Next(candidates.Count)];
            string[] others = [.. info.Scope.Keys.Where(key => key.Length > 0 && key != info.Element.Prefix).Order(StringComparer.Ordinal)];
            if (others.Length > 0)
            {
                info.Element.Name = others[random.Next(others.Length)] + ":" + info.Element.LocalName;
            }
        }

        public static void InsertMce(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            List<XmlElementInfo> infos = model.Flatten();
            XmlElementInfo? info = Pick(infos, random, includeRoot: false, model);
            switch (random.Next(3))
            {
                case 0 when info is not null:
                    WrapInAlternateContent(model, info, random);
                    break;
                case 1:
                    // mc:Ignorable on the root, with a prefix that is declared, not declared, or declared twice.
                    XmlElement? root = model.Root;
                    if (root is not null)
                    {
                        EnsureMce(root);
                        string[] values = ["fz", "fz fz", "undeclared", string.Empty, " ", "fz w14 w15", "mc", "xml"];
                        _ = AddUnique(root, "mc:Ignorable", values[random.Next(values.Length)]);
                        if (random.OneIn(2))
                        {
                            _ = AddUnique(root, "xmlns:fz", "urn:powersharp:fuzz");
                        }
                    }

                    break;
                default:
                    if (info is not null)
                    {
                        EnsureMce(info.Element);
                        string[] names = ["mc:MustUnderstand", "mc:ProcessContent", "mc:PreserveElements", "mc:PreserveAttributes", "mc:Ignorable"];
                        _ = AddUnique(info.Element, names[random.Next(names.Length)], random.OneIn(2) ? "fz" : string.Empty);
                        _ = AddUnique(info.Element, "xmlns:fz", "urn:powersharp:fuzz");
                    }

                    break;
            }
        }

        public static void DeepNesting(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            XmlElementInfo? info = Pick(model.Flatten(), random, includeRoot: true, model);
            if (info is null)
            {
                return;
            }

            string name = info.Element.LocalName;
            int[] depths = [8, 32, 100, 250, 600, 1500];
            int depth = Math.Min(depths[random.Next(depths.Length)], Budget(model, context) / (2 * name.Length + 5));
            if (depth < 2)
            {
                return;
            }

            string open = string.Concat(Enumerable.Repeat("<" + name + ">", depth));
            string close = string.Concat(Enumerable.Repeat("</" + name + ">", depth));
            int index = info.Siblings.IndexOf(info.Element);
            info.Siblings.Insert(index + 1, new XmlRawNode(XmlRawKind.Other, close));
            info.Siblings.Insert(index, new XmlRawNode(XmlRawKind.Other, open));
        }

        public static void ChangeText(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            List<XmlElementInfo> infos = model.Flatten();
            List<(XmlElement Parent, XmlRawNode Node)> texts = [.. infos.SelectMany(static info => info.Element.Children.OfType<XmlRawNode>().Where(static node => node.Kind == XmlRawKind.Text).Select(node => (info.Element, node)))];
            string replacement = model.Fit(s_texts[random.Next(s_texts.Length)]);
            if (texts.Count > 0 && random.Next(4) != 0)
            {
                texts[random.Next(texts.Count)].Node.Text = replacement;
            }
            else if (infos.Count > 0)
            {
                XmlElement element = infos[random.Next(infos.Count)].Element;
                if (!element.SelfClosing)
                {
                    element.Children.Insert(random.Next(element.Children.Count + 1), new XmlRawNode(XmlRawKind.Text, replacement));
                }
            }
        }

        public static void InsertNode(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            List<XmlElementInfo> infos = [.. model.Flatten().Where(static info => !info.Element.SelfClosing)];
            if (infos.Count == 0)
            {
                return;
            }

            XmlElementInfo info = infos[random.Next(infos.Count)];
            XmlNode node;
            switch (random.Next(7))
            {
                case 0:
                    node = new XmlRawNode(XmlRawKind.Comment, "<!--" + s_comments[random.Next(s_comments.Length)] + "-->");
                    break;
                case 1:
                    node = new XmlRawNode(XmlRawKind.ProcessingInstruction, s_processingInstructions[random.Next(s_processingInstructions.Length)]);
                    break;
                case 2:
                    node = new XmlRawNode(XmlRawKind.CData, model.Fit(s_cdata[random.Next(s_cdata.Length)]));
                    break;
                case 3:
                    node = new XmlRawNode(XmlRawKind.Text, model.Fit(s_texts[random.Next(s_texts.Length)]));
                    break;
                case 4:
                    var empty = new XmlElement("fz:e");
                    empty.Attributes.Add(new XmlAttribute("xmlns:fz", "urn:powersharp:fuzz"));
                    empty.SelfClosing = random.OneIn(2);
                    node = empty;
                    break;
                default:
                    (string Name, string[] Values)[] special =
                    [
                        ("xml:space", ["preserve", "default"]),
                        ("xml:lang", ["en-US", string.Empty, "x", "de", "i-klingon"]),
                        ("xml:base", ["a/b", string.Empty, "http://example.com/"]),
                        ("xml:id", ["fz1"]),
                    ];
                    (string name, string[] values) = special[random.Next(special.Length)];
                    _ = AddUnique(info.Element, name, values[random.Next(values.Length)]);
                    return;
            }

            info.Element.Children.Insert(random.Next(info.Element.Children.Count + 1), node);
        }

        public static void DeclareEntities(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            XmlElement? root = model.Root;
            if (root is null || model.Nodes.OfType<XmlRawNode>().Any(static node => node.Kind == XmlRawKind.DocumentType))
            {
                return;
            }

            StringBuilder declarations = new();
            string reference;
            switch (random.Next(4))
            {
                case 0:
                    _ = declarations.Append("<!ENTITY e0 \"x\">");
                    reference = "&e0;";
                    break;
                case 1:
                    // Nested entities that expand to a few thousand characters.
                    int levels = 2 + random.Next(2);
                    int fanOut = 3 + random.Next(6);
                    _ = declarations.Append("<!ENTITY e0 \"lol\">");
                    for (int level = 1; level <= levels; level++)
                    {
                        _ = declarations.Append(CultureInfo.InvariantCulture, $"<!ENTITY e{level} \"{string.Concat(Enumerable.Repeat($"&e{level - 1};", fanOut))}\">");
                    }

                    reference = $"&e{levels};";
                    break;
                case 2:
                    _ = declarations.Append("<!ENTITY e0 \"<b>x</b>\">");
                    reference = "&e0;";
                    break;
                default:
                    _ = declarations.Append("<!ENTITY % p \"<!ENTITY e0 'x'>\">%p;");
                    reference = "&e0;";
                    break;
            }

            string doctype = $"<!DOCTYPE {root.Name} [{declarations}]>";
            int at = model.Nodes.Count > 0 && model.Nodes[0] is XmlRawNode { Kind: XmlRawKind.Declaration } ? 1 : 0;
            model.Nodes.Insert(at, new XmlRawNode(XmlRawKind.DocumentType, doctype));
            List<XmlElementInfo> infos = [.. model.Flatten().Where(static info => !info.Element.SelfClosing)]; 
            if (infos.Count > 0)
            {
                infos[random.Next(infos.Count)].Element.Children.Add(new XmlRawNode(XmlRawKind.Text, reference));
            }
        }

        public static void ChangeEncoding(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            switch (random.Next(5))
            {
                case 0:
                    model.Encoding = XmlEncodingKind.Utf8;
                    model.Bom = random.OneIn(2);
                    SetDeclaredEncoding(model, "UTF-8");
                    break;
                case 1:
                    model.Encoding = XmlEncodingKind.Utf16LittleEndian;
                    model.Bom = true;
                    SetDeclaredEncoding(model, "UTF-16");
                    break;
                case 2:
                    model.Encoding = XmlEncodingKind.Utf16BigEndian;
                    model.Bom = true;
                    SetDeclaredEncoding(model, "UTF-16");
                    break;
                case 3:
                    model.EscapeBeyondLatin1();
                    model.Encoding = XmlEncodingKind.Latin1;
                    model.Bom = false;
                    SetDeclaredEncoding(model, "ISO-8859-1");
                    break;
                default:
                    if (model.Encoding == XmlEncodingKind.Utf8)
                    {
                        model.Bom = !model.Bom;
                    }

                    break;
            }
        }

        public static void WideElement(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            XmlElementInfo? info = Pick(model.Flatten(), random, includeRoot: true, model);
            if (info is null)
            {
                return;
            }

            int budget = Budget(model, context);
            if (random.OneIn(2))
            {
                int count = Math.Min(budget / 12, 1 + random.Next(random.OneIn(4) ? 400 : 40));
                for (int i = 0; i < count; i++)
                {
                    info.Element.Attributes.Add(new XmlAttribute("q" + i.ToString(CultureInfo.InvariantCulture), model.Fit(XmlModel.EscapeAttribute(SimpleTypeBoundaries.Pick(random), '"'))));
                }
            }
            else if (info.Parent is not null)
            {
                string text = XmlModel.ElementText(info.Element);
                int count = Math.Min(budget / Math.Max(1, text.Length), 1 + random.Next(random.OneIn(4) ? 300 : 30));
                int index = info.Siblings.IndexOf(info.Element);
                for (int i = 0; i < count; i++)
                {
                    info.Siblings.Insert(index + 1, info.Element.Clone());
                }
            }
        }

        public static void Requote(XmlModel model, MutationContext context)
        {
            List<(XmlElement Element, XmlAttribute Attribute)> candidates = ValueAttributes(model);
            if (candidates.Count == 0)
            {
                return;
            }

            XmlAttribute attribute = candidates[context.Random.Next(candidates.Count)].Attribute;
            char other = attribute.Quote == '"' ? '\'' : '"';
            if (!attribute.Value.Contains(other, StringComparison.Ordinal))
            {
                attribute.Quote = other;
            }
        }

        public static void RemoveEndTag(XmlModel model, MutationContext context)
        {
            XmlElementInfo? info = Pick(model.Flatten(), context.Random, includeRoot: true, model);
            if (info is not null)
            {
                info.Element.SelfClosing = false;
                info.Element.MissingEnd = true;
            }
        }

        public static void RemoveStartTag(XmlModel model, MutationContext context)
        {
            XmlElementInfo? info = Pick(model.Flatten(), context.Random, includeRoot: true, model);
            if (info is null)
            {
                return;
            }

            int index = info.Siblings.IndexOf(info.Element);
            info.Siblings.RemoveAt(index);
            List<XmlNode> replacement = [.. info.Element.Children];
            if (!info.Element.SelfClosing && !info.Element.MissingEnd)
            {
                replacement.Add(new XmlRawNode(XmlRawKind.Other, "</" + (info.Element.EndName ?? info.Element.Name) + ">"));
            }

            info.Siblings.InsertRange(index, replacement);
        }

        public static void MismatchEndTag(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            List<XmlElementInfo> infos = model.Flatten();
            XmlElementInfo? info = Pick(infos, random, includeRoot: true, model);
            if (info is not null)
            {
                string[] alternatives = [.. infos.Select(static other => other.Element.Name), "x", info.Element.Name.ToUpperInvariant(), info.Element.Name + "x", string.Empty];
                info.Element.SelfClosing = false;
                info.Element.EndName = alternatives[random.Next(alternatives.Length)];
            }
        }

        public static void BreakAttribute(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            XmlElementInfo? info = Pick(model.Flatten(), random, includeRoot: true, model);
            if (info is null)
            {
                return;
            }

            XmlElement element = info.Element;
            switch (random.Next(10))
            {
                case 0:
                    XmlAttribute? existing = element.Attributes.FirstOrDefault(static attribute => attribute.Literal is null);
                    element.Attributes.Add(existing is null ? new XmlAttribute("a", "1") : existing.Clone());
                    element.Attributes.Add(new XmlAttribute(existing?.Name ?? "a", "2"));
                    break;
                case 1:
                    element.Attributes.Add(new XmlAttribute("a", "1") { Literal = "a=1" });
                    break;
                case 2:
                    element.Attributes.Add(new XmlAttribute("a", "1") { Literal = "a\"1\"" });
                    break;
                case 3:
                    element.Attributes.Add(new XmlAttribute("a", "<") { Literal = "a=\"<\"" });
                    break;
                case 4:
                    string[] references = ["a=\"&\"", "a=\"&amp\"", "a=\"&#x\"", "a=\"&nosuch;\"", "a='\"'", "a=\"'\"", "a=\"\t\n\""];
                    element.Attributes.Add(new XmlAttribute("a", string.Empty) { Literal = references[random.Next(references.Length)] });
                    break;
                case 5:
                    string[] names = ["1a=\"x\"", "a$=\"x\"", "-a=\"x\"", "a:b:c=\"x\"", "=\"x\"", "a=\"x\"b=\"y\""];
                    element.Attributes.Add(new XmlAttribute("a", string.Empty) { Literal = names[random.Next(names.Length)] });
                    break;
                case 6:
                    element.Attributes.Add(new XmlAttribute("xmlns:fz", string.Empty));
                    break;
                case 7:
                    // Two prefixes for one namespace, used for the same local attribute name: a duplicate by expanded name.
                    element.Attributes.Add(new XmlAttribute("xmlns:fz1", "urn:powersharp:fuzz"));
                    element.Attributes.Add(new XmlAttribute("xmlns:fz2", "urn:powersharp:fuzz"));
                    element.Attributes.Add(new XmlAttribute("fz1:n", "1"));
                    element.Attributes.Add(new XmlAttribute("fz2:n", "2"));
                    break;
                case 8:
                    string[] reserved = ["xmlns:xml", "xmlns:xmlns", "xmlns"];
                    string[] values = ["urn:bad", "http://www.w3.org/2000/xmlns/", "http://www.w3.org/XML/1998/namespace"];
                    element.Attributes.Add(new XmlAttribute(reserved[random.Next(reserved.Length)], values[random.Next(values.Length)]));
                    break;
                default:
                    element.Name = "zz:" + element.LocalName;
                    break;
            }
        }

        public static void IllegalCharacter(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            List<XmlElementInfo> infos = [.. model.Flatten().Where(static info => !info.Element.SelfClosing)];
            if (infos.Count == 0)
            {
                return;
            }

            string text = context.Dictionary.Count > 0 && random.OneIn(4)
                ? Encoding.UTF8.GetString(context.Dictionary[random.Next(context.Dictionary.Count)])
                : s_illegal[random.Next(s_illegal.Length)];
            XmlElement element = infos[random.Next(infos.Count)].Element;
            element.Children.Insert(random.Next(element.Children.Count + 1), new XmlRawNode(XmlRawKind.Text, model.Fit(text)));
        }

        public static void BreakComment(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            string text = s_rawNodes[random.Next(s_rawNodes.Length)];
            List<XmlElementInfo> infos = model.Flatten();
            if (infos.Count == 0 || random.OneIn(4))
            {
                model.Nodes.Insert(random.Next(model.Nodes.Count + 1), new XmlRawNode(XmlRawKind.Other, text));
                return;
            }

            XmlElement element = infos[random.Next(infos.Count)].Element;
            element.Children.Insert(random.Next(element.Children.Count + 1), new XmlRawNode(XmlRawKind.Other, text));
        }

        public static void TruncateDocument(XmlModel model, MutationContext context)
        {
            model.TruncateTo = context.Random.Next(model.ToText().Length + 1);
        }

        public static void BreakStructure(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            XmlElement? root = model.Root;
            if (root is null)
            {
                return;
            }

            switch (random.Next(5))
            {
                case 0:
                    model.Nodes.Add(root.Clone());
                    break;
                case 1:
                    model.Nodes.Insert(model.Nodes.IndexOf(root), new XmlRawNode(XmlRawKind.Text, "junk"));
                    break;
                case 2:
                    model.Nodes.Add(new XmlRawNode(XmlRawKind.Text, "trailing"));
                    break;
                case 3:
                    _ = model.Nodes.Remove(root);
                    break;
                default:
                    model.Nodes.Insert(0, new XmlRawNode(XmlRawKind.Text, " "));
                    break;
            }
        }

        public static void BreakDeclaration(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            switch (random.Next(7))
            {
                case 0:
                    string[] labels = ["UTF-16", "ISO-8859-1", "x-unknown", "utf8", string.Empty, "UTF-32", "US-ASCII", "Shift_JIS", "windows-1252"];
                    SetDeclaration(model, null, labels[random.Next(labels.Length)], null);
                    break;
                case 1:
                    string[] versions = ["1.1", "2.0", string.Empty, "1.", "1.0 "];
                    SetDeclaration(model, versions[random.Next(versions.Length)], null, null);
                    break;
                case 2:
                    string[] standalone = ["maybe", "yes ", "YES", string.Empty, "no"];
                    SetDeclaration(model, null, null, standalone[random.Next(standalone.Length)]);
                    break;
                case 3:
                    // Bytes that are not UTF-8 under a UTF-8 declaration.
                    model.Encoding = XmlEncodingKind.Latin1;
                    model.Bom = false;
                    SetDeclaration(model, null, "UTF-8", null);
                    model.Nodes.Insert(model.Nodes.Count, new XmlRawNode(XmlRawKind.Text, "\u00E9\u00FF\u0080"));
                    break;
                case 4:
                    // A byte order mark that contradicts the declaration.
                    model.Encoding = random.OneIn(2) ? XmlEncodingKind.Utf16LittleEndian : XmlEncodingKind.Utf16BigEndian;
                    model.Bom = true;
                    SetDeclaration(model, null, "UTF-8", null);
                    break;
                case 5:
                    // UTF-16 text that carries no byte order mark and no declaration the reader could use to switch.
                    model.Encoding = XmlEncodingKind.Utf16LittleEndian;
                    model.Bom = false;
                    SetDeclaration(model, null, "UTF-8", null);
                    break;
                default:
                    model.Nodes.Insert(model.Nodes.Count > 0 && model.Nodes[0] is XmlRawNode { Kind: XmlRawKind.Declaration } ? 1 : 0, new XmlRawNode(XmlRawKind.Declaration, "<?xml version=\"1.0\"?>"));
                    break;
            }
        }

        public static void BreakName(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            XmlElementInfo? info = Pick(model.Flatten(), random, includeRoot: true, model);
            if (info is null)
            {
                return;
            }

            info.Element.Name = random.OneIn(6)
                ? new string('n', 1 + random.Next(Math.Max(1, Math.Min(2000, Budget(model, context) / 2))))
                : s_badNames[random.Next(s_badNames.Length)];
        }

        public static void BreakDocumentType(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            XmlElement? root = model.Root;
            if (root is null)
            {
                return;
            }

            string rootName = root.Name;
            switch (random.Next(6))
            {
                case 5:
                    AddDoctype(model, random.OneIn(2) ? $"<!DOCTYPE {rootName} [<!ENTITY e0 SYSTEM \"file:///etc/passwd\">]>" : $"<!DOCTYPE {rootName} SYSTEM \"http://127.0.0.1:1/x.dtd\">", "&e0;");
                    break;
                case 0:
                    AddDoctype(model, $"<!DOCTYPE {rootName} [<!ENTITY a \"&a;\">]>", "&a;");
                    break;
                case 1:
                    AddDoctype(model, $"<!DOCTYPE {rootName}>", "&undefined;");
                    break;
                case 2:
                    AddDoctype(model, $"<!DOCTYPE {rootName}><!DOCTYPE {rootName}>", null);
                    break;
                case 3:
                    model.Nodes.Add(new XmlRawNode(XmlRawKind.DocumentType, $"<!DOCTYPE {rootName}>"));
                    break;
                default:
                    // Ten levels of ten: a billion characters when expanded.
                    var entities = new StringBuilder("<!ENTITY e0 \"lol\">");
                    for (int level = 1; level <= 9; level++)
                    {
                        _ = entities.Append(CultureInfo.InvariantCulture, $"<!ENTITY e{level} \"{string.Concat(Enumerable.Repeat($"&e{level - 1};", 10))}\">");
                    }

                    AddDoctype(model, $"<!DOCTYPE {rootName} [{entities}]>", "&e9;");
                    break;
            }
        }

        public static void UnbalancedNesting(XmlModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            int count = Math.Min(Budget(model, context) / 3, random.OneIn(2) ? 64 : 2000);
            if (count < 1)
            {
                return;
            }

            XmlElement? root = model.Root;
            string open = string.Concat(Enumerable.Repeat("<a>", count));
            if (root is not null && random.OneIn(2))
            {
                root.Children.Insert(random.Next(root.Children.Count + 1), new XmlRawNode(XmlRawKind.Other, open));
            }
            else
            {
                model.Nodes.Add(new XmlRawNode(XmlRawKind.Other, open));
            }
        }

        private static void AddDoctype(XmlModel model, string doctype, string? reference)
        {
            int at = model.Nodes.Count > 0 && model.Nodes[0] is XmlRawNode { Kind: XmlRawKind.Declaration } ? 1 : 0;
            model.Nodes.Insert(at, new XmlRawNode(XmlRawKind.DocumentType, doctype));
            if (reference is not null && model.Root is { SelfClosing: false } root)
            {
                root.Children.Add(new XmlRawNode(XmlRawKind.Text, reference));
            }
        }

        /// <summary>The number of characters that can be added before the document reaches the length limit.</summary>
        private static int Budget(XmlModel model, MutationContext context)
        {
            int unit = model.Encoding is XmlEncodingKind.Utf16LittleEndian or XmlEncodingKind.Utf16BigEndian ? 2 : 1;
            return Math.Max(0, context.MaxLength / unit - model.ToText().Length);
        }

        private static XmlElementInfo? Pick(List<XmlElementInfo> infos, FuzzRandom random, bool includeRoot, XmlModel model)
        {
            XmlElement? root = model.Root;
            List<XmlElementInfo> candidates = includeRoot ? infos : [.. infos.Where(info => info.Element != root)];
            return candidates.Count == 0 ? null : candidates[random.Next(candidates.Count)];
        }

        private static List<(XmlElement Element, XmlAttribute Attribute)> ValueAttributes(XmlModel model)
        {
            return
            [
                .. model.Flatten().SelectMany(static info => info.Element.Attributes
                    .Where(static attribute => attribute.Literal is null && !attribute.IsNamespaceDeclaration && !attribute.Name.StartsWith("xml:", StringComparison.Ordinal))
                    .Select(attribute => (info.Element, attribute))),
            ];
        }

        private static string LocalOf(string name)
        {
            int colon = name.IndexOf(':', StringComparison.Ordinal);
            return colon < 0 ? name : name[(colon + 1)..];
        }

        /// <summary>Renames a prefix in an element and below it, except where a nested declaration binds the prefix again.</summary>
        private static void RenameInSubtree(XmlElement start, string oldPrefix, string newPrefix)
        {
            var stack = new Stack<XmlElement>();
            stack.Push(start);
            while (stack.Count > 0)
            {
                XmlElement element = stack.Pop();
                if (element != start && element.Attributes.Any(attribute => attribute.Name == "xmlns:" + oldPrefix))
                {
                    continue;
                }

                if (element.Prefix == oldPrefix)
                {
                    element.Name = newPrefix + ":" + element.LocalName;
                }

                foreach (XmlAttribute attribute in element.Attributes.Where(attribute => attribute.Literal is null && !attribute.IsNamespaceDeclaration && attribute.Name.StartsWith(oldPrefix + ":", StringComparison.Ordinal)))
                {
                    attribute.Name = newPrefix + attribute.Name[oldPrefix.Length..];
                }

                foreach (XmlElement child in element.Children.OfType<XmlElement>())
                {
                    stack.Push(child);
                }
            }
        }

        private static void EnsureMce(XmlElement element)
        {
            _ = AddUnique(element, "xmlns:mc", MceNamespace);
        }

        private static bool AddUnique(XmlElement element, string name, string value)
        {
            if (element.Attributes.Any(attribute => attribute.Name == name))
            {
                return false;
            }

            element.Attributes.Add(new XmlAttribute(name, value));
            return true;
        }

        private static void WrapInAlternateContent(XmlModel model, XmlElementInfo info, FuzzRandom random)
        {
            var alternate = new XmlElement("mc:AlternateContent");
            alternate.Attributes.Add(new XmlAttribute("xmlns:mc", MceNamespace));
            var choice = new XmlElement("mc:Choice");
            string[] requires = ["fz", "fz fz", string.Empty, "undeclared", "a14 p14", "xml"];
            choice.Attributes.Add(new XmlAttribute("Requires", requires[random.Next(requires.Length)]));
            choice.Attributes.Add(new XmlAttribute("xmlns:fz", "urn:powersharp:fuzz"));
            int index = info.Siblings.IndexOf(info.Element);
            info.Siblings[index] = alternate;
            choice.Children.Add(info.Element);
            alternate.Children.Add(choice);
            if (!random.OneIn(4))
            {
                var fallback = new XmlElement("mc:Fallback");
                if (random.OneIn(2))
                {
                    fallback.Children.Add(info.Element.Clone());
                }
                else
                {
                    fallback.SelfClosing = true;
                }

                alternate.Children.Add(fallback);
            }

            if (random.OneIn(4))
            {
                var second = new XmlElement("mc:Choice");
                second.Attributes.Add(new XmlAttribute("Requires", "fz"));
                second.Attributes.Add(new XmlAttribute("xmlns:fz", "urn:powersharp:fuzz"));
                second.SelfClosing = true;
                alternate.Children.Insert(1, second);
            }

        }

        private static void SetDeclaredEncoding(XmlModel model, string label)
        {
            SetDeclaration(model, null, label, null);
        }

        /// <summary>Writes the XML declaration with the values given; a value that is <see langword="null"/> keeps what the declaration has.</summary>
        private static void SetDeclaration(XmlModel model, string? version, string? encoding, string? standalone)
        {
            XmlRawNode? declaration = model.Nodes.Count > 0 ? model.Nodes[0] as XmlRawNode : null;
            if (declaration is not { Kind: XmlRawKind.Declaration })
            {
                declaration = null;
            }

            string oldVersion = PseudoAttribute(declaration?.Text, "version") ?? "1.0";
            string? oldEncoding = PseudoAttribute(declaration?.Text, "encoding");
            string? oldStandalone = PseudoAttribute(declaration?.Text, "standalone");
            StringBuilder text = new StringBuilder("<?xml version=\"").Append(version ?? oldVersion).Append('"');
            string? newEncoding = encoding ?? oldEncoding;
            if (newEncoding is not null)
            {
                _ = text.Append(" encoding=\"").Append(newEncoding).Append('"');
            }

            string? newStandalone = standalone ?? oldStandalone;
            if (newStandalone is not null)
            {
                _ = text.Append(" standalone=\"").Append(newStandalone).Append('"');
            }

            _ = text.Append("?>");
            if (declaration is null)
            {
                model.Nodes.Insert(0, new XmlRawNode(XmlRawKind.Declaration, text.ToString()));
            }
            else
            {
                declaration.Text = text.ToString();
            }
        }

        private static string? PseudoAttribute(string? declaration, string name)
        {
            if (declaration is null)
            {
                return null;
            }

            int start = declaration.IndexOf(name + "=", StringComparison.Ordinal);
            if (start < 0 || start + name.Length + 2 >= declaration.Length)
            {
                return null;
            }

            char quote = declaration[start + name.Length + 1];
            if (quote is not ('"' or '\''))
            {
                return null;
            }

            int end = declaration.IndexOf(quote, start + name.Length + 2);
            return end < 0 ? null : declaration[(start + name.Length + 2)..end];
        }
    }
}
