// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>
/// Maps <c>a:effectDag</c>, the graph form of <c>EG_EffectProperties</c>, to an <see cref="EffectDag"/> and back, and the <c>a:cont</c> containers that it shares with the
/// <c>a:alphaMod</c> effect of a blip (spec 10 section 5.7, FR-FMT-129, SR-FMT-060, SR-FMT-070, SR-FMT-083). The reader of a container of effect properties calls
/// <see cref="IsEffectDag"/> on its children and <see cref="Read"/> on the one that is the graph, next to <see cref="EffectListReader"/> for the list form.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> The element is taken as the raw XML of the file, which the record keeps, and the tree is read from that text with the same readers as the rest of the part.
/// <see cref="Read"/> is called with the reader on the start tag and returns with the reader on the end tag, or on the start tag when the element is empty. Diagnostics of the
/// tree are located at the line and column of the element in the part, with the element path inside it.
/// </para>
/// <para>
/// <b>Mapping.</b> A container maps <c>type</c> (default <c>sib</c>; a token outside the type reads as the default with PS1002), <c>name</c>, and the children of <c>EG_Effect</c> in
/// document order: <c>a:cont</c>, <c>a:effect@ref</c>, the eight effects of <see cref="EffectList"/> through <see cref="EffectListReader"/>, the other effects of <c>a:blip</c> through
/// <see cref="BlipEffectMapping"/>, <c>a:alphaOutset@rad</c>, <c>a:blend@blend</c> with its <c>a:cont</c>, <c>a:fill</c> through <see cref="FillReader"/>, <c>a:relOff@tx/@ty</c> and
/// <c>a:xfrm@sx/@sy/@kx/@ky/@tx/@ty</c>. A missing required attribute or child is reported with PS0410 and reads as <see langword="null"/>, <see cref="BlendMode.Over"/>, an empty
/// container or <see cref="Fill.None"/>. An element that is not in the group is left out of the tree, which then is not complete.
/// </para>
/// <para>
/// <b>Limits.</b> Before a tree is built the text is scanned once: with containers nested deeper than <see cref="EffectContainer.MaxDepth"/>, or more than
/// <see cref="MaxEffectDagElements"/> elements, only the type and name of the root are read. The element is preserved and renders without effects, with PS1004 for a graph and
/// PS1011 for the container of an <c>a:alphaMod</c> (spec 10 section 8).
/// </para>
/// <para>
/// <b>Writing.</b> The element is written as the file had it. The relationship identifiers inside it belong to the part that was read, so each is replaced by the one that
/// <see cref="IBlipWriteHost"/> gives for its image or link in the part that is written (SR-FMT-038); one that led nowhere stays while
/// <see cref="IBlipWriteHost.KeepUnresolvedRelationship"/> allows it. When no identifier changes the text is written as it is. Only a container that code made for an
/// <see cref="AlphaModulateEffect"/> is written from its records.
/// </para>
/// </remarks>
internal static class EffectDagMapping
{
    /// <summary>The local name of the graph element.</summary>
    internal const string EffectDagName = "effectDag";

    /// <summary>The local name of a container inside a graph or an <c>a:alphaMod</c>.</summary>
    internal const string ContainerName = "cont";

    /// <summary>
    /// The most elements of one graph or container that are read into a tree. Neither spec 10 section 8 nor the generated resource limits of chapter 05 have a member for it, so
    /// it is a constant until they have.
    /// </summary>
    internal const int MaxEffectDagElements = 10_000;

    private const string EffectReferenceName = "effect";
    private const string AlphaOutsetName = "alphaOutset";
    private const string BlendName = "blend";
    private const string FillName = "fill";
    private const string RelativeOffsetName = "relOff";
    private const string TransformName = "xfrm";
    private const string WrapperName = "content";
    private const string MceUri = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string XmlnsUri = "http://www.w3.org/2000/xmlns/";

    private static readonly PptxAttributeOrder s_containerOrder = new("type", "name");
    private static readonly PptxAttributeOrder s_referenceOrder = new("ref");
    private static readonly PptxAttributeOrder s_alphaOutsetOrder = new("rad");
    private static readonly PptxAttributeOrder s_blendOrder = new("blend");
    private static readonly PptxAttributeOrder s_relativeOffsetOrder = new("tx", "ty");
    private static readonly PptxAttributeOrder s_transformOrder = new("sx", "sy", "kx", "ky", "tx", "ty");

    private static readonly char[] s_whiteSpace = [' ', '\t', '\r', '\n'];

    // The raw XML of an element is well-formed, was read under the limits of the part and has no document type declaration.
    private static readonly XmlReaderSettings s_rawSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CheckCharacters = false,
        IgnoreComments = false,
        IgnoreProcessingInstructions = false,
        IgnoreWhitespace = false,
    };

    private static readonly XmlWriterSettings s_rawWriterSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        OmitXmlDeclaration = true,
        Indent = false,
        NewLineHandling = NewLineHandling.Entitize,
        CheckCharacters = false,
    };

    // PS0410 is owned by chapter 04 and is not among the generated descriptors of this assembly; the value reader declares it the same way.
    private static readonly DiagnosticDescriptor s_missingValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    /// <summary>Tells whether the reader is on <c>a:effectDag</c>.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns><see langword="true"/> when the current node is the element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public static bool IsEffectDag(PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.NodeType == XmlNodeType.Element && TextReadSupport.IsDrawingMl(reader, EffectDagName);
    }

    /// <summary>Reads the <c>a:effectDag</c> element that the reader is on (SR-FMT-060, SR-FMT-070).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of <c>a:effectDag</c>. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="blipHost">The part that holds the element, for the image relationships of the fills inside it.</param>
    /// <returns>The graph.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of <c>a:effectDag</c>.</exception>
    public static EffectDag Read(PptxReadContext context, PptxPartReader reader, IBlipReadHost blipHost)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(blipHost);
        _ = reader.MoveToElement();
        if (!IsEffectDag(reader))
        {
            throw new ArgumentException("The reader must be on the start tag of a:effectDag.", nameof(reader));
        }

        EffectContainer root = ReadSource(context, reader, blipHost, DiagnosticDescriptors.EffectDAGRenderedApproximately, out EffectDagSource source, out bool isComplete);
        return new EffectDag(root, source, isComplete);
    }

    /// <summary>
    /// Reads the <c>a:cont</c> element of an <c>a:alphaMod</c> that the reader is on (SR-FMT-083). One inside a graph or container that is being read is read in place, because
    /// the text of the outer element holds it.
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of <c>a:cont</c>. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="host">The part that holds the element.</param>
    /// <param name="source">The element as the file wrote it, or <see langword="null"/> when an outer element holds it.</param>
    /// <returns>The container.</returns>
    internal static EffectContainer ReadModulateContainer(PptxReadContext context, PptxPartReader reader, IBlipReadHost host, out EffectDagSource? source)
    {
        if (host is TreeHost tree)
        {
            source = null;
            return ReadContainer(context, reader, new PptxValueReader(context, reader), tree, withChildren: true);
        }

        EffectContainer container = ReadSource(
            context,
            reader,
            host,
            DiagnosticDescriptors.ImageEffectCombinationApproximatedOrSkipped,
            out EffectDagSource read,
            out _);
        source = read;
        return container;
    }

    /// <summary>Writes a graph as <c>a:effectDag</c>, as the file that it was read from had it (SR-FMT-070).</summary>
    /// <param name="writer">The part writer, with the container element open and the children that precede the effect properties written.</param>
    /// <param name="dag">The graph, or <see langword="null"/> to write nothing.</param>
    /// <param name="blipHost">The part that is written, where the image relationships are created.</param>
    /// <returns><see langword="true"/> when an element was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="blipHost"/> is <see langword="null"/>.</exception>
    public static bool Write(PptxXmlWriter writer, EffectDag? dag, IBlipWriteHost blipHost)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(blipHost);
        if (dag is null)
        {
            return false;
        }

        WriteSource(writer, dag.Source, blipHost);
        return true;
    }

    /// <summary>Writes the raw XML of a graph or container with its relationship identifiers replaced by those of the part that is written (SR-FMT-038).</summary>
    /// <param name="writer">The part writer.</param>
    /// <param name="source">The element as the file wrote it.</param>
    /// <param name="host">The part that is written.</param>
    internal static void WriteSource(PptxXmlWriter writer, EffectDagSource source, IBlipWriteHost host)
    {
        writer.Writer.WriteRaw(source.Relationships.IsEmpty ? source.Xml : Remap(source, host));
    }

    /// <summary>Registers on the root of the part the namespaces that <see cref="WriteContainer"/> uses for the fills inside a container (FR-PPTX-061).</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="container">The container. Its nesting is bounded when it is created (<see cref="EffectContainer.MaxDepth"/>).</param>
    internal static void RegisterNamespaces(NamespaceOrder namespaces, EffectContainer container)
    {
        foreach (DagEffect child in container.Children)
        {
            switch (child)
            {
                case DagContainer nested:
                    RegisterNamespaces(namespaces, nested.Container);
                    break;
                case DagBlend blend:
                    RegisterNamespaces(namespaces, blend.Container);
                    break;
                case DagFill fill:
                    FillWriter.RegisterNamespaces(namespaces, fill.Fill);
                    break;
                case DagListEffect list:
                    EffectListWriter.RegisterNamespaces(namespaces, list.Effect);
                    break;
                case DagImageEffect image:
                    BlipEffectMapping.RegisterNamespaces(namespaces, [image.Effect], null);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>Writes a container that code made as <c>a:cont</c>, with the attributes that hold the schema default left out.</summary>
    /// <param name="writer">The part writer.</param>
    /// <param name="container">The container. Its nesting is bounded when it is created (<see cref="EffectContainer.MaxDepth"/>).</param>
    /// <param name="host">The part that is written.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    internal static void WriteContainer(PptxXmlWriter writer, EffectContainer container, IBlipWriteHost host, string prefix)
    {
        writer.StartElement(prefix, ContainerName, s_containerOrder);
        writer.WriteAttribute("type", container.Type == EffectContainerType.Tree ? "tree" : "sib", "sib");
        if (container.Name is { } name)
        {
            writer.WriteAttribute("name", name);
        }

        foreach (DagEffect child in container.Children)
        {
            WriteEffect(writer, child, host, prefix);
        }

        writer.EndElement();
    }

    private static void WriteEffect(PptxXmlWriter writer, DagEffect effect, IBlipWriteHost host, string prefix)
    {
        switch (effect)
        {
            case DagContainer nested:
                WriteContainer(writer, nested.Container, host, prefix);
                return;
            case DagListEffect list:
                EffectListWriter.WriteEffects(writer, list.Effect, host, EffectListReadDetails.Empty, prefix);
                return;
            case DagImageEffect image:
                BlipEffectMapping.WriteEffect(writer, image.Effect, null, host, prefix);
                return;
            case DagEffectReference reference:
                writer.StartElement(prefix, EffectReferenceName, s_referenceOrder);
                if (reference.Reference is { } target)
                {
                    writer.WriteAttribute("ref", target);
                }

                break;
            case DagAlphaOutset outset:
                writer.StartElement(prefix, AlphaOutsetName, s_alphaOutsetOrder);
                writer.WriteCoordinate("rad", outset.Radius, CoordinateType.Coordinate, Length.Zero);
                break;
            case DagBlend blend:
                writer.StartElement(prefix, BlendName, s_blendOrder);
                writer.WriteAttribute("blend", EffectListWriter.GetBlendModeToken(blend.Blend));
                WriteContainer(writer, blend.Container, host, prefix);
                break;
            case DagFill fill:
                writer.StartElement(prefix, FillName);
                _ = FillWriter.Write(writer, fill.Fill, host, null, prefix);
                break;
            case DagRelativeOffset offset:
                writer.StartElement(prefix, RelativeOffsetName, s_relativeOffsetOrder);
                writer.WritePercentage("tx", offset.OffsetX, PercentageType.Percentage, Ratio.Zero);
                writer.WritePercentage("ty", offset.OffsetY, PercentageType.Percentage, Ratio.Zero);
                break;
            case DagTransform transform:
                writer.StartElement(prefix, TransformName, s_transformOrder);
                writer.WritePercentage("sx", transform.ScaleX, PercentageType.Percentage, Ratio.One);
                writer.WritePercentage("sy", transform.ScaleY, PercentageType.Percentage, Ratio.One);
                writer.WriteAngle("kx", transform.SkewX, AngleType.FixedAngle, Angle.Zero);
                writer.WriteAngle("ky", transform.SkewY, AngleType.FixedAngle, Angle.Zero);
                writer.WriteCoordinate("tx", transform.OffsetX, CoordinateType.Coordinate, Length.Zero);
                writer.WriteCoordinate("ty", transform.OffsetY, CoordinateType.Coordinate, Length.Zero);
                break;
            default:
                throw new ArgumentException("The effect is not one of the records of an effect container.", nameof(effect));
        }

        writer.EndElement();
    }

    // ---- the raw element ------------------------------------------------------------------------------------------------------------------

    // Takes the element that the reader is on as raw XML and reads the tree from the text.
    private static EffectContainer ReadSource(
        PptxReadContext context,
        PptxPartReader reader,
        IBlipReadHost host,
        DiagnosticDescriptor overLimit,
        out EffectDagSource source,
        out bool isComplete)
    {
        DiagnosticLocation origin = reader.CurrentLocation();
        string xml = reader.ReadRawElement(out MceScope mce);
        var scan = new SourceScan(xml);
        source = new EffectDagSource(xml, Resolve(scan.RelationshipIds, host));
        bool withinLimits = scan.Depth <= EffectContainer.MaxDepth && scan.Elements <= MaxEffectDagElements;
        if (!withinLimits)
        {
            context.Scope.Diagnostics.Report(overLimit, origin, default, "effect-dag-limit");
        }

        var tree = new TreeHost(host);
        using PptxPartReader inner = OpenSource(context, reader, origin, xml, scan.ValuePrefixes, mce);
        EffectContainer root = ReadContainer(context, inner, new PptxValueReader(context, inner), tree, withinLimits);
        isComplete = withinLimits && tree.IsComplete;
        return root;
    }

    // What the relationship identifiers lead to. Nothing is reported here: the blip reader reports the ones that a fill of the tree needs and that lead nowhere (PS1003).
    private static ImmutableArray<EffectDagRelationship> Resolve(List<string> ids, IBlipReadHost host)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        ImmutableArray<EffectDagRelationship>.Builder resolved = ImmutableArray.CreateBuilder<EffectDagRelationship>(ids.Count);
        foreach (string id in ids)
        {
            ImageReference? image = null;
            Uri? link = null;
            if (id.Length > 0 && host.GetRelationship(id) is { } relationship)
            {
                if (host.TryGetImage(relationship, out ImageReference found))
                {
                    image = found;
                }
                else if (relationship.TargetMode == TargetMode.External && Uri.TryCreate(relationship.Target, UriKind.RelativeOrAbsolute, out Uri? target))
                {
                    link = target;
                }
            }

            resolved.Add(new EffectDagRelationship(id, image, link));
        }

        return resolved.MoveToImmutable();
    }

    // Opens a part reader over the text of the element, positioned on the element. A wrapper declares the prefixes that only markup-compatibility values use, which the text
    // itself does not declare, and keeps the ignorable ones ignorable. The outer reader is at the end of the element, where the declarations of its place are in scope.
    private static PptxPartReader OpenSource(
        PptxReadContext context,
        PptxPartReader outer,
        DiagnosticLocation origin,
        string xml,
        HashSet<string> valuePrefixes,
        MceScope mce)
    {
        var declarations = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string prefix in valuePrefixes)
        {
            if (prefix is not ("xml" or "xmlns") && outer.LookupNamespace(prefix) is { Length: > 0 } namespaceUri)
            {
                declarations[prefix] = namespaceUri;
            }
        }

        var ignorable = new List<string>();
        foreach (KeyValuePair<string, string> token in mce.Ignorable)
        {
            // A prefix that stands for two namespaces can be declared once: the namespace that the values inside the element use wins.
            if (!declarations.TryGetValue(token.Key, out string? declared) || string.Equals(declared, token.Value, StringComparison.Ordinal))
            {
                declarations[token.Key] = token.Value;
                ignorable.Add(token.Key);
            }
        }

        string mcePrefix = "mc";
        while (declarations.TryGetValue(mcePrefix, out string? bound) && !IsMce(bound))
        {
            mcePrefix += "_";
        }

        declarations[mcePrefix] = MceUri;
        var buffer = new MemoryStream();
        using (var text = new StreamWriter(buffer, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true))
        using (var writer = XmlWriter.Create(text, s_rawWriterSettings))
        {
            writer.WriteStartElement(WrapperName);
            foreach (KeyValuePair<string, string> declaration in declarations)
            {
                writer.WriteAttributeString("xmlns", declaration.Key, XmlnsUri, declaration.Value);
            }

            if (ignorable.Count > 0)
            {
                writer.WriteAttributeString(mcePrefix, "Ignorable", MceUri, string.Join(' ', ignorable));
            }

            writer.WriteRaw(xml);
            writer.WriteEndElement();
        }

        buffer.Position = 0;
        PptxPartReader reader = context.OpenStream(buffer, outer.PartName ?? string.Empty, ownsStream: true);
        try
        {
            // The path of the wrapper and the element stands for the place of the element in the part.
            reader.SetOrigin(origin, 2);
            int elements = 0;
            while (elements < 2 && reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    elements++;
                }
            }

            return reader;
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    // Copies the text with every relationship identifier replaced by the one of the part that is written; the text itself when none changes.
    private static string Remap(EffectDagSource source, IBlipWriteHost host)
    {
        var known = new Dictionary<string, EffectDagRelationship>(StringComparer.Ordinal);
        foreach (EffectDagRelationship relationship in source.Relationships)
        {
            known[relationship.Id] = relationship;
        }

        bool changed = false;
        var output = new StringBuilder(source.Xml.Length + 16);
        using (var text = new StringReader(source.Xml))
        using (var reader = XmlReader.Create(text, s_rawSettings))
        using (var copy = XmlWriter.Create(output, s_rawWriterSettings))
        {
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        changed |= CopyElement(reader, copy, known, host);
                        break;
                    case XmlNodeType.EndElement:
                        copy.WriteFullEndElement();
                        break;
                    case XmlNodeType.Text:
                        copy.WriteString(reader.Value);
                        break;
                    case XmlNodeType.CDATA:
                        copy.WriteCData(reader.Value);
                        break;
                    case XmlNodeType.Whitespace:
                    case XmlNodeType.SignificantWhitespace:
                        copy.WriteWhitespace(reader.Value);
                        break;
                    case XmlNodeType.Comment:
                        copy.WriteComment(reader.Value);
                        break;
                    case XmlNodeType.ProcessingInstruction:
                        copy.WriteProcessingInstruction(reader.Name, reader.Value);
                        break;
                    default:
                        break;
                }
            }
        }

        return changed ? output.ToString() : source.Xml;
    }

    // Copies a start tag with its attributes, the namespace declarations as written; returns whether a relationship identifier changed.
    private static bool CopyElement(XmlReader reader, XmlWriter copy, Dictionary<string, EffectDagRelationship> known, IBlipWriteHost host)
    {
        bool changed = false;
        bool isEmpty = reader.IsEmptyElement;
        string element = reader.LocalName;
        copy.WriteStartElement(reader.Prefix, element, reader.NamespaceURI);
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                string? value = reader.Value;
                if (IsRelationship(reader) && known.TryGetValue(value, out EffectDagRelationship relationship))
                {
                    string? id = GetNewId(relationship, element, host);
                    changed |= !string.Equals(id, value, StringComparison.Ordinal);
                    value = id;
                }

                if (value is not null)
                {
                    copy.WriteAttributeString(reader.Prefix, reader.LocalName, reader.NamespaceURI, value);
                }
            }
            while (reader.MoveToNextAttribute());

            _ = reader.MoveToElement();
        }

        if (isEmpty)
        {
            copy.WriteEndElement();
        }

        return changed;
    }

    private static string? GetNewId(EffectDagRelationship relationship, string element, IBlipWriteHost host)
    {
        if (relationship.Image is { } image)
        {
            BlipImageRole role = element switch
            {
                "svgBlip" => BlipImageRole.Svg,
                "imgLayer" => BlipImageRole.ImageLayer,
                _ => BlipImageRole.Image,
            };
            return host.AddImageRelationship(image, role);
        }

        return relationship.Link is { } link ? host.AddLinkRelationship(link) : host.KeepUnresolvedRelationship(relationship.Id);
    }

    // An attribute in the namespace of relationships. The part reader gives the Transitional name for a Strict one.
    private static bool IsRelationship(XmlReader reader)
    {
        return string.Equals(reader.NamespaceURI, PptxNames.Relationships, StringComparison.Ordinal);
    }

    private static bool IsMce(string namespaceUri)
    {
        return string.Equals(namespaceUri, MceUri, StringComparison.Ordinal);
    }

    // ---- the tree ---------------------------------------------------------------------------------------------------------------------------

    // CT_EffectContainer: type (ST_EffectContainerType, sib), name; the EG_Effect children. The recursion is bounded by the scan of the text, which counted the containers.
    private static EffectContainer ReadContainer(PptxReadContext context, PptxPartReader reader, PptxValueReader values, TreeHost host, bool withChildren)
    {
        EffectContainerType type = EffectContainerType.Sibling;
        switch (reader.GetAttribute("type"))
        {
            case null or "sib":
                break;
            case "tree":
                type = EffectContainerType.Tree;
                break;
            default:
                FillReader.ReportUnknownToken(context, reader, "type");
                break;
        }

        string? name = reader.GetAttribute("name");
        if (!withChildren || reader.IsEmptyElement)
        {
            return new EffectContainer(type, name);
        }

        var children = new List<DagEffect>();
        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            int childDepth = reader.Depth;
            if (ReadEffect(context, reader, values, host) is { } child)
            {
                children.Add(child);
            }
            else
            {
                host.IsComplete = false;
            }

            TextReadSupport.FinishChild(reader, childDepth);
        }

        return new EffectContainer(type, name, children);
    }

    // One child of a container; null for an element that is not in EG_Effect.
    private static DagEffect? ReadEffect(PptxReadContext context, PptxPartReader reader, PptxValueReader values, TreeHost host)
    {
        if (!TextReadSupport.IsDrawingMl(reader))
        {
            return null;
        }

        if (EffectListReader.IsListEffect(reader))
        {
            return new DagListEffect(EffectListReader.ReadListEffect(context, reader, host));
        }

        if (BlipEffectMapping.IsEffect(reader))
        {
            return new DagImageEffect(BlipEffectMapping.Read(context, reader, values, host, out _));
        }

        switch (reader.LocalName)
        {
            case ContainerName:
                return new DagContainer(ReadContainer(context, reader, values, host, withChildren: true));
            case EffectReferenceName:
                return new DagEffectReference(values.TryReadString("ref", out string? reference, required: true) ? reference : null);
            case AlphaOutsetName:
                return new DagAlphaOutset(ReadCoordinate(values, "rad"));
            case BlendName:
                return ReadBlend(context, reader, values, host);
            case FillName:
                return ReadFill(context, reader, host);
            case RelativeOffsetName:
                return new DagRelativeOffset(ReadPercentage(values, "tx", Ratio.Zero), ReadPercentage(values, "ty", Ratio.Zero));
            case TransformName:
                return new DagTransform(
                    ReadPercentage(values, "sx", Ratio.One),
                    ReadPercentage(values, "sy", Ratio.One),
                    ReadAngle(values, "kx"),
                    ReadAngle(values, "ky"),
                    ReadCoordinate(values, "tx"),
                    ReadCoordinate(values, "ty"));
            default:
                return null;
        }
    }

    // CT_BlendEffect: blend (ST_BlendMode, required); a:cont (required).
    private static DagBlend ReadBlend(PptxReadContext context, PptxPartReader reader, PptxValueReader values, TreeHost host)
    {
        DiagnosticLocation location = reader.CurrentLocation();
        BlendMode mode = BlendMode.Over;
        if (values.TryReadString("blend", out string? token, required: true) && !EffectListReader.TryParseBlendMode(token, out mode))
        {
            FillReader.ReportUnknownToken(context, reader, "blend");
        }

        EffectContainer? container = null;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                int childDepth = reader.Depth;
                if (container is null && TextReadSupport.IsDrawingMl(reader, ContainerName))
                {
                    container = ReadContainer(context, reader, values, host, withChildren: true);
                }

                TextReadSupport.FinishChild(reader, childDepth);
            }
        }

        if (container is null)
        {
            context.Scope.Diagnostics.Report(s_missingValue, location, default, "blend:cont");
        }

        return new DagBlend(mode, container ?? new EffectContainer());
    }

    // CT_FillEffect: the fill choice (required).
    private static DagFill ReadFill(PptxReadContext context, PptxPartReader reader, TreeHost host)
    {
        DiagnosticLocation location = reader.CurrentLocation();
        bool hasFill = false;
        Fill? fill = null;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                int childDepth = reader.Depth;
                if (!hasFill && FillReader.IsFillChoice(reader))
                {
                    hasFill = true;
                    fill = FillReader.Read(context, reader, host).Fill;
                }

                TextReadSupport.FinishChild(reader, childDepth);
            }
        }

        if (!hasFill)
        {
            context.Scope.Diagnostics.Report(s_missingValue, location, default, "fill:fill");
        }

        // An a:solidFill without a color has no fill record (FillReader reports PS0410).
        return new DagFill(fill ?? Fill.None);
    }

    private static Length ReadCoordinate(PptxValueReader values, string attribute)
    {
        return values.TryReadCoordinate(attribute, CoordinateType.Coordinate, out Length value) ? value : Length.Zero;
    }

    private static Ratio ReadPercentage(PptxValueReader values, string attribute, Ratio defaultValue)
    {
        return values.TryReadPercentage(attribute, PercentageType.Percentage, out Ratio value) ? value : defaultValue;
    }

    private static Angle ReadAngle(PptxValueReader values, string attribute)
    {
        return values.TryReadAngle(attribute, AngleType.FixedAngle, out Angle value) ? value : Angle.Zero;
    }

    // The part that holds the element, handed down through the fill and blip readers while a tree is read from its text. A container that these readers meet is inside that text,
    // so it needs no text of its own, and an element that the tree leaves out is noted here.
    private sealed class TreeHost : IBlipReadHost
    {
        private readonly IBlipReadHost _part;

        public TreeHost(IBlipReadHost part)
        {
            _part = part;
        }

        public bool IsComplete { get; set; } = true;

        public Relationship? GetRelationship(string id)
        {
            return _part.GetRelationship(id);
        }

        public bool TryGetImage(Relationship relationship, out ImageReference image)
        {
            return _part.TryGetImage(relationship, out image);
        }
    }

    // One pass over the text of a graph or container, before anything recursive reads it: its nesting, its size, the relationship identifiers and the prefixes that only
    // markup-compatibility values use.
    private sealed class SourceScan
    {
        public SourceScan(string xml)
        {
            using var text = new StringReader(xml);
            using var reader = XmlReader.Create(text, s_rawSettings);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int open = 0;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement)
                {
                    open -= IsContainer(reader) ? 1 : 0;
                    continue;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                Elements++;
                if (IsContainer(reader))
                {
                    Depth = Math.Max(Depth, open + 1);
                    open += reader.IsEmptyElement ? 0 : 1;
                }

                ScanAttributes(reader, seen);
            }
        }

        public int Depth { get; private set; }

        public int Elements { get; private set; }

        public List<string> RelationshipIds { get; } = [];

        public HashSet<string> ValuePrefixes { get; } = new(StringComparer.Ordinal);

        private static bool IsContainer(XmlReader reader)
        {
            return reader.LocalName is ContainerName or EffectDagName && string.Equals(reader.NamespaceURI, PptxNames.DrawingMl, StringComparison.Ordinal);
        }

        private void ScanAttributes(XmlReader reader, HashSet<string> seen)
        {
            // mc:Choice@Requires is an attribute without a namespace; the others are in the namespace of markup compatibility.
            bool isMce = IsMce(reader.NamespaceURI);
            if (!reader.MoveToFirstAttribute())
            {
                return;
            }

            do
            {
                if (IsRelationship(reader))
                {
                    if (seen.Add(reader.Value))
                    {
                        RelationshipIds.Add(reader.Value);
                    }
                }
                else if (IsMce(reader.NamespaceURI) || (isMce && reader.NamespaceURI.Length == 0))
                {
                    foreach (string token in reader.Value.Split(s_whiteSpace, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int colon = token.IndexOf(':', StringComparison.Ordinal);
                        _ = ValuePrefixes.Add(colon < 0 ? token : token[..colon]);
                    }
                }
            }
            while (reader.MoveToNextAttribute());

            _ = reader.MoveToElement();
        }
    }
}
