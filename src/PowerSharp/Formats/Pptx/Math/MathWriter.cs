// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Omml;

/// <summary>
/// Writes the math model as the content of <c>a14:m</c> (spec 19 section 5, SR-MTH-001 to SR-MTH-003, SR-MTH-010, SR-MTH-011, T19.03.01).
/// </summary>
/// <remarks>
/// <para>
/// Used for an equation that was built or edited; one that did not change since the read is written as it was read (SR-MTH-008). Each structure is written as its property element and then its arguments
/// in the order of the schema, with the declared properties only. What the reader kept is written where its anchor says: attributes on their element, unknown children among the children they stood between,
/// and unknown children of a property element at its end, in front of <c>m:ctrlPr</c>.
/// </para>
/// <para>The depth of the recursion is that of the model, which is limited (<see cref="MathLimits.MaxNestingDepth"/>).</para>
/// </remarks>
internal static class MathWriter
{
    /// <summary>Writes an <c>a14:m</c> element with the content of an equation.</summary>
    /// <param name="context">The services of the write.</param>
    /// <param name="content">The content.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void WriteItem(MathWriteContext context, MathContent content)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(content);
        MathNamespaces.StartItem(context.Xml);
        WriteContent(context, content);
        context.Xml.WriteEndElement();
    }

    /// <summary>Writes <c>m:oMathPara</c> or <c>m:oMath</c>.</summary>
    /// <param name="context">The services of the write.</param>
    /// <param name="content">The content.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void WriteContent(MathWriteContext context, MathContent content)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(content);
        if (content is MathParagraph paragraph)
        {
            WriteParagraph(context, paragraph);
        }
        else
        {
            WriteZone(context, (MathZone)content);
        }
    }

    /// <summary>Writes a node: a run, a structure, or the XML of a node that the reader did not know.</summary>
    /// <param name="context">The services of the write.</param>
    /// <param name="node">The node.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void WriteNode(MathWriteContext context, MathNode node)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(node);
        switch (node)
        {
            case MathRun run:
                MathRunWriter.Write(context, run);
                break;
            case PreservedMathNode preserved:
                context.WritePayload(preserved.Payload);
                break;
            default:
                StructureWriters.Write(context, node);
                break;
        }
    }

    /// <summary>Writes an argument element (CT_OMathArg): <c>m:argPr</c>, the nodes, <c>m:ctrlPr</c> (SR-MTH-037).</summary>
    /// <param name="context">The services of the write.</param>
    /// <param name="localName">The local name of the element.</param>
    /// <param name="argument">The argument.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void WriteArgument(MathWriteContext context, string localName, MathArgument argument)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(argument);
        context.Start(localName, argument);
        var properties = new MathPropertyElement(context, "argPr");
        if (HasVisibleContent(argument))
        {
            properties.Value("argSz", argument.ArgumentSizeToken ?? argument.ArgumentSize?.ToString(CultureInfo.InvariantCulture));
        }

        properties.Finish(argument, controlProperties: null);
        foreach (MathNode node in argument.Nodes)
        {
            WriteNode(context, node);
        }

        MathRunWriter.WriteControlProperties(context, argument.ControlPropertiesOrNull);
        context.End();
    }

    // PowerPoint 16.0 (build 20625) refuses to open a file with m:argSz in an argument that has no node, or only runs without text; there the size has no effect.
    private static bool HasVisibleContent(MathArgument argument)
    {
        foreach (MathNode node in argument.Nodes)
        {
            if (node is not MathRun { Text.Length: 0 })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Calls <paramref name="visit"/> for every node of the content that can hold run properties or preserved XML, for the steps before the root is written.</summary>
    /// <param name="content">The content.</param>
    /// <param name="visit">The action.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void Visit(MathContent content, Action<ModelNode> visit)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(visit);
        visit(content);
        if (content is MathParagraph paragraph)
        {
            foreach (MathZone zone in paragraph.Zones)
            {
                visit(zone);
                VisitNodes(zone.Nodes, visit);
            }
        }
        else
        {
            VisitNodes(((MathZone)content).Nodes, visit);
        }
    }

    /// <summary>Plans what the emitter writes for an equation that is written from the model.</summary>
    /// <param name="emitter">The emitter.</param>
    /// <param name="content">The content.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void Plan(PreservedXmlEmitter emitter, MathContent content)
    {
        ArgumentNullException.ThrowIfNull(emitter);
        Visit(content, node =>
        {
            if (node.HasPreserved)
            {
                _ = emitter.Plan(node);
            }

            if (node is PreservedMathNode preserved)
            {
                _ = emitter.Plan(preserved.Payload);
            }
        });
    }

    /// <summary>Declares what the run properties of an equation need on the root.</summary>
    /// <param name="namespaces">The namespaces of the root.</param>
    /// <param name="content">The content.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void RegisterNamespaces(NamespaceOrder namespaces, MathContent content)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        Visit(content, node =>
        {
            if (node is RunProperties properties)
            {
                RunPropertiesWriter.RegisterNamespaces(namespaces, properties);
            }
        });
    }

    private static void VisitNodes(IReadOnlyList<MathNode> nodes, Action<ModelNode> visit)
    {
        var arguments = new List<MathArgument>();
        foreach (MathNode node in nodes)
        {
            visit(node);
            VisitProperties(node.ControlPropertiesOrNull, visit);
            if (node is MathRun run)
            {
                visit(run.DeclaredProperties);
                VisitProperties(run.DeclaredDrawingProperties, visit);
                continue;
            }

            arguments.Clear();
            node.CollectArguments(arguments);
            foreach (MathArgument argument in arguments)
            {
                visit(argument);
                VisitProperties(argument.ControlPropertiesOrNull, visit);
                VisitNodes(argument.Nodes, visit);
            }
        }
    }

    private static void VisitProperties(RunProperties? properties, Action<ModelNode> visit)
    {
        if (properties is not null)
        {
            visit(properties);
        }
    }

    // m:oMathPara (CT_OMathPara): m:oMathParaPr with m:jc, then the zones.
    private static void WriteParagraph(MathWriteContext context, MathParagraph paragraph)
    {
        context.Start("oMathPara", paragraph);
        var properties = new MathPropertyElement(context, "oMathParaPr");
        properties.Value("jc", paragraph.JustificationToken);
        properties.Finish(paragraph, controlProperties: null);
        TextWriteSupport.ChildGaps gaps = context.Gaps(paragraph);
        foreach (MathZone zone in paragraph.Zones)
        {
            gaps.BeforeChild();
            WriteZone(context, zone);
            gaps.ChildWritten();
        }

        gaps.Finish();
        context.End();
    }

    // m:oMath (CT_OMath): the nodes; unknown children are nodes as well.
    private static void WriteZone(MathWriteContext context, MathZone zone)
    {
        context.Start("oMath", zone);
        foreach (MathNode node in zone.Nodes)
        {
            WriteNode(context, node);
        }

        context.End();
    }
}

/// <summary>What the writers of one equation share.</summary>
internal sealed class MathWriteContext
{
    /// <summary>Initializes the services of a write.</summary>
    /// <param name="writer">The part writer.</param>
    /// <param name="hyperlinkHost">What gives the hyperlinks of run properties their relationships.</param>
    /// <param name="emitter">What writes preserved XML, or <see langword="null"/> to write it as its text without its attributes.</param>
    /// <param name="prefix">The prefix of DrawingML.</param>
    /// <param name="images">What gives the pictures of run properties their relationships, or <see langword="null"/>.</param>
    /// <param name="linksOf">What the read kept of the hyperlinks of run properties, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="hyperlinkHost"/> or <paramref name="prefix"/> is <see langword="null"/>.</exception>
    public MathWriteContext(
        PptxXmlWriter writer,
        IHyperlinkWriteHost hyperlinkHost,
        PreservedXmlEmitter? emitter = null,
        string prefix = DrawingColorWriter.DefaultPrefix,
        IBlipWriteHost? images = null,
        Func<RunProperties, RunPropertiesReadResult>? linksOf = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(hyperlinkHost);
        ArgumentNullException.ThrowIfNull(prefix);
        Writer = writer;
        HyperlinkHost = hyperlinkHost;
        Emitter = emitter;
        Prefix = prefix;
        Images = images;
        LinksOf = linksOf;
    }

    /// <summary>Gets the part writer.</summary>
    public PptxXmlWriter Writer { get; }

    /// <summary>Gets the XML writer below the part writer.</summary>
    public XmlWriter Xml => Writer.Writer;

    /// <summary>Gets what gives hyperlinks their relationships.</summary>
    public IHyperlinkWriteHost HyperlinkHost { get; }

    /// <summary>Gets what writes preserved XML, or <see langword="null"/>.</summary>
    public PreservedXmlEmitter? Emitter { get; }

    /// <summary>Gets the prefix of DrawingML.</summary>
    public string Prefix { get; }

    /// <summary>Gets what gives pictures their relationships, or <see langword="null"/>.</summary>
    public IBlipWriteHost? Images { get; }

    /// <summary>Gets what the read kept of the hyperlinks of run properties, or <see langword="null"/>.</summary>
    public Func<RunProperties, RunPropertiesReadResult>? LinksOf { get; }

    /// <summary>Starts a math element with the attributes that its node keeps.</summary>
    /// <param name="localName">The local name.</param>
    /// <param name="node">The node of the element, or <see langword="null"/> for one without a node.</param>
    public void Start(string localName, ModelNode? node = null)
    {
        MathNamespaces.Start(Xml, localName);
        if (node is not null)
        {
            _ = Emitter?.WriteAttributes(Xml, node);
        }
    }

    /// <summary>Ends the element.</summary>
    public void End()
    {
        Xml.WriteEndElement();
    }

    /// <summary>Gets the writer of what a node keeps between its children.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The writer.</returns>
    public TextWriteSupport.ChildGaps Gaps(ModelNode node)
    {
        return new TextWriteSupport.ChildGaps(Writer, Emitter, node);
    }

    /// <summary>Writes a preserved element.</summary>
    /// <param name="payload">The element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    public void WritePayload(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (Emitter is { } emitter)
        {
            _ = emitter.WritePayload(Xml, payload);
        }
        else if (payload.Kind != PreservedKind.Attribute && payload.Text is { } text)
        {
            Xml.WriteRaw(text);
        }
    }

    /// <summary>Writes the elements that a node keeps in a gap between its children.</summary>
    /// <param name="node">The node.</param>
    /// <param name="gap">The number of children in front of the gap.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public void WriteGap(ModelNode node, int gap)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (Emitter is { } emitter && node.HasPreserved)
        {
            _ = emitter.WriteGap(Xml, node, gap);
        }
    }

    /// <summary>Writes the elements that a node keeps at part level: the unknown children of its property element.</summary>
    /// <param name="node">The node.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public void WritePartLevel(ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (Emitter is { } emitter && node.HasPreserved)
        {
            _ = emitter.WritePartLevel(Xml, node);
        }
    }

    /// <summary>Tells whether <see cref="WritePartLevel"/> has something to write.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public bool HasPartLevel(ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (Emitter is null || node.PreservedOrNull is not { } content)
        {
            return false;
        }

        foreach (PreservedPayload payload in content)
        {
            if (payload.Anchor.Kind == PreservedAnchorKind.PartLevel)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>A property element of a structure, started by the first property that is declared, so that an element without any is not written.</summary>
internal struct MathPropertyElement
{
    private readonly MathWriteContext _context;
    private readonly string _localName;
    private bool _isOpen;

    /// <summary>Initializes the element.</summary>
    /// <param name="context">The services of the write.</param>
    /// <param name="localName">The local name.</param>
    public MathPropertyElement(MathWriteContext context, string localName)
    {
        _context = context;
        _localName = localName;
        _isOpen = false;
    }

    /// <summary>Writes a property with a value, or nothing for <see langword="null"/>.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="value">The <c>m:val</c>.</param>
    public void Value(string name, string? value)
    {
        if (value is null)
        {
            return;
        }

        Open();
        _context.Start(name);
        MathNamespaces.Attribute(_context.Xml, "val", value);
        _context.End();
    }

    /// <summary>Writes a flag as <c>1</c> or <c>0</c> (SR-MTH-009), or nothing for <see langword="null"/>.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="value">The flag.</param>
    public void Flag(string name, bool? value)
    {
        Value(name, value is { } flag ? OnOffValue.ToToken(flag) : null);
    }

    /// <summary>Writes a number, or nothing for <see langword="null"/>.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="value">The number.</param>
    public void Number(string name, int? value)
    {
        Value(name, value?.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Writes a manual break with its <c>m:alnAt</c>, or nothing for <see langword="null"/>.</summary>
    /// <param name="value">The break.</param>
    public void Break(MathBreak? value)
    {
        if (value is null)
        {
            return;
        }

        Open();
        _context.Start("brk");
        if ((value.OriginalAlignAtToken ?? value.AlignAt?.ToString(CultureInfo.InvariantCulture)) is { } alignAt)
        {
            MathNamespaces.Attribute(_context.Xml, "alnAt", alignAt);
        }

        _context.End();
    }

    /// <summary>Starts the element when it is not open yet.</summary>
    public void Open()
    {
        if (!_isOpen)
        {
            _context.Start(_localName);
            _isOpen = true;
        }
    }

    /// <summary>Writes the unknown properties and the control properties, and ends the element.</summary>
    /// <param name="node">The node that keeps the unknown children of the element at part level.</param>
    /// <param name="controlProperties">The control properties, or <see langword="null"/>.</param>
    public void Finish(ModelNode node, RunProperties? controlProperties)
    {
        if (_context.HasPartLevel(node))
        {
            Open();
            _context.WritePartLevel(node);
        }

        if (MathRunWriter.HasControlProperties(_context, controlProperties))
        {
            Open();
            MathRunWriter.WriteControlProperties(_context, controlProperties);
        }

        Close();
    }

    /// <summary>Ends the element when it is open.</summary>
    public void Close()
    {
        if (_isOpen)
        {
            _context.End();
            _isOpen = false;
        }
    }
}
