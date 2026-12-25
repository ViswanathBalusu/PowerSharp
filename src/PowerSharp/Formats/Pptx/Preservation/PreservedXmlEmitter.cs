// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Preservation;

/// <summary>
/// Writes the <see cref="PreservedPayload"/>s of the model nodes of one PPTX part back at their anchors while the part is saved, with the namespace
/// declarations and the markup-compatibility values on the part's root that they need (spec 21 sections 5.7 and 6.8, FR-PPTX-061, FR-PPTX-105,
/// SR-PPTX-040, SR-PPTX-042, FR-PKG-280, FR-PKG-284, FR-ARC-020). It is the counterpart of <see cref="PreservedXmlRecorder"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Planning.</b> The root element of a part is written before its content, so the part writer first gives the emitter every payload it will
/// write (<see cref="Plan(ModelNode)"/> for each node of the part), and then starts the root through <see cref="StartRoot"/> instead of
/// <see cref="PptxXmlWriter.StartRoot(string, NamespaceOrder, PptxAttributeOrder?)"/>, after it has registered its own namespaces. A payload that was
/// not planned cannot be written, and nothing can be planned once the root is written.
/// </para>
/// <para>
/// <b>Declarations on the root (SR-PPTX-040, FR-PPTX-061).</b> <see cref="StartRoot"/> registers with the part's <see cref="NamespaceOrder"/> the
/// prefixes of the names that the payloads use and the declarations that they need from outside their text (<see cref="PreservedPayload.Namespaces"/>),
/// in the order of planning, so that they follow the part's own prefixes in first-seen order (spec 21 section 6.8). A declaration from outside is
/// needed for a prefix that a markup-compatibility value of the text or of an attribute payload names, for the prefix of an attribute payload, and for
/// a prefix of a token of the context that goes on the root; the others, which the context alone listed, are left out. A prefix that the root binds
/// to another namespace stays where the payload needs it: the payload's text declares the prefixes of its names itself; a declaration that an
/// element payload needs from outside is added to the start tag of its root element, which is then the one change made to its text; and an
/// attribute payload is written with the prefix followed by the first free number (<c>u</c> becomes <c>u1</c>, also in the tokens of a
/// markup-compatibility value), declared on the element that carries it, so that no prefix of the known content changes its meaning there. The
/// default namespace is never declared on the root for a payload.
/// </para>
/// <para>
/// <b>Markup compatibility on the root (FR-PPTX-105, SR-PPTX-040, FR-PKG-280).</b> <c>mc:Ignorable</c> lists exactly the prefixes of the namespaces
/// that were ignorable where a payload was read (<see cref="PreservedMceContext.Ignorable"/>) and that the payload uses, together with those the part
/// writer gives to <see cref="UseIgnorable"/> for its own content; <c>mc:ProcessContent</c>, <c>mc:PreserveElements</c> and
/// <c>mc:PreserveAttributes</c> carry the tokens of the payloads' contexts whose namespaces the payloads use (FR-PKG-241). The values are written by
/// the part's <see cref="MceWriter"/> (<see cref="Mce"/>): tokens in the order of the part as read, when the read context is given, and new ones
/// alphabetically; a prefix that the root binds to another namespace is renamed there (<c>v</c> becomes <c>v1</c>), which names the same namespace.
/// </para>
/// <para>
/// <b><c>mc:MustUnderstand</c> and <c>mc:ProcessContent</c> (SR-PPTX-042, FR-PKG-284).</b> <c>mc:MustUnderstand</c> is never written on the root for
/// preserved content. An element payload carries its own in its text; that of a known element is an <see cref="PreservedKind.Attribute"/> payload at
/// its <see cref="PreservedAnchor.Attributes"/> anchor (the recorder keeps it there), which <see cref="WriteAttributes(XmlWriter, ModelNode)"/> writes back on that
/// element. <c>mc:ProcessContent</c> stays in the text that has it; the one in scope of a payload's content goes on the root, because the reader does
/// not tell which known element carried it. The start tag of a <c>mc:ProcessContent</c> wrapper
/// (<see cref="PreservedKind.ProcessContentWrapper"/>) is not written: its end is not recorded, and its children, which the processed view lifted out,
/// are written by their mappers where they now stand, as a consumer that ignores the wrapper reads them.
/// </para>
/// <para>
/// <b>Payloads.</b> An element, an extension and an <c>mc:AlternateContent</c> block are written as their text, unchanged, so the output holds the text
/// that the reader captured byte for byte (spec 21 open question 11); an attribute is written as an attribute of the element whose start tag is
/// open, with its prefix and its value escaped by the writer. Payloads that share an anchor keep their order (spec 01 section 6.4), and the payloads
/// of a gap between two known children come as <see cref="PreservedContent.GetInGap"/> gives them. Payloads of another format than
/// <see cref="PreservedFormat.Ooxml"/> are not written (FR-ARC-021).
/// </para>
/// <para>
/// <b><c>mc:AlternateContent</c> blocks.</b> The mappers read the selected branch of a block into the model, so writing the block and what the mappers write would put the content in the
/// part twice. Through the writer of a <see cref="PptxXmlWriter"/>, a block is written in place of the content that follows it when that is still the content of its branch, and is
/// left out or regenerated around the content, with PS2112, when it is not (<see cref="BranchTrackingXmlWriter"/>, spec 21 section 6.3). <see cref="WriteRecorded"/> writes a block as its text for a
/// writer that leaves the content of the branch out itself. Any other writer gets every block as its text.
/// </para>
/// <para>
/// <b>Duplicate attributes.</b> Two payloads can name the same attribute, when the reader takes several elements for one node, and a payload can name one that the mapper
/// writes. An element has an attribute once: the first one written is kept, as the first of duplicate relationships is (spec 21 section 6.10, PS2106), and the others are left out. The same holds for
/// the declarations that the payloads need.
/// </para>
/// <para>
/// <b>Attributes below the element of the node.</b> An attribute whose <see cref="PreservedPlacement"/> leads below the open element waits in the <see cref="BranchTrackingXmlWriter"/> for the
/// element that carried it. When the model no longer writes that element, the attribute goes with it.
/// </para>
/// <para>One emitter serves one part and one thread. It neither starts a process nor uses the network.</para>
/// </remarks>
internal sealed class PreservedXmlEmitter
{
    private const string MceUri = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string MceConventionalPrefix = "mc";
    private const string XmlPrefix = "xml";
    private const string XmlnsPrefix = "xmlns";
    private const string XmlnsUri = "http://www.w3.org/2000/xmlns/";

    private static readonly char[] s_whiteSpace = [' ', '\t', '\r', '\n'];

    // The text of a payload came from an XML reader and has no document type declaration; it is read again only to look at its names.
    private static readonly XmlReaderSettings s_textSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CheckCharacters = false,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
    };

    private readonly Dictionary<PreservedPayload, PlannedPayload> _planned = new(ReferenceEqualityComparer.Instance);
    private readonly List<PlannedPayload> _order = [];
    private readonly Dictionary<(string Prefix, string NamespaceUri), string> _renamed = [];
    private readonly HashSet<string> _renamedPrefixes = new(StringComparer.Ordinal);
    private readonly DiagnosticsReporter _diagnostics;
    private readonly string? _partName;
    private bool _needsMce;
    private readonly Func<string, string?>? _pageMap;
    private bool _rootWritten;

    /// <summary>Gets or sets what gives the text that the part has for a field (FR-TXT-168), or <see langword="null"/> to write the cached text of the model.</summary>
    public Func<TextField, string>? FieldText { get; set; }

    /// <summary>Gets or sets a value indicating whether equations are written as linear text, for the fallback of a shape with math (spec 19 SR-MTH-007).</summary>
    public bool IsLinearMath { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether what is written is only compared (<see cref="CanonicalNodeWriter"/>). An equation that is still what was read then has the hash of its text in place of the text, which is long:
    /// every edit of the equation ends the use of the text, and the undo of the edit brings the same text back.
    /// </summary>
    public bool IsCanonical { get; set; }

    /// <summary>Initializes an emitter for one part.</summary>
    /// <param name="scope">The operation, which gives the diagnostics of the markup-compatibility writer.</param>
    /// <param name="readContext">
    /// The markup-compatibility values of the part as it was read (<see cref="MceXmlReader.PartContext"/>), which give the order of the tokens on the root,
    /// or <see langword="null"/> to write them alphabetically.
    /// </param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    public PreservedXmlEmitter(OperationScope scope, McePartContext? readContext = null, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        Mce = new MceWriter(scope, readContext, partName);
        _diagnostics = scope.Diagnostics;
        _partName = partName;
    }

    /// <summary>
    /// Gets the markup-compatibility writer of the part, which the part writer uses for alternate-content blocks of its own. Content of its own in an
    /// ignorable namespace goes through <see cref="UseIgnorable"/>, and a block of its own through <see cref="RequireMceNamespace"/>, so that <c>mc</c>
    /// takes its place in the fixed order of the declarations.
    /// </summary>
    public MceWriter Mce { get; }

    /// <summary>Gets the number of payloads planned.</summary>
    public int PlannedCount => _order.Count;

    /// <summary>
    /// Gets or sets a value indicating whether the payloads that are written belong among the children that follow rather than where the writer is: for a mapper that knows no place for them,
    /// because another mapper writes those children. The blocks and ignored elements then wait for their position in the open element (<see cref="BranchTrackingXmlWriter"/>).
    /// </summary>
    public bool IsAhead { get; set; }

    /// <summary>
    /// Gets or sets what gives the relationship of the part that is written for one that a payload names, while the payloads of content from another part are written, or <see langword="null"/> to write the
    /// identifiers as they are. The function returns <see langword="null"/> to keep an identifier.
    /// </summary>
    public Func<string, string?>? MapRelationship { get; set; }

    /// <summary>Gets or initializes <see cref="MapRelationship"/> for the content of the page itself, between the shapes, when the page is a copy.</summary>
    public Func<string, string?>? PageMapRelationship
    {
        get => _pageMap;
        init
        {
            _pageMap = value;
            MapRelationship = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the namespaces of kept elements are declared on the elements rather than on the root. The root is written before the writer knows whether the content of a block was
    /// edited, so it would keep the declarations of a block that is left out until the next save. The attributes and the markup-compatibility values of the root have theirs on the root.
    /// </summary>
    public bool DeclaresOnElements { get; set; }

    /// <summary>Gets a value indicating whether the root has been written; nothing can be planned after that.</summary>
    public bool IsRootWritten => _rootWritten;

    /// <summary>Plans every payload of a node that the emitter writes; see <see cref="Plan(PreservedPayload)"/>.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The number of payloads of the node that will be written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The text of a payload is not well-formed XML.</exception>
    /// <exception cref="InvalidOperationException">The root has been written.</exception>
    public int Plan(ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        ThrowIfRootWritten();
        int count = 0;
        foreach (PreservedPayload payload in node.Preserved)
        {
            if (Plan(payload))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Plans a payload: reads the names its text uses and keeps the declarations and the markup-compatibility values it needs for the root. Planning
    /// the same instance again does nothing.
    /// </summary>
    /// <param name="payload">The payload.</param>
    /// <returns>
    /// <see langword="true"/> when the emitter writes the payload; <see langword="false"/> for a payload that it does not write: one of another format
    /// than OOXML, or the start tag of a <c>mc:ProcessContent</c> wrapper.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The text of the payload is not well-formed XML.</exception>
    /// <exception cref="InvalidOperationException">The root has been written.</exception>
    public bool Plan(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ThrowIfRootWritten();
        if (!IsWritten(payload))
        {
            return false;
        }

        if (!_planned.ContainsKey(payload))
        {
            var plan = new PlannedPayload(payload);
            Inspect(plan);
            _planned.Add(payload, plan);
            _order.Add(plan);
        }

        return true;
    }

    /// <summary>Plans a payload with other text: what the model changed in content that is kept as XML. The holder of the payload writes the text in its place.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="replacement">The payload with the text to write (<see cref="PreservedPayload.WithText"/>).</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root has been written.</exception>
    public void Replace(PreservedPayload payload, PreservedPayload replacement)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(replacement);
        ThrowIfRootWritten();
        var plan = new PlannedPayload(replacement);
        Inspect(plan);
        if (_planned.TryGetValue(payload, out PlannedPayload? before))
        {
            _order[_order.IndexOf(before)] = plan;
        }
        else
        {
            _order.Add(plan);
        }

        _planned[payload] = plan;
    }

    /// <summary>Adds a prefix to the <c>mc:Ignorable</c> of the root for content that the part writer writes itself (FR-PKG-285, SR-PPTX-040).</summary>
    /// <param name="prefix">The prefix as the content uses it.</param>
    /// <param name="namespaceUri">The namespace it names.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="prefix"/> is not a prefix or <paramref name="namespaceUri"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">The root has been written.</exception>
    public void UseIgnorable(string prefix, string namespaceUri)
    {
        ThrowIfRootWritten();
        Mce.UseIgnorable(prefix, namespaceUri);
        _needsMce = true;
    }

    /// <summary>Asks for the <c>mc</c> declaration on the root for alternate-content blocks that the part writer writes itself (FR-PKG-280).</summary>
    /// <exception cref="InvalidOperationException">The root has been written.</exception>
    public void RequireMceNamespace()
    {
        ThrowIfRootWritten();
        Mce.RequireMceNamespace();
        _needsMce = true;
    }

    /// <summary>
    /// Starts the root element of the part with the declarations and the markup-compatibility attributes that the planned payloads and the part
    /// writer need (SR-PPTX-040, FR-PKG-280); see the remarks of the class.
    /// </summary>
    /// <param name="writer">The writer of the part, whose root has not been started.</param>
    /// <param name="localName">The local name of the root element.</param>
    /// <param name="namespaces">The namespaces of the part, with those the part writer uses registered; the emitter adds those of the payloads.</param>
    /// <param name="attributes">The schema order of the root's attributes, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="localName"/> or <paramref name="namespaces"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root has been written, by this emitter or by <paramref name="writer"/>.</exception>
    public void StartRoot(PptxXmlWriter writer, string localName, NamespaceOrder namespaces, PptxAttributeOrder? attributes = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(localName);
        ArgumentNullException.ThrowIfNull(namespaces);
        ThrowIfRootWritten();

        // The prefix of markup compatibility is bound first, so that a payload that binds it to another namespace (an unknown element in a damaged part may) is declared where it
        // is used and cannot take the prefix from the markup-compatibility attributes of the root (MceWriter.WriteRootDeclarations).
        foreach (PlannedPayload plan in _order)
        {
            if (UseMceValues(plan))
            {
                _needsMce = true;
            }
        }

        if (_needsMce)
        {
            _ = namespaces.UseKnown(MceConventionalPrefix);
        }

        foreach (PlannedPayload plan in _order)
        {
            // What the payload needs from outside its text: on the root, or on the payload when the root binds the prefix to another namespace. A
            // declaration that only a token of the context needs, when the token is not written, is left out (FR-PPTX-061).
            foreach (PreservedNamespace declaration in plan.Payload.Namespaces)
            {
                if (!plan.Needs(declaration.Prefix))
                {
                    continue;
                }

                bool isOnElement = DeclaresOnElements && plan.Payload.Kind != PreservedKind.Attribute;
                if (isOnElement || declaration.Prefix.Length == 0 || declaration.NamespaceUri.Length == 0 || !namespaces.Use(declaration.Prefix, declaration.NamespaceUri))
                {
                    plan.AddLocal(declaration, plan.Payload.Kind == PreservedKind.Attribute ? Rename(declaration, namespaces) : declaration.Prefix);
                }
            }

            // The prefixes of the names in its text, which the text declares as well (SR-PPTX-040).
            foreach (PreservedNamespace name in DeclaresOnElements && plan.Payload.Kind != PreservedKind.Attribute ? [] : plan.Names)
            {
                _ = namespaces.Use(name.Prefix, name.NamespaceUri);
            }
        }

        if (_needsMce)
        {
            _ = namespaces.UseKnown(MceConventionalPrefix);
        }

        writer.StartRoot(localName, namespaces, Mce, attributes);
        _rootWritten = true;
    }

    /// <summary>
    /// Writes the payloads at the <see cref="PreservedAnchor.Attributes"/> anchor of a node into the start tag of its element, which must be the open
    /// one, in their order (FR-PPTX-101, SR-PPTX-042); a declaration one of them needs and the root does not make is written on the element first.
    /// </summary>
    /// <param name="writer">The writer, in the start tag of the node's element, after the attributes that the mapper writes.</param>
    /// <param name="node">The node.</param>
    /// <returns>The number of attributes written; an attribute that the element already has is left out.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root has not been written by this emitter, or a payload was not planned.</exception>
    public int WriteAttributes(XmlWriter writer, ModelNode node)
    {
        return WriteAttributes(writer, node, include: null);
    }

    /// <summary>
    /// Writes the payloads at the <see cref="PreservedAnchor.Attributes"/> anchor of a node that <paramref name="include"/> selects, as
    /// <see cref="WriteAttributes(XmlWriter, ModelNode)"/> does: for a node that stands for two elements of its part, such as a page and its
    /// <c>p:cSld</c>, whose mapper knows which attributes came from which element.
    /// </summary>
    /// <param name="writer">The writer, in the start tag of the element, after the attributes that the mapper writes.</param>
    /// <param name="node">The node.</param>
    /// <param name="include">Selects the payloads to write, or <see langword="null"/> for all of them.</param>
    /// <returns>The number of attributes written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root has not been written by this emitter, or a payload was not planned.</exception>
    public int WriteAttributes(XmlWriter writer, ModelNode node, Func<PreservedPayload, bool>? include)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(node);
        ThrowIfRootNotWritten();
        IReadOnlyList<PreservedPayload> payloads = node.Preserved.GetOfKind(PreservedAnchorKind.Attributes);
        var plans = new List<PlannedPayload>(payloads.Count);
        foreach (PreservedPayload payload in payloads)
        {
            if (IsWritten(payload) && (include is null || include(payload)))
            {
                PlannedPayload plan = GetPlan(payload);
                if (!TryPlace(writer, plan))
                {
                    plans.Add(plan);
                }
            }
        }

        RemoveDuplicates(writer, plans);
        WriteLocalDeclarations(writer, plans);
        foreach (PlannedPayload plan in plans)
        {
            WriteAttribute(writer, plan);
        }

        return plans.Count;
    }

    /// <summary>
    /// Writes the payloads of the gap in front of the known child at <paramref name="gap"/> of a node, those at <c>AfterChild(gap - 1)</c> and then
    /// those at <c>BeforeChild(gap)</c> (FR-PPTX-100); a gap equal to the number of known children is behind the last one.
    /// </summary>
    /// <param name="writer">The writer, in the content of the node's element.</param>
    /// <param name="node">The node.</param>
    /// <param name="gap">The gap, from 0 to the number of known children.</param>
    /// <returns>The number of payloads written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="gap"/> is negative.</exception>
    /// <exception cref="InvalidOperationException">The root has not been written by this emitter, or a payload was not planned.</exception>
    public int WriteGap(XmlWriter writer, ModelNode node, int gap)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentOutOfRangeException.ThrowIfNegative(gap);
        ThrowIfRootNotWritten();
        return WriteElements(writer, node.Preserved.GetInGap(gap));
    }

    /// <summary>
    /// Writes the payloads of the gap in front of the known child at <paramref name="gap"/> and of every gap behind it, for a node whose collection has fewer children than when its payloads were read.
    /// </summary>
    /// <param name="writer">The writer, in the content of the node's element, behind its last known child.</param>
    /// <param name="node">The node.</param>
    /// <param name="gap">The first gap.</param>
    /// <returns>The number of payloads written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="gap"/> is negative.</exception>
    /// <exception cref="InvalidOperationException">The root has not been written by this emitter, or a payload was not planned.</exception>
    public int WriteGapsFrom(XmlWriter writer, ModelNode node, int gap)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentOutOfRangeException.ThrowIfNegative(gap);
        ThrowIfRootNotWritten();
        var rest = new List<(int Gap, PreservedPayload Payload)>();
        foreach (PreservedPayload payload in node.Preserved)
        {
            int own = payload.Anchor.Kind == PreservedAnchorKind.AfterChild ? payload.Anchor.ChildIndex + 1 : payload.Anchor.ChildIndex;
            if (payload.Anchor.IsChildRelative && own >= gap)
            {
                rest.Add((own, payload));
            }
        }

        // The sort is stable, so the payloads of a gap keep their order.
        return WriteElements(writer, [.. System.Linq.Enumerable.Select(System.Linq.Enumerable.OrderBy(rest, static item => item.Gap), static item => item.Payload)]);
    }

    /// <summary>
    /// Writes the extensions that a node keeps at <see cref="PreservedAnchor.ExtensionList"/>, in their order, into the open <c>extLst</c> of its element
    /// (FR-PPTX-102, FR-PPTX-104).
    /// </summary>
    /// <param name="writer">The writer, in the content of the <c>extLst</c> element.</param>
    /// <param name="node">The node.</param>
    /// <returns>The number of extensions written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root has not been written by this emitter, or a payload was not planned.</exception>
    public int WriteExtensions(XmlWriter writer, ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(node);
        ThrowIfRootNotWritten();
        return WriteElements(writer, node.Preserved.GetOfKind(PreservedAnchorKind.ExtensionList));
    }

    /// <summary>Writes the payloads that a node keeps at <see cref="PreservedAnchor.PartLevel"/>, in their order, where the part writer puts them.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="node">The node.</param>
    /// <returns>The number of payloads written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root has not been written by this emitter, or a payload was not planned.</exception>
    public int WritePartLevel(XmlWriter writer, ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(node);
        ThrowIfRootNotWritten();
        return WriteElements(writer, node.Preserved.GetOfKind(PreservedAnchorKind.PartLevel));
    }

    /// <summary>
    /// Writes one planned payload where the writer is: an attribute into the open start tag, any other payload as its text. For a handler that places
    /// payloads itself, such as the extension list handler, which interleaves preserved extensions with those of their owners.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="payload">The payload.</param>
    /// <returns>
    /// <see langword="true"/> when the payload was written; <see langword="false"/> for one that the emitter does not write (see <see cref="Plan(PreservedPayload)"/>) and for an
    /// attribute that the element already has.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root has not been written by this emitter, or the payload was not planned.</exception>
    public bool WritePayload(XmlWriter writer, PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(payload);
        ThrowIfRootNotWritten();
        if (!IsWritten(payload))
        {
            return false;
        }

        PlannedPayload plan = GetPlan(payload);
        if (payload.Kind == PreservedKind.Attribute)
        {
            return TryPlace(writer, plan) || WriteOneAttribute(writer, plan);
        }
        else
        {
            WriteText(writer, plan, inPlace: true);
        }

        return true;
    }

    /// <summary>
    /// Writes a planned <c>mc:AlternateContent</c> block as its text, for a writer that leaves out the content that it read from the block (spec 21 section 6.3 write step 4).
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> when the payload was written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root has not been written by this emitter, or the payload was not planned.</exception>
    public bool WriteRecorded(XmlWriter writer, PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(payload);
        ThrowIfRootNotWritten();
        if (!IsWritten(payload) || payload.Kind == PreservedKind.Attribute)
        {
            return false;
        }

        WriteText(writer, GetPlan(payload), inPlace: false);
        return true;
    }

    /// <summary>
    /// Writes one planned payload through the writer of the part, as <see cref="WritePayload(XmlWriter, PreservedPayload)"/> does; its shape is that of
    /// <see cref="PptxPreservedPayloadWriter"/>, so that <see cref="ExtensionListHandler.Write"/> writes the preserved extensions of a list through it.
    /// A payload that the emitter does not write is skipped.
    /// </summary>
    /// <param name="writer">The writer of the part.</param>
    /// <param name="payload">The payload.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root has not been written by this emitter, or the payload was not planned.</exception>
    public void WritePreserved(PptxXmlWriter writer, PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _ = WritePayload(writer.Writer, payload);
    }

    // The payloads that the emitter writes: XML of the OOXML format, except the start tags of mc:ProcessContent wrappers (see the remarks).
    private static bool IsWritten(PreservedPayload payload)
    {
        return payload.Format == PreservedFormat.Ooxml && payload.Text is not null && payload.Kind != PreservedKind.ProcessContentWrapper;
    }

    private int WriteElements(XmlWriter writer, IReadOnlyList<PreservedPayload> payloads)
    {
        int count = 0;
        foreach (PreservedPayload payload in payloads)
        {
            if (IsWritten(payload) && payload.Kind != PreservedKind.Attribute)
            {
                WriteText(writer, GetPlan(payload), inPlace: true);
                count++;
            }
        }

        return count;
    }

    // Writes the text of an element, an extension or a block. A block whose branch the mappers read goes to the tracking writer with what it needs to compare and to regenerate it; it, and
    // an element that markup compatibility left out, can belong deeper than the writer is, which their placement tells.
    private void WriteText(XmlWriter writer, PlannedPayload plan, bool inPlace)
    {
        if (writer is not BranchTrackingXmlWriter tracking)
        {
            writer.WriteRaw(plan.Text);
            return;
        }

        PreservedMceContext? context = plan.Payload.Mce;
        bool isBlock = plan.Payload.Kind == PreservedKind.AlternateContent && context?.SelectedChoice is not null;
        bool hasBranch = isBlock && context!.SelectedChoice != PreservedMceContext.NoChoice;
        if (hasBranch && inPlace)
        {
            tracking.WriteBlock(plan.Block ??= CreateBlock(plan), context!.Placement, IsAhead);
        }
        else if (hasBranch)
        {
            tracking.WriteElement(plan.Text, tracking.IsCounting || IsAhead ? (plan.Block ??= CreateBlock(plan)).ElementCount : 1, IsAhead ? context!.Placement : null, IsAhead);
        }
        else
        {
            bool isHidden = isBlock || context?.Placement is { IsIgnored: true };
            tracking.WriteElement(plan.Text, isHidden ? 0 : 1, isHidden ? context?.Placement : null, IsAhead);
        }
    }

    private InPlaceBlock CreateBlock(PlannedPayload plan)
    {
        int selected = plan.Payload.Mce!.SelectedChoice!.Value;
        return new InPlaceBlock(
            plan.Text,
            CreateParserContext(plan.Payload),
            selected,
            (writer, content) => Mce.WriteEditedAlternateContent(
                writer,
                new AlternateContentRecord(plan.Text, selected, []),
                AlternateContentWritePolicy.Drop,
                output => output.WriteRaw(content)),
            () => _diagnostics.Report(
                DiagnosticDescriptors.AlternateContentFallbackDropped,
                new DiagnosticLocation(PartName: _partName),
                deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"PS2112:payload:{_order.IndexOf(plan.Origin)}")));
    }

    // Hands an attribute that belongs to an element below the open one to the writer, which puts it there.
    private static bool TryPlace(XmlWriter writer, PlannedPayload plan)
    {
        return plan.Payload.Mce?.Placement is { } placement
            && writer is BranchTrackingXmlWriter tracking
            && tracking.PlaceAttribute(placement, output => _ = WriteOneAttribute(output, plan));
    }

    private static bool WriteOneAttribute(XmlWriter writer, PlannedPayload plan)
    {
        List<PlannedPayload> plans = [plan];
        RemoveDuplicates(writer, plans);
        if (plans.Count == 0)
        {
            return false;
        }

        WriteLocalDeclarations(writer, plans);
        WriteAttribute(writer, plan);
        return true;
    }

    // Leaves out the attributes that the open element or an attribute in front of them in the list has already. Attributes of one name differ in their prefix at most, which is
    // not part of the name.
    private static void RemoveDuplicates(XmlWriter writer, List<PlannedPayload> plans)
    {
        var tracking = writer as BranchTrackingXmlWriter;
        var names = new HashSet<(string NamespaceUri, string LocalName)>();
        _ = plans.RemoveAll(plan =>
        {
            string namespaceUri = plan.Payload.NamespaceUri ?? string.Empty;
            return tracking?.HasAttribute(namespaceUri, plan.Payload.LocalName) == true || !names.Add((namespaceUri, plan.Payload.LocalName));
        });
    }

    // Declares on the open element, once each, what attribute payloads need and the root does not declare. The default namespace is not declared
    // for an attribute, which is in no namespace without a prefix.
    private static void WriteLocalDeclarations(XmlWriter writer, List<PlannedPayload> plans)
    {
        HashSet<string>? declared = null;
        foreach (PlannedPayload plan in plans)
        {
            foreach (PreservedNamespace declaration in plan.Locals)
            {
                if (declaration.Prefix.Length != 0
                    && (writer as BranchTrackingXmlWriter)?.HasAttribute(XmlnsUri, declaration.Prefix) != true
                    && (declared ??= new HashSet<string>(StringComparer.Ordinal)).Add(declaration.Prefix))
                {
                    writer.WriteAttributeString(XmlnsPrefix, declaration.Prefix, XmlnsUri, declaration.NamespaceUri);
                }
            }
        }
    }

    // Writes an attribute payload under the prefix the plan gives it; a markup-compatibility attribute has the prefixes in its value renamed the same way.
    private static void WriteAttribute(XmlWriter writer, PlannedPayload plan)
    {
        PreservedPayload payload = plan.Payload;
        string value = payload.Text!;
        if (payload.NamespaceUri is null)
        {
            writer.WriteAttributeString(payload.LocalName, value);
            return;
        }

        if (string.Equals(payload.NamespaceUri, MceUri, StringComparison.Ordinal))
        {
            value = plan.RenameTokens(value, payload.LocalName is "Ignorable" or "MustUnderstand");
        }

        writer.WriteAttributeString(payload.Prefix is null ? null : plan.Rename(payload.Prefix), payload.LocalName, payload.NamespaceUri, value);
    }

    // A prefix for a declaration of an attribute payload that the root binds to another namespace: the prefix followed by the first number that the
    // root does not declare and no other renamed declaration takes, so that declaring it on a known element changes no prefix that known content uses.
    private string Rename(PreservedNamespace declaration, NamespaceOrder namespaces)
    {
        if (declaration.Prefix.Length == 0)
        {
            return string.Empty;
        }

        if (_renamed.TryGetValue((declaration.Prefix, declaration.NamespaceUri), out string? existing))
        {
            return existing;
        }

        for (int number = 1; ; number++)
        {
            string candidate = declaration.Prefix + number.ToString(CultureInfo.InvariantCulture);
            if (!namespaces.Contains(candidate) && _renamedPrefixes.Add(candidate))
            {
                _renamed.Add((declaration.Prefix, declaration.NamespaceUri), candidate);
                return candidate;
            }
        }
    }

    // Gives the markup-compatibility writer the tokens of the payload's context whose namespaces the payload uses; true when there was one.
    // mc:MustUnderstand is left out: it never goes on the root for preserved content (FR-PKG-284).
    private bool UseMceValues(PlannedPayload plan)
    {
        PreservedMceContext? context = plan.Payload.Mce;
        if (context is null)
        {
            return false;
        }

        bool used = false;
        foreach (string prefix in context.Ignorable)
        {
            if (plan.TryResolveUsed(prefix, out string namespaceUri))
            {
                Mce.UseIgnorable(prefix, namespaceUri);
                plan.Need(prefix);
                used = true;
            }
        }

        used |= UseNames(plan, context.ProcessContent, Mce.UseProcessContent);
        used |= UseNames(plan, context.PreserveElements, Mce.UsePreserveElements);
        used |= UseNames(plan, context.PreserveAttributes, Mce.UsePreserveAttributes);
        return used;
    }

    // The qualified names of a list whose prefix names a namespace the payload uses. A name without a prefix is left out: the namespace of an element
    // name without one is the default namespace, which the root does not declare for payloads, and an attribute name without one is in no namespace.
    private static bool UseNames(PlannedPayload plan, IReadOnlyList<string> names, Action<string, string> use)
    {
        bool used = false;
        foreach (string name in names)
        {
            int colon = name.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0 && plan.TryResolveUsed(name[..colon], out string namespaceUri))
            {
                use(name, namespaceUri);
                plan.Need(name[..colon]);
                used = true;
            }
        }

        return used;
    }

    // Reads the names that the payload uses and the prefixes that its markup-compatibility values name: those of an attribute payload itself, or those
    // of the elements, attributes and values of the text, with the declarations on the start tag of its root element.
    private static void Inspect(PlannedPayload plan)
    {
        PreservedPayload payload = plan.Payload;
        if (payload.Kind == PreservedKind.Attribute)
        {
            if (payload.NamespaceUri is not null)
            {
                plan.Use(payload.Prefix ?? string.Empty, payload.NamespaceUri);
                plan.Need(payload.Prefix ?? string.Empty);
                if (string.Equals(payload.NamespaceUri, MceUri, StringComparison.Ordinal))
                {
                    NeedValuePrefixes(plan, payload.Text!, payload.LocalName is "Ignorable" or "MustUnderstand");
                }
            }

            return;
        }

        if (TryInspectPlain(plan))
        {
            return;
        }

        try
        {
            using var reader = XmlReader.Create(new StringReader(payload.Text!), s_textSettings, CreateParserContext(payload));
            bool first = true;
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                plan.Use(reader.Prefix, reader.NamespaceURI);
                plan.Need(reader.Prefix);
                bool isChoice = string.Equals(reader.NamespaceURI, MceUri, StringComparison.Ordinal) && string.Equals(reader.LocalName, "Choice", StringComparison.Ordinal);
                if (reader.MoveToFirstAttribute())
                {
                    do
                    {
                        string namespaceUri = reader.NamespaceURI;
                        if (string.Equals(namespaceUri, XmlnsUri, StringComparison.Ordinal))
                        {
                            if (first)
                            {
                                plan.DeclaredInText(string.Equals(reader.Prefix, XmlnsPrefix, StringComparison.Ordinal) ? reader.LocalName : string.Empty);
                            }
                        }
                        else if (string.Equals(namespaceUri, MceUri, StringComparison.Ordinal))
                        {
                            plan.Use(reader.Prefix, namespaceUri);
                            NeedValuePrefixes(plan, reader.Value, reader.LocalName is "Ignorable" or "MustUnderstand");
                        }
                        else if (namespaceUri.Length != 0)
                        {
                            plan.Use(reader.Prefix, namespaceUri);
                            plan.Need(reader.Prefix);
                        }
                        else if (isChoice && string.Equals(reader.LocalName, "Requires", StringComparison.Ordinal))
                        {
                            NeedValuePrefixes(plan, reader.Value, prefixTokens: true);
                        }
                    }
                    while (reader.MoveToNextAttribute());
                    _ = reader.MoveToElement();
                }

                first = false;
            }

            if (first)
            {
                throw new ArgumentException("The preserved text has no element: " + payload, nameof(plan));
            }
        }
        catch (XmlException exception)
        {
            throw new ArgumentException("The preserved text is not well-formed XML (" + payload + "): " + exception.Message, nameof(plan), exception);
        }
    }

    // Most payloads are elements, attributes and characters whose names are found without a reader.
    private static bool TryInspectPlain(PlannedPayload plan)
    {
        var names = new List<PreservedNamespace>();
        var declared = new List<string>();
        var required = new List<string>();
        if (!RawXmlScan.TryGetNames(plan.Payload.Text!, plan.Payload.Namespaces, names, declared, required))
        {
            return false;
        }

        foreach (PreservedNamespace name in names)
        {
            plan.Use(name.Prefix, name.NamespaceUri);
            plan.Need(name.Prefix);
        }

        foreach (string prefix in required)
        {
            plan.Need(prefix);
        }

        foreach (string prefix in declared)
        {
            plan.DeclaredInText(prefix);
        }

        return true;
    }

    // A parser context in which the declarations that the payload needs from outside its text are in scope, so that a text that uses a prefix
    // declared on an ancestor where it was read can be inspected.
    private static XmlParserContext CreateParserContext(PreservedPayload payload)
    {
        var names = new NameTable();
        var manager = new XmlNamespaceManager(names);
        foreach (PreservedNamespace declaration in payload.Namespaces)
        {
            if (declaration.Prefix is not (XmlPrefix or XmlnsPrefix) && declaration.NamespaceUri.Length != 0)
            {
                manager.AddNamespace(declaration.Prefix, declaration.NamespaceUri);
            }
        }

        return new XmlParserContext(names, manager, null, XmlSpace.None);
    }

    // Marks the prefixes that a markup-compatibility value names as needed: its tokens, or the prefix part of its qualified names.
    private static void NeedValuePrefixes(PlannedPayload plan, string value, bool prefixTokens)
    {
        foreach (string token in value.Split(s_whiteSpace, StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = token.IndexOf(':', StringComparison.Ordinal);
            if (prefixTokens)
            {
                plan.Need(token);
            }
            else if (colon > 0)
            {
                plan.Need(token[..colon]);
            }
        }
    }

    private PlannedPayload GetPlan(PreservedPayload payload)
    {
        if (!_planned.TryGetValue(payload, out PlannedPayload? plan))
        {
            throw new InvalidOperationException("The payload " + payload + " was not planned before the root was written.");
        }

        return MapRelationship is { } map && RelationshipReferenceRewriter.Remap(plan.Payload, map) is var mapped && !ReferenceEquals(mapped, plan.Payload) ? plan.With(mapped) : plan;
    }

    private void ThrowIfRootWritten()
    {
        if (_rootWritten)
        {
            throw new InvalidOperationException("The root of the part has been written; payloads and markup-compatibility values can no longer be planned.");
        }
    }

    private void ThrowIfRootNotWritten()
    {
        if (!_rootWritten)
        {
            throw new InvalidOperationException("The root of the part has not been written through the emitter; call StartRoot first.");
        }
    }

    // A payload with the names its text uses, the declarations on its root element and those that the root could not make for it.
    private sealed class PlannedPayload
    {
        private static readonly PreservedNamespace[] s_none = [];

        private readonly HashSet<string> _used = new(StringComparer.Ordinal);
        private readonly HashSet<(string Prefix, string NamespaceUri)> _seenNames = [];
        private HashSet<string>? _declaredInText;
        private HashSet<string>? _needed;
        private List<PreservedNamespace>? _locals;
        private Dictionary<string, string>? _renames;
        private string? _text;

        public PlannedPayload(PreservedPayload payload)
        {
            Payload = payload;
            Origin = this;
        }

        // The same plan for a payload that differs in its relationship identifiers alone.
        public PlannedPayload With(PreservedPayload payload)
        {
            var plan = (PlannedPayload)MemberwiseClone();
            plan.Payload = payload;
            plan.Block = null;
            plan._text = null;
            return plan;
        }

        public PreservedPayload Payload { get; private set; }

        // The plan that was made before the root was written.
        public PlannedPayload Origin { get; private set; }

        // What the tracking writer needs of a block, made when the block is written first.
        public InPlaceBlock? Block { get; set; }

        // The prefixed names of the text in first-seen order, as (prefix, namespace).
        public List<PreservedNamespace> Names { get; } = [];

        // The declarations that the payload needs from outside its text and the root does not make.
        public IReadOnlyList<PreservedNamespace> Locals => (IReadOnlyList<PreservedNamespace>?)_locals ?? s_none;

        // The text to write: the payload's, with the declarations that the root does not make added to its root element's start tag.
        public string Text => _text ??= _locals is null || Payload.Kind == PreservedKind.Attribute ? Payload.Text! : AddDeclarations(Payload.Text!, _locals);

        public void Use(string prefix, string namespaceUri)
        {
            if (namespaceUri.Length == 0)
            {
                return;
            }

            _ = _used.Add(namespaceUri);
            if (prefix.Length != 0 && !string.Equals(prefix, XmlPrefix, StringComparison.Ordinal) && _seenNames.Add((prefix, namespaceUri)))
            {
                Names.Add(new PreservedNamespace(prefix, namespaceUri));
            }
        }

        // A prefix that a declaration of Payload.Namespaces is needed for: one that a value of the text or the payload itself names, or one of a
        // token of the context that is written on the root.
        public void Need(string prefix)
        {
            _ = (_needed ??= new HashSet<string>(StringComparer.Ordinal)).Add(prefix);
        }

        public bool Needs(string prefix)
        {
            return _needed is not null && _needed.Contains(prefix);
        }

        public void DeclaredInText(string prefix)
        {
            _ = (_declaredInText ??= new HashSet<string>(StringComparer.Ordinal)).Add(prefix);
        }

        // Keeps a declaration that the root does not make, under the prefix it is written with. A declaration that the text makes on its root element
        // itself needs nothing more.
        public void AddLocal(PreservedNamespace declaration, string prefix)
        {
            if (Payload.Kind != PreservedKind.Attribute && _declaredInText is not null && _declaredInText.Contains(declaration.Prefix))
            {
                return;
            }

            (_locals ??= []).Add(new PreservedNamespace(prefix, declaration.NamespaceUri));
            if (!string.Equals(prefix, declaration.Prefix, StringComparison.Ordinal))
            {
                (_renames ??= new Dictionary<string, string>(StringComparer.Ordinal))[declaration.Prefix] = prefix;
            }
        }

        // The prefix that an attribute payload writes for one of its own.
        public string Rename(string prefix)
        {
            return _renames is not null && _renames.TryGetValue(prefix, out string? renamed) ? renamed : prefix;
        }

        // The value of a markup-compatibility attribute with its prefixes renamed: tokens that are prefixes, or the prefix part of qualified names.
        public string RenameTokens(string value, bool prefixTokens)
        {
            if (_renames is null)
            {
                return value;
            }

            var builder = new StringBuilder(value.Length + 8);
            foreach (string token in value.Split(s_whiteSpace, StringSplitOptions.RemoveEmptyEntries))
            {
                if (builder.Length != 0)
                {
                    builder.Append(' ');
                }

                int colon = prefixTokens ? token.Length : token.IndexOf(':', StringComparison.Ordinal);
                if (colon <= 0)
                {
                    builder.Append(token);
                    continue;
                }

                builder.Append(Rename(token[..colon])).Append(token, colon, token.Length - colon);
            }

            return builder.ToString();
        }

        // The namespace that a prefix of the payload's context names, when the payload uses that namespace.
        public bool TryResolveUsed(string prefix, out string namespaceUri)
        {
            foreach (PreservedNamespace declaration in Payload.Namespaces)
            {
                if (string.Equals(declaration.Prefix, prefix, StringComparison.Ordinal))
                {
                    namespaceUri = declaration.NamespaceUri;
                    return namespaceUri.Length != 0 && !string.Equals(namespaceUri, MceUri, StringComparison.Ordinal) && _used.Contains(namespaceUri);
                }
            }

            namespaceUri = string.Empty;
            return false;
        }

        // Inserts the declarations after the name of the first start tag of the text.
        private static string AddDeclarations(string text, List<PreservedNamespace> declarations)
        {
            int start = text.IndexOf('<', StringComparison.Ordinal);
            if (start < 0)
            {
                return text;
            }

            int end = start + 1;
            while (end < text.Length && text[end] is not (' ' or '\t' or '\r' or '\n' or '/' or '>'))
            {
                end++;
            }

            var builder = new StringBuilder(text.Length + (declarations.Count * 48));
            builder.Append(text, 0, end);
            foreach (PreservedNamespace declaration in declarations)
            {
                builder.Append(' ').Append(XmlnsPrefix);
                if (declaration.Prefix.Length != 0)
                {
                    builder.Append(':').Append(declaration.Prefix);
                }

                builder.Append("=\"");
                AppendEscaped(builder, declaration.NamespaceUri);
                builder.Append('"');
            }

            builder.Append(text, end, text.Length - end);
            return builder.ToString();
        }

        private static void AppendEscaped(StringBuilder builder, string value)
        {
            foreach (char c in value)
            {
                _ = c switch
                {
                    '&' => builder.Append("&amp;"),
                    '<' => builder.Append("&lt;"),
                    '"' => builder.Append("&quot;"),
                    _ => builder.Append(c),
                };
            }
        }
    }
}
