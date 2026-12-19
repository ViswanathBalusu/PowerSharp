// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// What the read of a <c>p:hf</c> element keeps beside the <see cref="HeaderFooterFlags"/> of the page, for the save of the part (spec 07 SR-DOM-026, spec 21
/// section 5.3): which of the four attributes the file declared, the unknown attributes and the extension list of the element, which the page holds as preserved
/// payloads, and the order of the extensions. A page without a <c>p:hf</c> has no layout of it.
/// </summary>
internal sealed class HeaderFooterLayout
{
    internal HeaderFooterLayout(
        HeaderFooterFlags flags,
        int declared,
        ImmutableArray<PreservedPayload> attributes,
        ImmutableArray<PreservedPayload> extensions,
        ExtensionListLayout? extensionList)
    {
        Flags = flags;
        Declared = declared;
        Attributes = attributes.IsDefault ? [] : attributes;
        Extensions = extensions.IsDefault ? [] : extensions;
        ExtensionList = extensionList;
    }

    /// <summary>Gets the flags as the file declared them, with the schema default for every attribute it left out.</summary>
    public HeaderFooterFlags Flags { get; }

    /// <summary>Gets the attributes that the file declared, as a combination of the bits of <see cref="HeaderFooterMapper"/>.</summary>
    public int Declared { get; }

    /// <summary>Gets the payloads at the <see cref="PreservedAnchor.Attributes"/> anchor of the page that were attributes of <c>p:hf</c>; the others belong to the root or to <c>p:cSld</c>.</summary>
    public ImmutableArray<PreservedPayload> Attributes { get; }

    /// <summary>Gets the payloads at the <see cref="PreservedAnchor.ExtensionList"/> anchor of the page that were extensions of the <c>p:extLst</c> of <c>p:hf</c>.</summary>
    public ImmutableArray<PreservedPayload> Extensions { get; }

    /// <summary>Gets the layout of the <c>p:extLst</c> of <c>p:hf</c>, or <see langword="null"/> when the element had none.</summary>
    public ExtensionListLayout? ExtensionList { get; }

    /// <summary>Returns whether an attribute payload of the page was an attribute of <c>p:hf</c>.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> for an attribute of <c>p:hf</c>.</returns>
    public bool IsAttribute(PreservedPayload payload)
    {
        return Contains(Attributes, payload);
    }

    /// <summary>Returns whether an extension payload of the page was an extension of the <c>p:extLst</c> of <c>p:hf</c>.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> for an extension of <c>p:hf</c>.</returns>
    public bool IsExtension(PreservedPayload payload)
    {
        return Contains(Extensions, payload);
    }

    private static bool Contains(ImmutableArray<PreservedPayload> payloads, PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        foreach (PreservedPayload candidate in payloads)
        {
            if (candidate.IsSameEntryAs(payload))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Reads and writes <c>p:hf</c>, the header and footer flags of the layout, the slide master, the notes master and the handout master (spec 07 SR-DOM-026, FR-DOM-120,
/// section 4.7; spec 21 FR-PPTX-133, FR-PPTX-134, FR-PPTX-136, SR-PPTX-031 to SR-PPTX-033), into <c>SlideLayout.HeaderFooter</c> and its three siblings.
/// <see cref="Parts.CommonSlideDataMapper"/> calls it at the place of the element in the root of the part, as it does for <c>p:bg</c>; the row of <c>p:hf</c> in the
/// element hand-off table stays a placeholder because a delegate of the table has no recorder to keep what the model does not hold.
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> A page without the element holds <see langword="null"/>; an element holds a <see cref="HeaderFooterFlags"/> whose <c>sldNum</c>, <c>hdr</c>, <c>ftr</c> and
/// <c>dt</c> default to <see langword="true"/> when the attribute is missing, so that an empty element (all items on) and a partial one (<c>hdr="0"</c>) read differently from each
/// other and from an absent one. An attribute that is not a boolean is reported with PS0414 and reads as its default. Writing a page with <see langword="null"/> flags writes no
/// element. An attribute that is <see langword="false"/> is always written; one that is <see langword="true"/> is written only when the file declared it and the flags still
/// hold the value that was read, so that a page the program did not edit is written as it was read (<c>ftr="1"</c> stays) and a new element is as short as PowerPoint writes it.
/// </para>
/// <para>
/// <b>What the file holds beyond the model.</b> The element's attributes in other namespaces and its <c>mc:MustUnderstand</c> are preserved on the page at its
/// <see cref="PreservedAnchor.Attributes"/> anchor, its <c>p:extLst</c> through the extension list handler at the <see cref="PreservedAnchor.ExtensionList"/> anchor, and
/// children that the schema does not have in the gap behind the last child of the root of the schema (<see cref="PageSchema.EndGap"/> plus one), which is written inside the
/// element in front of its extension list. <see cref="HeaderFooterLayout"/> records which of the payloads of the page belong to <c>p:hf</c>, as
/// <see cref="PagePartLayout"/> does for <c>p:cSld</c>. When the flags are set to <see langword="null"/> the element is not written and neither is that content.
/// </para>
/// </remarks>
internal static class HeaderFooterMapper
{
    /// <summary>The bit of <see cref="HeaderFooterLayout.Declared"/> for <c>sldNum</c>.</summary>
    internal const int SlideNumberBit = 1;

    /// <summary>The bit of <see cref="HeaderFooterLayout.Declared"/> for <c>hdr</c>.</summary>
    internal const int HeaderBit = 2;

    /// <summary>The bit of <see cref="HeaderFooterLayout.Declared"/> for <c>ftr</c>.</summary>
    internal const int FooterBit = 4;

    /// <summary>The bit of <see cref="HeaderFooterLayout.Declared"/> for <c>dt</c>.</summary>
    internal const int DateTimeBit = 8;

    private const string SlideNumberAttribute = "sldNum";
    private const string HeaderAttribute = "hdr";
    private const string FooterAttribute = "ftr";
    private const string DateTimeAttribute = "dt";

    private static readonly PptxAttributeOrder s_attributes = new(SlideNumberAttribute, HeaderAttribute, FooterAttribute, DateTimeAttribute);

    // The children of p:hf are all dispatched through the walk, which maps the first extension list and gives the others to the preserver.
    private static readonly PptxElementHandlerTable s_noRows = new([]);

    private static readonly Func<string, string, bool> s_isFlagAttribute = static (namespaceUri, localName) =>
        namespaceUri.Length == 0
        && (string.Equals(localName, SlideNumberAttribute, StringComparison.Ordinal)
            || string.Equals(localName, HeaderAttribute, StringComparison.Ordinal)
            || string.Equals(localName, FooterAttribute, StringComparison.Ordinal)
            || string.Equals(localName, DateTimeAttribute, StringComparison.Ordinal));

    /// <summary>Returns whether a page kind has a <c>p:hf</c> element: layouts, slide masters, the notes master and the handout master.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> for the four kinds.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    internal static bool HasElement(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page is SlideMaster or SlideLayout or NotesMaster or HandoutMaster;
    }

    /// <summary>Gets the flags of a page.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The flags, or <see langword="null"/> for a page without a <c>p:hf</c> and for a page of a kind that has none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    internal static HeaderFooterFlags? GetFlags(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page switch
        {
            SlideLayout layout => layout.HeaderFooter,
            SlideMaster master => master.HeaderFooter,
            NotesMaster notes => notes.HeaderFooter,
            HandoutMaster handout => handout.HeaderFooter,
            _ => null,
        };
    }

    /// <summary>Sets the flags of a page; a page of a kind without a <c>p:hf</c> ignores them.</summary>
    /// <param name="page">The page.</param>
    /// <param name="flags">The flags, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    internal static void SetFlags(SlideBase page, HeaderFooterFlags? flags)
    {
        ArgumentNullException.ThrowIfNull(page);
        switch (page)
        {
            case SlideLayout layout:
                layout.HeaderFooter = flags;
                break;
            case SlideMaster master:
                master.HeaderFooter = flags;
                break;
            case NotesMaster notes:
                notes.HeaderFooter = flags;
                break;
            case HandoutMaster handout:
                handout.HeaderFooter = flags;
                break;
            default:
                break;
        }
    }

    /// <summary>Reads the <c>p:hf</c> element that the reader is on into the flags of the page (SR-DOM-026).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of <c>p:hf</c>. On return it is on the end tag of the element, or on its start tag when it is empty.</param>
    /// <param name="page">The page; it must have a <c>p:hf</c> (<see cref="HasElement"/>).</param>
    /// <param name="kind">The kind of the part.</param>
    /// <param name="recorder">The recorder of the part, which keeps what the model does not hold on the page.</param>
    /// <param name="extensions">The extension list handler.</param>
    /// <param name="unknownChild">Keeps a child of the element that the schema does not have (the callback of the preserver of the part).</param>
    /// <param name="unknownChildGap">The gap of the page at which those children are kept.</param>
    /// <returns>What the save needs besides the flags.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static HeaderFooterLayout Read(
        PptxReadContext context,
        PptxPartReader reader,
        SlideBase page,
        PartKind kind,
        PreservedXmlRecorder recorder,
        ExtensionListHandler extensions,
        PptxUnhandledChildHandler unknownChild,
        int unknownChildGap)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentNullException.ThrowIfNull(extensions);
        ArgumentNullException.ThrowIfNull(unknownChild);
        var values = new PptxValueReader(context, reader);
        int declared = 0;
        bool slideNumber = ReadFlag(values, SlideNumberAttribute, SlideNumberBit, ref declared);
        bool header = ReadFlag(values, HeaderAttribute, HeaderBit, ref declared);
        bool footer = ReadFlag(values, FooterAttribute, FooterBit, ref declared);
        bool dateTime = ReadFlag(values, DateTimeAttribute, DateTimeBit, ref declared);
        var flags = new HeaderFooterFlags(slideNumber, header, footer, dateTime);
        SetFlags(page, flags);

        ImmutableArray<PreservedPayload> attributesBefore = [.. page.Preserved.GetOfKind(PreservedAnchorKind.Attributes)];
        ImmutableArray<PreservedPayload> extensionsBefore = [.. page.Preserved.GetOfKind(PreservedAnchorKind.ExtensionList)];
        var walk = new Walk(context, recorder, extensions, unknownChild, page);
        using (recorder.Enter(page, _ => unknownChildGap))
        {
            _ = recorder.RecordUnknownAttributes(s_isFlagAttribute);
            _ = s_noRows.ReadChildren(context, reader, kind, page, walk.OnChild);
        }

        return new HeaderFooterLayout(
            flags,
            declared,
            Added(page.Preserved.GetOfKind(PreservedAnchorKind.Attributes), attributesBefore),
            Added(page.Preserved.GetOfKind(PreservedAnchorKind.ExtensionList), extensionsBefore),
            walk.ExtensionList);
    }

    /// <summary>
    /// Writes the flags of a page as <c>p:hf</c>, or nothing when they are <see langword="null"/> (SR-DOM-026). The writer is in the content of the root of the part, after the
    /// payloads of the gap in front of the element.
    /// </summary>
    /// <param name="session">The write of the part.</param>
    /// <param name="page">The page.</param>
    /// <param name="layout">What the read of the part kept, or <see langword="null"/> for a page that was not read from a file or had no element.</param>
    /// <param name="unknownChildGap">The gap in which the read kept the children that the schema does not have.</param>
    /// <returns><see langword="true"/> when the element was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="session"/> or <paramref name="page"/> is <see langword="null"/>.</exception>
    internal static bool Write(PageWriteSession session, SlideBase page, HeaderFooterLayout? layout, int unknownChildGap)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(page);
        if (GetFlags(page) is not { } flags)
        {
            return false;
        }

        PptxXmlWriter writer = session.Writer;
        writer.StartElement("p", PptxNames.Hf, s_attributes);
        WriteFlag(writer, SlideNumberAttribute, flags.SlideNumber, layout, SlideNumberBit, layout?.Flags.SlideNumber);
        WriteFlag(writer, HeaderAttribute, flags.Header, layout, HeaderBit, layout?.Flags.Header);
        WriteFlag(writer, FooterAttribute, flags.Footer, layout, FooterBit, layout?.Flags.Footer);
        WriteFlag(writer, DateTimeAttribute, flags.DateTime, layout, DateTimeBit, layout?.Flags.DateTime);
        _ = session.Emitter.WriteAttributes(writer.Writer, page, payload => layout is not null && layout.IsAttribute(payload));
        _ = session.WriteGap(page, unknownChildGap);
        _ = session.Extensions.Write(
            writer,
            "p",
            PptxNames.PresentationMl,
            PptxNames.Hf,
            page,
            Extensions(page, layout),
            layout?.ExtensionList,
            session.Emitter.WritePreserved);
        writer.EndElement();
        return true;
    }

    // The extensions of the page that belong to the p:extLst of p:hf.
    private static IEnumerable<PreservedPayload> Extensions(SlideBase page, HeaderFooterLayout? layout)
    {
        if (layout is null)
        {
            yield break;
        }

        foreach (PreservedPayload payload in page.Preserved.GetOfKind(PreservedAnchorKind.ExtensionList))
        {
            if (layout.IsExtension(payload))
            {
                yield return payload;
            }
        }
    }

    // A false value is written; a true one only when the file declared it and the flag still holds the value that was read.
    private static void WriteFlag(PptxXmlWriter writer, string name, bool value, HeaderFooterLayout? layout, int bit, bool? readValue)
    {
        bool declaredTrue = value && layout is not null && (layout.Declared & bit) != 0 && readValue == true;
        writer.WriteBoolean(name, value, declaredTrue ? null : true);
    }

    private static bool ReadFlag(PptxValueReader values, string attribute, int bit, ref int declared)
    {
        if (values.TryReadBoolean(attribute, out bool value))
        {
            declared |= bit;
            return value;
        }

        // Missing, or not a boolean (PS0414 was reported): the schema default.
        return true;
    }

    // The payloads that the read added to the page, in order.
    private static ImmutableArray<PreservedPayload> Added(IReadOnlyList<PreservedPayload> now, ImmutableArray<PreservedPayload> before)
    {
        ImmutableArray<PreservedPayload>.Builder added = ImmutableArray.CreateBuilder<PreservedPayload>();
        foreach (PreservedPayload payload in now)
        {
            bool known = false;
            foreach (PreservedPayload old in before)
            {
                if (old.IsSameEntryAs(payload))
                {
                    known = true;
                    break;
                }
            }

            if (!known)
            {
                added.Add(payload);
            }
        }

        return added.ToImmutable();
    }

    // The walk over the children of p:hf.
    private sealed class Walk
    {
        private readonly PptxReadContext _context;
        private readonly PreservedXmlRecorder _recorder;
        private readonly ExtensionListHandler _extensions;
        private readonly PptxUnhandledChildHandler _unknownChild;
        private readonly SlideBase _page;

        public Walk(PptxReadContext context, PreservedXmlRecorder recorder, ExtensionListHandler extensions, PptxUnhandledChildHandler unknownChild, SlideBase page)
        {
            _context = context;
            _recorder = recorder;
            _extensions = extensions;
            _unknownChild = unknownChild;
            _page = page;
        }

        public ExtensionListLayout? ExtensionList { get; private set; }

        public void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (ExtensionList is null
                && string.Equals(child.Namespace, PptxNames.PresentationMl, StringComparison.Ordinal)
                && string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal))
            {
                ExtensionList = _extensions.Read(_context, reader, _recorder, PptxNames.PresentationMl, PptxNames.Hf, _page);
                return;
            }

            // A second extension list and elements that CT_HeaderFooter does not have.
            _unknownChild(in child, reader);
        }
    }
}
