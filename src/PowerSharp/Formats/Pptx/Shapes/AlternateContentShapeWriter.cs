// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// Writes the <c>mc:AlternateContent</c> blocks of a shape tree whose selected branch produced a shape (spec 09 section 5.6, SR-SHP-071 to SR-SHP-074): the writing half of
/// <see cref="AlternateContentShapeReader"/>. The shape-tree writer hands it every block payload it meets among the payloads of the tree and its groups
/// (<see cref="ShapeWriteServices.WritePayload"/>); a block it declines is written as the save of the part decided (<see cref="AlternateContentSave"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Which blocks.</b> A block whose save action is <see cref="AlternateContentAction.WriteRecorded"/> or <see cref="AlternateContentAction.Regenerate"/>, whose selected branch
/// produced exactly one shape at its level, still in its place and described by the shape's <see cref="Shape.AlternateContent"/>, and no nested block. The other blocks (dropped,
/// detached, written by an owner of the alternate-content table, nested, or with several shapes) keep the behaviour of the save.
/// </para>
/// <para>
/// <b>Unmodified or modified.</b> The edits that every branch must follow (SR-SHP-072) are found by comparing the model with the selected branch as read: <c>cNvPr@id</c>,
/// <c>@name</c>, <c>@descr</c>, <c>@title</c>, <c>@hidden</c> and the decorative flag (<c>adec:decorative</c>) of a shape whose non-visual properties were read into the model,
/// and the transform of a shape whose transform the <see cref="ShapeTransformTable"/> holds, against the transform as read. Any other edit shows as a changed canonical content
/// hash, which the save turns into <see cref="AlternateContentAction.Regenerate"/>. A block without either is unmodified and goes back verbatim, byte for byte, through the
/// save (SR-SHP-071).
/// </para>
/// <para>
/// <b>Modified blocks.</b> The block element, its attributes and declarations, and everything between its branches are written as read. The selected branch keeps its start
/// tag (<c>Requires</c> included) and gets its content from the model: the shape through the shape-tree writer, and the unknown content of the branch through the payload
/// emitter. Every other branch is kept with the SR-SHP-072 edits patched into its shape (the first element of the branch): the changed <c>cNvPr</c> attributes, the decorative
/// extension of <c>cNvPr</c>, and the transform (<c>a:xfrm</c> of <c>p:spPr</c> or <c>p:grpSpPr</c>, <c>p:xfrm</c> of a frame), completed as
/// <see cref="TransformWriter"/> completes a changed one. When a <c>mc:Choice</c> is selected, the first <c>mc:Fallback</c> is written by the
/// <see cref="IFallbackGenerator"/> registered for the kind of the shape, when there is one and it writes it.
/// </para>
/// <para>
/// <b>Stale branches.</b> A branch that is kept while the block has edits beyond SR-SHP-072 no longer says what the model says: the other choices, the fallback without a
/// generator (SR-SHP-071) and, when the fallback is the selected branch, the unsupported choices (SR-SHP-073). The save reports <c>PS0905</c> once, however many blocks and
/// parts have stale branches. That holds for a clone or a moved shape too. Edits limited to SR-SHP-072 leave no stale branch.
/// </para>
/// </remarks>
internal static class AlternateContentShapeWriter
{
    private const string P = PptxNames.PresentationMl;
    private const string A = PptxNames.DrawingMl;
    private const string Adec = "http://schemas.microsoft.com/office/drawing/2017/decorative";
    private const string StaleKey = "PS0905";

    private static readonly XmlReaderSettings s_settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CheckCharacters = false,
        IgnoreComments = false,
        IgnoreProcessingInstructions = false,
        IgnoreWhitespace = false,
    };

    private static readonly string[] s_transformOrder = ["off", "ext", "chOff", "chExt"];

    /// <summary>The properties of SR-SHP-072 that differ between the model and the selected branch as read.</summary>
    [Flags]
    internal enum BranchEdits
    {
        /// <summary>No edit.</summary>
        None = 0,

        /// <summary><c>cNvPr@id</c>.</summary>
        Id = 1 << 0,

        /// <summary><c>cNvPr@name</c>.</summary>
        Name = 1 << 1,

        /// <summary><c>cNvPr@descr</c>, the alternative text.</summary>
        Description = 1 << 2,

        /// <summary><c>cNvPr@title</c>.</summary>
        Title = 1 << 3,

        /// <summary><c>cNvPr@hidden</c>.</summary>
        Hidden = 1 << 4,

        /// <summary>The decorative flag, <c>adec:decorative</c> in the extension list of <c>cNvPr</c>.</summary>
        Decorative = 1 << 5,

        /// <summary>The transform.</summary>
        Transform = 1 << 6,
    }

    /// <summary>Plans the payloads that the blocks this writer regenerates write from the model: the unknown content of their selected branches, which the save does not plan for a block it would write as recorded.</summary>
    /// <param name="services">The services of the write, before the root of the part is written.</param>
    /// <returns>The number of blocks that this writer will write.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static int Plan(ShapeWriteServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        int count = 0;
        foreach (AlternateContentBlock block in services.Session.Layout.AlternateContent.Blocks)
        {
            if (Decide(services, block) is null)
            {
                continue;
            }

            count++;
            foreach (AlternateContentItem item in block.Items)
            {
                if (item.Payload is { } payload && Current(item.Container, payload) is { } current)
                {
                    _ = services.Emitter.Plan(current);
                }
            }
        }

        return count;
    }

    /// <summary>Writes a block payload of the tree or of a group when it is a shape block that this writer writes; see the remarks of the class.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="payload">The payload, as its node holds it now.</param>
    /// <returns><see langword="true"/> when the block was written; <see langword="false"/> to let the save write the payload.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static bool TryWrite(ShapeWriteServices services, PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Kind != PreservedKind.AlternateContent
            || services.Session.Save.IsCovered(payload)
            || !services.Session.Layout.AlternateContent.TryGetBlock(payload, out AlternateContentBlock? block)
            || Decide(services, block!) is not { } decision)
        {
            return false;
        }

        Write(services, block!, decision);
        return true;
    }

    /// <summary>
    /// Writes a shape in the block that it was read from when that block is not in the place of the shape: the shape is a clone, or it was moved to another parent or page. The selected branch comes from the model
    /// and the others are as read, with the edits of SR-SHP-072.
    /// </summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when the shape was written; <see langword="false"/> when it has no such block and is written on its own.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static bool TryWriteBlock(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        if (FindBlock(services.Session, services.State, shape) is not { } block)
        {
            return false;
        }

        CarriedShape? around = services.Enter(shape);
        try
        {
            string text = services.Current?.MapRelationship is null
                ? block.Record.RawXml
                : RawXmlRelationships.Rewrite(block.Record.RawXml, attribute => services.MapRelationship(attribute.Id));
            XElement element = Load(text);
            if (FindSelected(block, element) is not { } selected)
            {
                return false;
            }

            Write(services, block, new Decision(shape, element, FindEdits(services, shape, selected.Elements().FirstOrDefault()), HasContentEdits(services, block, shape)) { IsElsewhere = true });
            return true;
        }
        finally
        {
            services.Leave(around);
        }
    }

    /// <summary>Finds the block that a shape was read from when the save of the part does not write the shape with it (<see cref="TryWriteBlock"/>).</summary>
    /// <param name="session">The write of the part.</param>
    /// <param name="state">The read state of the part.</param>
    /// <param name="shape">The shape.</param>
    /// <returns>The block, or <see langword="null"/> when there is none, when it stands where the shape is, or when its branch held more than the shape.</returns>
    internal static AlternateContentBlock? FindBlock(PageWriteSession session, ShapeReadState state, Shape shape)
    {
        if (shape.AlternateContent is not { } info)
        {
            return null;
        }

        CarriedShape? carried = null;
        _ = state.Carried?.TryGet(shape, out carried);
        if (!(carried?.Blocks ?? session.Layout.AlternateContent).TryGetBlock(info.Block, out AlternateContentBlock? block) || !block!.IsResolved || !block.IsTracked)
        {
            return null;
        }

        Shape? read = null;
        foreach (AlternateContentItem item in block.Items)
        {
            if (item.Block is not null || (item.Node is not null && (item.Node is not Shape || read is not null)))
            {
                return null;
            }

            read ??= item.Node as Shape;
        }

        return read is null || (ReferenceEquals(read, shape) && ReferenceEquals(shape.Parent, block.Container)) ? null : block;
    }

    /// <summary>
    /// Takes the blocks of shapes, and what their branches held beside the shapes, off the payloads of a group that is a clone or came from another page: each shape is written in its own block
    /// (<see cref="TryWriteBlock"/>).
    /// </summary>
    /// <param name="services">The services of the write, in the group.</param>
    /// <param name="payloads">The payloads of the group.</param>
    internal static void RemoveBlocks(ShapeWriteServices services, List<PreservedPayload> payloads)
    {
        if (services.Current is not { } carried)
        {
            return;
        }

        for (int i = payloads.Count - 1; i >= 0; i--)
        {
            if (i < payloads.Count
                && carried.Blocks.TryGetBlock(payloads[i], out AlternateContentBlock? block)
                && block!.Items.Any(static item => item.Node is Shape))
            {
                _ = payloads.RemoveAll(payload => payload.IsSameEntryAs(block.Payload) || block.Items.Any(item => item.Payload is { } inside && inside.IsSameEntryAs(payload)));
            }
        }
    }

    /// <summary>Finds the SR-SHP-072 edits of a shape: what differs between the model and the shape element of the selected branch as read.</summary>
    /// <param name="services">The services of the write, whose read state tells which properties the model holds.</param>
    /// <param name="shape">The modeled shape.</param>
    /// <param name="branchShape">The shape element of the selected branch.</param>
    /// <returns>The edits.</returns>
    internal static BranchEdits FindEdits(ShapeWriteServices services, Shape shape, XElement? branchShape)
    {
        BranchEdits edits = BranchEdits.None;
        if (HoldsNonVisualProperties(services, shape) && branchShape is not null && FindCommonProperties(branchShape) is { } cNvPr)
        {
            if (!uint.TryParse((string?)cNvPr.Attribute("id"), NumberStyles.None, CultureInfo.InvariantCulture, out uint id) || id != shape.Id)
            {
                edits |= BranchEdits.Id;
            }

            if (!string.Equals(Decode((string?)cNvPr.Attribute("name")) ?? string.Empty, shape.Name, StringComparison.Ordinal))
            {
                edits |= BranchEdits.Name;
            }

            if (!string.Equals(Decode((string?)cNvPr.Attribute("descr")), shape.AltText, StringComparison.Ordinal))
            {
                edits |= BranchEdits.Description;
            }

            if (!string.Equals(Decode((string?)cNvPr.Attribute("title")), shape.AltTextTitle, StringComparison.Ordinal))
            {
                edits |= BranchEdits.Title;
            }

            if ((ParseBoolean((string?)cNvPr.Attribute("hidden")) ?? false) != shape.IsHidden)
            {
                edits |= BranchEdits.Hidden;
            }

            if ((ParseBoolean((string?)FindDecorative(cNvPr)?.Attribute("val")) ?? false) != shape.IsDecorative)
            {
                edits |= BranchEdits.Decorative;
            }
        }
        else if (RawShapeIds.GetElement(shape) is { } element
            && RawShapeIds.Find(element) is [{ Role: RawShapeIdRole.Own }, ..]
            && branchShape is not null
            && FindCommonProperties(branchShape) is { } raw
            && (!uint.TryParse((string?)raw.Attribute("id"), NumberStyles.None, CultureInfo.InvariantCulture, out uint rawId) || rawId != shape.Id))
        {
            // The shape is kept as raw XML and got another ID, which the other branches need too.
            edits |= BranchEdits.Id;
        }

        if (services.State.Transforms is { } transforms && transforms.TryGetEntry(shape, out ShapeTransformTable.Entry? entry))
        {
            bool changed = shape is GroupShape ? entry.GroupTransform != entry.ReadGroupTransform : entry.Transform != entry.ReadTransform;
            if (changed)
            {
                edits |= BranchEdits.Transform;
            }
        }

        return edits;
    }

    /// <summary>Patches the SR-SHP-072 edits of a shape into the shape element of a branch that is kept.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The modeled shape.</param>
    /// <param name="branchShape">The shape element of the branch, changed in place.</param>
    /// <param name="edits">The edits to apply.</param>
    internal static void Patch(ShapeWriteServices services, Shape shape, XElement branchShape, BranchEdits edits)
    {
        if ((edits & ~BranchEdits.Transform) != 0 && FindCommonProperties(branchShape) is { } cNvPr)
        {
            if ((edits & BranchEdits.Id) != 0)
            {
                cNvPr.SetAttributeValue("id", shape.Id.ToString(CultureInfo.InvariantCulture));
            }

            if ((edits & BranchEdits.Name) != 0)
            {
                cNvPr.SetAttributeValue("name", OoxmlValues.EncodeXstring(shape.Name));
            }

            if ((edits & BranchEdits.Description) != 0)
            {
                cNvPr.SetAttributeValue("descr", shape.AltText is { } description ? OoxmlValues.EncodeXstring(description) : null);
            }

            if ((edits & BranchEdits.Title) != 0)
            {
                cNvPr.SetAttributeValue("title", shape.AltTextTitle is { } title ? OoxmlValues.EncodeXstring(title) : null);
            }

            if ((edits & BranchEdits.Hidden) != 0)
            {
                PatchHidden(cNvPr, shape.IsHidden);
            }

            if ((edits & BranchEdits.Decorative) != 0)
            {
                PatchDecorative(cNvPr, shape);
            }
        }

        if ((edits & BranchEdits.Transform) != 0)
        {
            PatchTransform(services, shape, branchShape);
        }
    }

    // Whether the model holds the non-visual properties of the shape: not when the shape is kept whole, nor when the read kept its non-visual container verbatim because
    // no reader of it was registered (the model then has defaults, which are not edits).
    private static bool HoldsNonVisualProperties(ShapeWriteServices services, Shape shape)
    {
        if (shape is UnknownShape or UnknownContentPart)
        {
            return false;
        }

        foreach (PreservedPayload payload in ShapeTreeWriter.GetOwnPayloads(services, shape))
        {
            string? name = payload.LocalName;
            if (payload.Kind == PreservedKind.Element
                && name is not null
                && name.StartsWith("nv", StringComparison.Ordinal)
                && name.EndsWith("Pr", StringComparison.Ordinal)
                && payload.Anchor.Kind != PreservedAnchorKind.ExtensionList)
            {
                return false;
            }
        }

        return true;
    }

    // ---- the decision ----

    // What is written for a block, or null when the save writes it.
    private static Decision? Decide(ShapeWriteServices services, AlternateContentBlock block)
    {
        AlternateContentAction action = services.Session.Save.GetAction(block);
        if (action is not (AlternateContentAction.WriteRecorded or AlternateContentAction.Regenerate) || !TryGetShape(block, out Shape? shape))
        {
            return null;
        }

        XElement element = Load(block.Record.RawXml);
        if (FindSelected(block, element) is not { } selected)
        {
            return null;
        }

        BranchEdits edits = FindEdits(services, shape, selected.Elements().FirstOrDefault());
        bool otherEdits = action == AlternateContentAction.Regenerate && (edits == BranchEdits.None || HasContentEdits(services, block, shape));
        bool isForced = block.SelectedChoice >= 0 && services.Seams.FallbackGenerators.TryGet(shape.Kind, out IFallbackGenerator? generator) && generator.MustWrite(services, shape);
        return edits == BranchEdits.None && !otherEdits && !isForced ? null : new Decision(shape, element, edits, otherEdits);
    }

    // Whether the shape differs from the one that the block was read into in more than the edits that every branch gets, so that the branches that are kept are stale.
    private static bool HasContentEdits(ShapeWriteServices services, AlternateContentBlock block, Shape shape)
    {
        return services.Session.HasContentEdits is { } hasEdits && block.Items.Select(static item => item.Node).OfType<Shape>().FirstOrDefault() is { } read && hasEdits(read, shape);
    }

    private static XElement? FindSelected(AlternateContentBlock block, XElement element)
    {
        int choice = 0;
        bool fallbackSeen = false;
        foreach (XElement branch in element.Elements())
        {
            if (IsBranch(branch, out bool isChoice) && IsSelected(block, isChoice, ref choice, ref fallbackSeen))
            {
                return branch;
            }
        }

        return null;
    }

    // The one shape that the selected branch produced at the level of the block, still in its place and described by the block; nested blocks and several shapes are left to the save.
    private static bool TryGetShape(AlternateContentBlock block, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Shape? shape)
    {
        shape = null;
        if (!block.IsResolved || !block.IsTracked)
        {
            return false;
        }

        foreach (AlternateContentItem item in block.Items)
        {
            if (item.Block is not null || (item.Node is not null && (item.Node is not Shape || shape is not null)))
            {
                shape = null;
                return false;
            }

            if (item.Node is Shape candidate)
            {
                shape = candidate;
            }
        }

        return shape is not null
            && ReferenceEquals(shape.Parent, block.Container)
            && shape.AlternateContent is { } info
            && info.Block.IsSameEntryAs(block.Payload);
    }

    private static bool IsSelected(AlternateContentBlock block, bool isChoice, ref int choice, ref bool fallbackSeen)
    {
        if (isChoice)
        {
            return choice++ == block.SelectedChoice;
        }

        bool first = !fallbackSeen;
        fallbackSeen = true;
        return first && block.SelectedChoice == PreservedMceContext.FallbackChoice;
    }

    // ---- writing ----

    private static void Write(ShapeWriteServices services, AlternateContentBlock block, Decision decision)
    {
        Shape shape = decision.Shape;
        XmlWriter xml = services.Writer.Writer;
        IFallbackGenerator? generator = null;
        if (block.SelectedChoice >= 0)
        {
            _ = services.Seams.FallbackGenerators.TryGet(shape.Kind, out generator);
        }

        // The fallback of a shape with math shows the equations that were read; it is written again when they changed (spec 19 SR-MTH-008).
        MathShapeWrapperWriter? math = services.Seams.Math is { } wrapper
            && FindSelected(block, decision.Element) is { } readBranch
            && block.SelectedChoice >= 0
            && MathShapeWrapperWriter.IsMathBlock(shape, readBranch)
            && !MathShapeWrapperWriter.IsFallbackCurrent(shape, readBranch)
                ? wrapper
                : null;
        bool writesMathFallback = math is not null && (math.WritesFallback || !MathShapeWrapperReader.HasMath(shape));
        bool stale = false;
        int choice = 0;
        bool fallbackSeen = false;
        WriteStartTag(xml, decision.Element);
        foreach (XNode node in decision.Element.Nodes())
        {
            if (node is not XElement branch || !IsBranch(branch, out bool isChoice))
            {
                node.WriteTo(xml);
                continue;
            }

            bool firstFallback = !isChoice && !fallbackSeen;
            bool selected = IsSelected(block, isChoice, ref choice, ref fallbackSeen);
            if (firstFallback && math is not null && !writesMathFallback)
            {
                continue;
            }

            WriteStartTag(xml, branch);
            if (firstFallback && math is not null)
            {
                math.WriteFallback(services, shape);
            }
            else if (selected)
            {
                WriteSelectedBranch(services, block, decision.IsElsewhere ? shape : null);
            }
            else if (!(firstFallback && generator is not null && generator.WriteFallback(services, shape)))
            {
                if (branch.Elements().FirstOrDefault() is { } branchShape)
                {
                    Patch(services, shape, branchShape, decision.Edits);
                    if (decision.IsElsewhere)
                    {
                        PatchCreationId(shape, branchShape);
                    }
                }

                foreach (XNode child in branch.Nodes())
                {
                    child.WriteTo(xml);
                }

                stale |= decision.OtherEdits;
            }

            xml.WriteFullEndElement();
        }

        if (writesMathFallback && !fallbackSeen)
        {
            xml.WriteStartElement(decision.Element.GetPrefixOfNamespace(decision.Element.Name.Namespace), "Fallback", decision.Element.Name.NamespaceName);
            math!.WriteFallback(services, shape);
            xml.WriteEndElement();
        }
        else if (!fallbackSeen && generator?.NeedsFallback(shape) == true)
        {
            xml.WriteStartElement(decision.Element.GetPrefixOfNamespace(decision.Element.Name.Namespace), "Fallback", decision.Element.Name.NamespaceName);
            generator.WriteMissingFallback(services, shape);
            xml.WriteEndElement();
        }

        xml.WriteFullEndElement();
        if (stale)
        {
            ReportStale(services);
        }
    }

    // The content of the selected branch from the model: the shape through the shape-tree writer, the unknown content of the branch as kept, in the order of the read.
    private static void WriteSelectedBranch(ShapeWriteServices services, AlternateContentBlock block, Shape? elsewhere)
    {
        foreach (AlternateContentItem item in block.Items)
        {
            if (item.Node is Shape shape)
            {
                ShapeTreeWriter.WriteShape(services, elsewhere ?? shape);
            }
            else if (item.Payload is { } payload && Current(elsewhere?.Parent ?? item.Container, payload) is { } current)
            {
                _ = services.Emitter.WritePayload(services.Writer.Writer, current);
            }
        }
    }

    // PS0905, once for the save: the reporter of the operation de-duplicates by code, part and key, so the diagnostic names no part and is delivered once, whatever
    // the number of blocks and parts; the occurrences are counted.
    private static void ReportStale(ShapeWriteServices services)
    {
        services.Writer.Scope.Diagnostics.Report(DiagnosticDescriptors.AlternateContentBranchOrFallbackKeptStale, location: null, deduplicationKey: StaleKey);
    }

    // The start tag of an element as read: its name, its declarations and its attributes, in their order.
    private static void WriteStartTag(XmlWriter xml, XElement element)
    {
        XNamespace ns = element.Name.Namespace;
        xml.WriteStartElement(element.GetPrefixOfNamespace(ns), element.Name.LocalName, ns.NamespaceName);
        foreach (XAttribute attribute in element.Attributes())
        {
            XName name = attribute.Name;
            if (attribute.IsNamespaceDeclaration)
            {
                if (name.Namespace == XNamespace.None)
                {
                    xml.WriteAttributeString("xmlns", attribute.Value);
                }
                else
                {
                    xml.WriteAttributeString("xmlns", name.LocalName, XNamespace.Xmlns.NamespaceName, attribute.Value);
                }
            }
            else if (name.Namespace == XNamespace.None)
            {
                xml.WriteAttributeString(name.LocalName, attribute.Value);
            }
            else
            {
                xml.WriteAttributeString(element.GetPrefixOfNamespace(name.Namespace), name.LocalName, name.NamespaceName, attribute.Value);
            }
        }
    }

    // ---- patching ----

    // A clone has a creation ID of its own, which the other branches repeat when they declare one.
    private static void PatchCreationId(Shape shape, XElement branchShape)
    {
        if (shape.CreationId is not { } id || FindCommonProperties(branchShape) is not { } cNvPr || Child(cNvPr, A, "extLst") is not { } list)
        {
            return;
        }

        foreach (XElement element in list.Descendants())
        {
            if (string.Equals(element.Name.LocalName, "creationId", StringComparison.Ordinal) && element.Attribute("id") is { } attribute)
            {
                attribute.Value = id.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant();
            }
        }
    }

    private static void PatchHidden(XElement cNvPr, bool hidden)
    {
        // A declared default stays declared; an absent one is not added (FR-SHP-008).
        if (hidden)
        {
            cNvPr.SetAttributeValue("hidden", "1");
        }
        else if (cNvPr.Attribute("hidden") is not null)
        {
            cNvPr.SetAttributeValue("hidden", "0");
        }
    }

    private static void PatchDecorative(XElement cNvPr, Shape shape)
    {
        XElement? decorative = FindDecorative(cNvPr);
        if (shape.IsDecorative || shape.DeclaredDecorative == false)
        {
            string value = shape.IsDecorative ? "1" : "0";
            if (decorative is not null)
            {
                decorative.SetAttributeValue("val", value);
                return;
            }

            var a = XNamespace.Get(A);
            XElement? list = Child(cNvPr, A, "extLst");
            if (list is null)
            {
                list = new XElement(a + "extLst");
                cNvPr.Add(list);
            }

            list.Add(new XElement(
                a + "ext",
                new XAttribute("uri", NonVisualPropertiesReader.DecorativeUri),
                new XElement(XNamespace.Get(Adec) + "decorative", new XAttribute(XNamespace.Xmlns + "adec", Adec), new XAttribute("val", value))));
            return;
        }

        // The model no longer declares the flag: the extension goes, and an extension list left empty with it.
        XElement? extension = decorative?.Parent;
        XElement? emptied = extension?.Parent;
        extension?.Remove();
        if (emptied is not null && !emptied.HasElements)
        {
            emptied.Remove();
        }
    }

    // The transform of the model, completed as TransformWriter completes a changed one, into a:xfrm of p:spPr or p:grpSpPr, or p:xfrm of a frame.
    private static void PatchTransform(ShapeWriteServices services, Shape shape, XElement branchShape)
    {
        if (!string.Equals(OoxmlNamespaces.ToTransitional(branchShape.Name.NamespaceName), P, StringComparison.Ordinal) || services.State.Transforms is not { } table)
        {
            return;
        }

        bool frame = false;
        XElement? holder;
        switch (branchShape.Name.LocalName)
        {
            case PptxNames.Sp:
            case PptxNames.CxnSp:
            case PptxNames.Pic:
                holder = Child(branchShape, P, "spPr");
                break;
            case PptxNames.GrpSp:
                holder = Child(branchShape, P, "grpSpPr");
                break;
            case PptxNames.GraphicFrame:
                holder = branchShape;
                frame = true;
                break;
            default:
                return;
        }

        if (holder is null)
        {
            return;
        }

        XElement? xfrm = frame ? Child(holder, P, "xfrm") : Child(holder, A, "xfrm");
        Point2D? offset;
        Size2D? extent;
        Point2D? childOffset = null;
        Size2D? childExtent = null;
        Angle? rotation;
        bool? flipHorizontal;
        bool? flipVertical;
        if (shape is GroupShape group)
        {
            if (table.GetGroup(group) is not { } transform)
            {
                RemoveTransform(xfrm, frame);
                return;
            }

            (offset, extent, rotation, flipHorizontal, flipVertical) = (transform.Offset, transform.Extent, transform.Rotation, transform.FlipHorizontal, transform.FlipVertical);
            TransformWriter.Complete(services, shape, ref offset, ref extent);
            (childOffset, childExtent) = (transform.ChildOffset, transform.ChildExtent);
            TransformWriter.CompleteChildSpace(extent, ref childOffset, ref childExtent);
        }
        else
        {
            if (table.Get(shape) is not { } transform)
            {
                RemoveTransform(xfrm, frame);
                return;
            }

            (offset, extent, rotation, flipHorizontal, flipVertical) = (transform.Offset, transform.Extent, transform.Rotation, transform.FlipHorizontal, transform.FlipVertical);
            TransformWriter.Complete(services, shape, ref offset, ref extent);
        }

        if (xfrm is null)
        {
            // a:xfrm is the first child of p:spPr and p:grpSpPr.
            xfrm = new XElement(XNamespace.Get(A) + "xfrm");
            holder.AddFirst(xfrm);
        }

        (bool addsRotation, bool addsFlipHorizontal, bool addsFlipVertical) = TransformWriter.GetAdded(services, shape, rotation, flipHorizontal, flipVertical);
        SetAttribute(xfrm, "rot", rotation is { } rot ? Format(rot) : null, addsRotation);
        SetAttribute(xfrm, "flipH", flipHorizontal is { } h ? (h ? "1" : "0") : null, addsFlipHorizontal);
        SetAttribute(xfrm, "flipV", flipVertical is { } v ? (v ? "1" : "0") : null, addsFlipVertical);
        SetPoint(xfrm, 0, offset);
        SetSize(xfrm, 1, extent);
        if (shape is GroupShape)
        {
            SetPoint(xfrm, 2, childOffset);
            SetSize(xfrm, 3, childExtent);
        }
    }

    // No transform: a:xfrm goes; the required p:xfrm of a frame stays, empty.
    private static void RemoveTransform(XElement? xfrm, bool frame)
    {
        if (xfrm is null)
        {
            return;
        }

        if (frame)
        {
            xfrm.RemoveAll();
        }
        else
        {
            xfrm.Remove();
        }
    }

    // An attribute that the model declares is written when the branch has it or when adding it carries meaning; an undeclared one goes.
    private static void SetAttribute(XElement element, string name, string? value, bool add)
    {
        if (value is null)
        {
            element.Attribute(name)?.Remove();
        }
        else if (element.Attribute(name) is not null || add)
        {
            element.SetAttributeValue(name, value);
        }
    }

    private static void SetPoint(XElement xfrm, int slot, Point2D? point)
    {
        SetChild(xfrm, slot, point is { } value ? (Format(value.X, CoordinateType.Coordinate), Format(value.Y, CoordinateType.Coordinate)) : null, "x", "y");
    }

    private static void SetSize(XElement xfrm, int slot, Size2D? size)
    {
        SetChild(xfrm, slot, size is { } value ? (Format(value.Width, CoordinateType.PositiveCoordinate), Format(value.Height, CoordinateType.PositiveCoordinate)) : null, "cx", "cy");
    }

    // Sets the child of a:xfrm at its place in the order off, ext, chOff, chExt, keeping the children the reader did not know where they are; null removes it.
    private static void SetChild(XElement xfrm, int slot, (string First, string Second)? values, string firstName, string secondName)
    {
        string localName = s_transformOrder[slot];
        XElement? child = Child(xfrm, A, localName);
        if (values is not { } pair)
        {
            child?.Remove();
            return;
        }

        if (child is null)
        {
            child = new XElement(XNamespace.Get(A) + localName);
            XElement? before = null;
            for (int i = slot - 1; i >= 0 && before is null; i--)
            {
                before = Child(xfrm, A, s_transformOrder[i]);
            }

            if (before is null)
            {
                xfrm.AddFirst(child);
            }
            else
            {
                before.AddAfterSelf(child);
            }
        }

        child.SetAttributeValue(firstName, pair.First);
        child.SetAttributeValue(secondName, pair.Second);
    }

    // ---- helpers ----

    private static XElement Load(string rawXml)
    {
        using var text = new StringReader(rawXml);
        using var reader = XmlReader.Create(text, s_settings);
        return XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
    }

    private static bool IsBranch(XElement element, out bool isChoice)
    {
        isChoice = false;
        if (!MceNamespaceIs(element))
        {
            return false;
        }

        isChoice = string.Equals(element.Name.LocalName, "Choice", StringComparison.Ordinal);
        return isChoice || string.Equals(element.Name.LocalName, "Fallback", StringComparison.Ordinal);
    }

    private static bool MceNamespaceIs(XElement element)
    {
        return string.Equals(element.Name.NamespaceName, PptxNames.MarkupCompatibility, StringComparison.Ordinal);
    }

    // p:cNvPr of a shape element: the child of its non-visual container (p:nvSpPr and its kin, p14:nvContentPartPr).
    private static XElement? FindCommonProperties(XElement branchShape)
    {
        foreach (XElement container in branchShape.Elements())
        {
            string name = container.Name.LocalName;
            if (name.StartsWith("nv", StringComparison.Ordinal) && name.EndsWith("Pr", StringComparison.Ordinal))
            {
                return container.Elements().FirstOrDefault(static child => string.Equals(child.Name.LocalName, "cNvPr", StringComparison.Ordinal));
            }
        }

        return null;
    }

    // adec:decorative in the decorative extension of the extension list of p:cNvPr.
    private static XElement? FindDecorative(XElement cNvPr)
    {
        if (Child(cNvPr, A, "extLst") is not { } list)
        {
            return null;
        }

        foreach (XElement extension in list.Elements())
        {
            if (string.Equals(extension.Name.LocalName, "ext", StringComparison.Ordinal)
                && string.Equals((string?)extension.Attribute("uri"), NonVisualPropertiesReader.DecorativeUri, StringComparison.OrdinalIgnoreCase))
            {
                return extension.Elements(XNamespace.Get(Adec) + "decorative").FirstOrDefault();
            }
        }

        return null;
    }

    // The first child of an element with a local name in a namespace, Strict or Transitional.
    private static XElement? Child(XElement element, string namespaceUri, string localName)
    {
        foreach (XElement child in element.Elements())
        {
            if (string.Equals(child.Name.LocalName, localName, StringComparison.Ordinal)
                && string.Equals(OoxmlNamespaces.ToTransitional(child.Name.NamespaceName), namespaceUri, StringComparison.Ordinal))
            {
                return child;
            }
        }

        return null;
    }

    // An xsd:boolean, or null when absent or invalid.
    private static bool? ParseBoolean(string? value)
    {
        return value?.Trim() switch
        {
            "1" or "true" => true,
            "0" or "false" => false,
            _ => null,
        };
    }

    // A string attribute as the non-visual reader reads it: xstring escapes decoded, NUL replaced.
    private static string? Decode(string? value)
    {
        if (value is null)
        {
            return null;
        }

        string decoded = OoxmlValues.DecodeXstring(value).Value ?? value;
        return decoded.Contains('\0', StringComparison.Ordinal) ? decoded.Replace('\0', '\uFFFD') : decoded;
    }

    private static string Format(Length value, CoordinateType type)
    {
        Span<char> buffer = stackalloc char[32];
        _ = OoxmlValues.TryFormatCoordinate(value, type, buffer, out int written, out _);
        return buffer[..written].ToString();
    }

    private static string Format(Angle value)
    {
        Span<char> buffer = stackalloc char[32];
        _ = OoxmlValues.TryFormatAngle(value, AngleType.Angle, buffer, out int written, out _);
        return buffer[..written].ToString();
    }

    private static PreservedPayload? Current(ModelNode container, PreservedPayload payload)
    {
        int index = container.Preserved.IndexOf(payload);
        return index < 0 ? null : container.Preserved[index];
    }

    // A block that this writer writes: the shape, the block as XML, the SR-SHP-072 edits and whether there are others.
    private sealed record Decision(Shape Shape, XElement Element, BranchEdits Edits, bool OtherEdits)
    {
        // Whether the shape is not in the place of the block.
        public bool IsElsewhere { get; init; }
    }
}
