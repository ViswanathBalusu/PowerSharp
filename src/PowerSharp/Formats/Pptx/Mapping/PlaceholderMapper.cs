// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// What a <see cref="PlaceholderMapper"/> read keeps of a <c>p:ph</c> element besides the <see cref="Placeholder"/> value: the payloads that the element
/// had no model for and the order of its extension list, which <see cref="PlaceholderMapper.Write(PptxXmlWriter, string, Placeholder, PlaceholderPreservation, PreservedXmlEmitter)"/>
/// puts back (FR-PPTX-100 to FR-PPTX-104, SR-DOM-033).
/// </summary>
/// <param name="Payloads">
/// The payloads that the read recorded for the element, in the order they were recorded: its attributes that no mapper reads (<see cref="PreservedKind.Attribute"/>), its extensions
/// (<see cref="PreservedKind.Extension"/>) and its other content. They are also on the node that was the target of the recorder, which owns them in the model, so that the
/// inventory of preserved content and the planning of the emitter see them; the writer of that node must not write them a second time.
/// </param>
/// <param name="ExtensionLayout">The order of the <c>ext</c> elements of the extension list, or <see langword="null"/> when the element had none.</param>
internal readonly record struct PlaceholderPreservation(ImmutableArray<PreservedPayload> Payloads, ExtensionListLayout? ExtensionLayout)
{
    /// <summary>Gets the preservation of an element that was made in memory or had nothing to keep.</summary>
    public static PlaceholderPreservation None => new([], null);

    /// <summary>Gets a value indicating whether nothing was kept.</summary>
    public bool IsEmpty => Payloads.IsDefaultOrEmpty && ExtensionLayout is null;
}

/// <summary>
/// Reads and writes the placeholder marker of a shape, the <c>p:ph</c> element of <c>p:nvPr</c> (ECMA-376 part 1 section 19.3.1.36, <c>CT_Placeholder</c>; spec 07 section 4.6,
/// SR-DOM-030 to SR-DOM-033; the <c>p:nvPr</c> reader of chapter 09 calls it, SR-SHP-025).
/// </summary>
/// <remarks>
/// <para>
/// <b>Attributes.</b> <c>type</c> (<c>ST_PlaceholderType</c>, default <c>obj</c>), <c>orient</c> (<c>ST_Direction</c>, default <c>horz</c>), <c>sz</c> (<c>ST_PlaceholderSize</c>, default
/// <c>full</c>), <c>idx</c> (<c>xsd:unsignedInt</c>, default 0) and <c>hasCustomPrompt</c> (<c>xsd:boolean</c>, default false) map to the members of <see cref="Placeholder"/>.
/// An absent <c>type</c>, <c>orient</c> or <c>sz</c> reads as its default. An absent <c>idx</c> reads as <see langword="null"/>, which binds like 0 but is not 0 (SR-DOM-030); an
/// <c>idx</c> that is written, <c>idx="0"</c> included, is read as a value. A token that is not in the schema for <c>orient</c> or <c>sz</c>, an empty <c>type</c> and a value that
/// is not a number or a boolean read as the default and are reported with PS0410; a negative <c>idx</c> or one above 4294967295 is clamped and reported with PS0411.
/// </para>
/// <para>
/// <b>Type tokens.</b> The 16 tokens of the schema map one to one to <see cref="PlaceholderType"/>. Every other token, whatever its spelling, is read as
/// <see cref="PlaceholderType.Unknown"/> with the token kept in <see cref="Placeholder.TypeToken"/>, so that the extension type <c>cameo</c> of [MS-PPTX] 2.22 and a type that a later
/// edition adds read without a diagnostic and are written back as they were (SR-DOM-031, SR-DOM-033, FR-DOM-111). A token that differs only in case from one of the schema is not
/// one of them; it is kept the same way.
/// </para>
/// <para>
/// <b>Writing.</b> The attributes are written in schema order. <c>type</c>, <c>orient</c>, <c>sz</c> and <c>hasCustomPrompt</c> are left out when they hold their default, which is
/// how PowerPoint writes and which the model cannot tell from an explicit default; <c>idx</c> is written whenever <see cref="Placeholder.Index"/> has a value, because the model keeps
/// the difference between an absent and an explicit 0. A <see cref="PlaceholderType.Unknown"/> value that has no token writes no <c>type</c>. <c>hasCustomPrompt</c> is written as
/// <c>1</c> (SR-CORE-042).
/// </para>
/// <para>
/// <b>Preservation.</b> The element has no model node of its own, so what is kept of it goes to the node that is the target of the recorder when <c>Read</c> is called (the shape),
/// and <see cref="PlaceholderPreservation"/> lists which of the node's payloads came from this element. It holds the attributes of the element that nothing reads, in namespaces
/// that are ignorable or not and without a namespace (FR-PPTX-101); children other than <c>p:extLst</c>, which the schema does not allow (FR-PPTX-100); and the extensions of the
/// element's extension list, none of which the extension table lists under <c>p:ph</c>, in file order (FR-PPTX-102, FR-PPTX-104). The writer of the shape must pass the list back to
/// <c>Write</c> and leave the payloads of the list out of the attributes and extension list of its own elements.
/// </para>
/// <para>The mapper has no state and may be used by several threads; a reader, a writer and a recorder belong to one thread.</para>
/// </remarks>
internal static class PlaceholderMapper
{
    private const string PlaceholderElement = "ph";
    private const string TypeAttribute = "type";
    private const string OrientAttribute = "orient";
    private const string SizeAttribute = "sz";
    private const string IndexAttribute = "idx";
    private const string CustomPromptAttribute = "hasCustomPrompt";

    // The schema defaults of the attributes, which the writer leaves out.
    private const string DefaultType = "obj";
    private const string DefaultOrientation = "horz";
    private const string DefaultSize = "full";

    private static readonly PptxAttributeOrder s_order = new(TypeAttribute, OrientAttribute, SizeAttribute, IndexAttribute, CustomPromptAttribute);

    // The table without rows that the walk over the children of p:ph borrows for its bookkeeping of the reader position; the element has no child that a handler reads.
    private static readonly PptxElementHandlerTable s_noRows = new([]);

    // The owner that the extension list handler hands to the read and write delegates of its table rows; the table lists no extension under p:ph.
    private static readonly object s_extensionOwner = new();

    // PS0410 is owned by chapter 04 and is not among the generated descriptors of this assembly; the value reader declares its PS04xx codes the same way.
    private static readonly DiagnosticDescriptor s_invalidValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    /// <summary>
    /// Reads the <c>p:ph</c> element that the reader is on, without keeping what the element has beyond the marker: unknown attributes and children are dropped.
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the element. On return it is on the end tag of the element, or on its start tag when it is empty.</param>
    /// <returns>The marker.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public static Placeholder Read(PptxReadContext context, PptxPartReader reader)
    {
        return Read(context, reader, recorder: null, out _);
    }

    /// <summary>Reads the <c>p:ph</c> element that the reader is on and keeps what the element has beyond the marker (FR-PPTX-100 to FR-PPTX-104, SR-DOM-033).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the element. On return it is on the end tag of the element, or on its start tag when it is empty.</param>
    /// <param name="recorder">
    /// The recorder of the part, whose current target (the shape) receives the payloads; or <see langword="null"/> to drop them.
    /// </param>
    /// <param name="preservation">The payloads that the read recorded and the layout of the extension list, for <see cref="Write(PptxXmlWriter, string, Placeholder, PlaceholderPreservation, PreservedXmlEmitter)"/>.</param>
    /// <returns>The marker.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element, or <paramref name="recorder"/> does not record this reader.</exception>
    public static Placeholder Read(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder? recorder, out PlaceholderPreservation preservation)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of the p:ph element.", nameof(reader));
        }

        if (recorder is null)
        {
            preservation = PlaceholderPreservation.None;
            return ReadElement(context, reader, recorder: null, out _);
        }

        // The payloads that the read adds to the target are the ones of this element: they are appended in the order they are recorded.
        PreservedContent content = recorder.Target.Preserved;
        int before = content.Count;

        // A frame on the same node restarts the numbering of the children for this element, and gives the attributes that markup compatibility held for it to the node.
        using PreservedXmlRecorder.FrameScope frame = recorder.Enter(recorder.Target);
        Placeholder value = ReadElement(context, reader, recorder, out ExtensionListLayout? layout);

        ImmutableArray<PreservedPayload>.Builder payloads = ImmutableArray.CreateBuilder<PreservedPayload>(content.Count - before);
        for (int i = before; i < content.Count; i++)
        {
            payloads.Add(content[i]);
        }

        preservation = new PlaceholderPreservation(payloads.MoveToImmutable(), layout);
        return value;
    }

    /// <summary>Writes the <c>p:ph</c> element of a marker that has nothing preserved, with the defaults left out (SR-DOM-030 to SR-DOM-032).</summary>
    /// <param name="writer">The part writer, with the <c>p:nvPr</c> element open.</param>
    /// <param name="prefix">The prefix of the PresentationML namespace, which the root of the part declares.</param>
    /// <param name="placeholder">The marker.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="prefix"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The orientation or the size of the marker is not a member of its enumeration.</exception>
    public static void Write(PptxXmlWriter writer, string prefix, Placeholder placeholder)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(prefix);
        writer.StartElement(prefix, PlaceholderElement, s_order);
        WriteAttributes(writer, placeholder);
        writer.EndElement();
    }

    /// <summary>
    /// Writes the <c>p:ph</c> element of a marker with what its read preserved: the attributes behind the known ones, the other content, and the extension list in the order
    /// of the file (FR-PPTX-100 to FR-PPTX-104, SR-DOM-033).
    /// </summary>
    /// <param name="writer">The part writer, with the <c>p:nvPr</c> element open.</param>
    /// <param name="prefix">The prefix of the PresentationML namespace, which the root of the part declares.</param>
    /// <param name="placeholder">The marker.</param>
    /// <param name="preservation">What the read of the element kept; payloads that are no longer on their node are written all the same, so the caller drops them from the list when it removes them.</param>
    /// <param name="emitter">The emitter of the part, which has planned the payloads and whose root has been written.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="prefix"/> or <paramref name="emitter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The orientation or the size of the marker is not a member of its enumeration.</exception>
    /// <exception cref="InvalidOperationException">The emitter has not written its root, or a payload was not planned.</exception>
    public static void Write(PptxXmlWriter writer, string prefix, Placeholder placeholder, PlaceholderPreservation preservation, PreservedXmlEmitter emitter)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(emitter);
        ImmutableArray<PreservedPayload> payloads = preservation.Payloads.IsDefault ? [] : preservation.Payloads;

        writer.StartElement(prefix, PlaceholderElement, s_order);
        WriteAttributes(writer, placeholder);

        // The attributes that no mapper read go into the start tag, behind the known ones.
        foreach (PreservedPayload payload in payloads)
        {
            if (payload.Kind == PreservedKind.Attribute)
            {
                _ = emitter.WritePayload(writer.Writer, payload);
            }
        }

        // Content that is not an attribute or an extension; the schema allows only the extension list, so it is written in front of it.
        foreach (PreservedPayload payload in payloads)
        {
            if (payload.Kind is not (PreservedKind.Attribute or PreservedKind.Extension))
            {
                _ = emitter.WritePayload(writer.Writer, payload);
            }
        }

        _ = ExtensionListHandler.Default.Write(
            writer,
            prefix,
            PptxNames.PresentationMl,
            PlaceholderElement,
            s_extensionOwner,
            payloads,
            preservation.ExtensionLayout,
            emitter.WritePreserved);
        writer.EndElement();
    }

    // The known attributes in schema order, each left out when it holds its default.
    private static void WriteAttributes(PptxXmlWriter writer, Placeholder placeholder)
    {
        string typeToken = placeholder.TypeToken;
        if (typeToken.Length > 0)
        {
            writer.WriteAttribute(TypeAttribute, typeToken, omitWhen: DefaultType);
        }

        writer.WriteAttribute(OrientAttribute, PlaceholderTokens.ToToken(placeholder.Orientation), omitWhen: DefaultOrientation);
        writer.WriteAttribute(SizeAttribute, PlaceholderTokens.ToToken(placeholder.Size), omitWhen: DefaultSize);
        if (placeholder.Index is { } index)
        {
            writer.WriteInt64(IndexAttribute, index);
        }

        writer.WriteBoolean(CustomPromptAttribute, placeholder.HasCustomPrompt, omitWhen: false);
    }

    private static Placeholder ReadElement(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder? recorder, out ExtensionListLayout? layout)
    {
        bool isEmpty = reader.IsEmptyElement;
        Placeholder marker = ReadAttributes(context, reader);

        // The recorder keeps every attribute that is not one of the five and ends on the element.
        _ = recorder?.RecordUnknownAttributes(IsKnownAttribute);

        ExtensionListLayout? extensions = null;
        if (!isEmpty)
        {
            PptxUnhandledChildHandler? onChild = null;
            if (recorder is not null)
            {
                onChild = (in PptxUnhandledChild child, PptxPartReader childReader) =>
                {
                    if (extensions is null
                        && string.Equals(child.Namespace, PptxNames.PresentationMl, StringComparison.Ordinal)
                        && string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal))
                    {
                        extensions = ExtensionListHandler.Default.Read(context, childReader, recorder, PptxNames.PresentationMl, PlaceholderElement, s_extensionOwner);
                        return;
                    }

                    recorder.OnUnhandledChild(in child, childReader);
                };
            }

            _ = s_noRows.ReadChildren(context, reader, PartKind.Unknown, s_extensionOwner, onChild);
        }

        layout = extensions;
        return marker;
    }

    private static bool IsKnownAttribute(string namespaceUri, string localName)
    {
        return namespaceUri.Length == 0 && localName is TypeAttribute or OrientAttribute or SizeAttribute or IndexAttribute or CustomPromptAttribute;
    }

    // The five attributes of the element the reader is on; a missing one is its default, a faulty one too with PS0410 (or PS0411 for a value out of range).
    private static Placeholder ReadAttributes(PptxReadContext context, PptxPartReader reader)
    {
        var values = new PptxValueReader(context, reader);

        PlaceholderOrientation orientation = PlaceholderOrientation.Horizontal;
        if (reader.GetAttribute(OrientAttribute) is { } orientText && !PlaceholderTokens.TryParse(orientText, out orientation))
        {
            ReportInvalid(reader, OrientAttribute);
        }

        PlaceholderSize size = PlaceholderSize.Full;
        if (reader.GetAttribute(SizeAttribute) is { } sizeText && !PlaceholderTokens.TryParse(sizeText, out size))
        {
            ReportInvalid(reader, SizeAttribute);
        }

        uint? index = values.TryReadInteger(IndexAttribute, 0, uint.MaxValue, out long indexValue) ? (uint)indexValue : null;
        _ = values.TryReadBoolean(CustomPromptAttribute, out bool hasCustomPrompt);

        string? typeToken = reader.GetAttribute(TypeAttribute);
        if (typeToken is null)
        {
            return new Placeholder(PlaceholderType.Object, index, orientation, size, hasCustomPrompt);
        }

        if (typeToken.Length == 0)
        {
            ReportInvalid(reader, TypeAttribute);
            return new Placeholder(PlaceholderType.Object, index, orientation, size, hasCustomPrompt);
        }

        return Placeholder.FromTypeToken(typeToken, index, orientation, size, hasCustomPrompt);
    }

    private static void ReportInvalid(PptxPartReader reader, string attribute)
    {
        reader.Report(s_invalidValue, default, "p:ph/@" + attribute);
    }
}
