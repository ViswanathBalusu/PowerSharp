// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// Maps the comment authors part of the legacy comments (<c>/ppt/commentAuthors.xml</c>, <c>p:cmAuthorLst</c>, ECMA-376 Part 1 section 19.4.2) to the
/// <see cref="CommentAuthorCollection"/> of a presentation and back (spec 07 section 5.4, SR-DOM-040, SR-DOM-041; spec 21 sections 4.4 and 5.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> Each <c>p:cmAuthor</c> becomes a <see cref="CommentAuthor"/> with its <see cref="CommentAuthor.LegacyId"/> (<c>id</c>), <see cref="CommentAuthor.Name"/>
/// (<c>name</c>), <see cref="CommentAuthor.Initials"/> (<c>initials</c>), <see cref="CommentAuthor.ColorIndex"/> (<c>clrIdx</c>) and the declared
/// <c>lastIdx</c> of its legacy comment indexes (FR-DOM-169). The identity of the person, <see cref="CommentAuthor.UserId"/> and
/// <see cref="CommentAuthor.ProviderId"/>, is the <c>p15:presenceInfo</c> of the extension <c>{19B8F6BF-5375-455C-9EA6-DF929625EA0E}</c> of the author (SR-DOM-041,
/// [MS-PPTX] 2.2.10); an author without that extension has neither. The part does not hold the modern identifier of an author, so an author read here has no
/// <see cref="CommentAuthor.ModernId"/> until the modern authors part (<see cref="ModernAuthorsMapper"/>) or the storage conversion gives it one; the two parts of a
/// deck that holds both are not correlated (spec 07 is silent on how), so each of their authors is an author of its own.
/// </para>
/// <para>
/// <b>Repairs.</b> A missing attribute reads as 0 or as the empty string, with PS0410 (all five attributes are required by the schema). An <c>id</c> that is
/// missing, or that an earlier author of the presentation already has, is replaced by the next free legacy ID, with PS2109 for a repeated one; the comments of
/// the file that refer to the repeated ID refer to the first author that had it. A value outside <c>xsd:unsignedInt</c> is clamped, and a <c>clrIdx</c> beyond
/// <see cref="int.MaxValue"/> too, as <see cref="PptxValueReader"/> does everywhere.
/// </para>
/// <para>
/// <b>Preservation.</b> Attributes of <c>p:cmAuthorLst</c> and of <c>p:cmAuthor</c> that the schema does not have, child elements other than <c>p:cmAuthor</c>
/// and <c>p:extLst</c>, and extensions other than the presence information are kept as preserved payloads (FR-PPTX-100 to FR-PPTX-104). Those of an author are
/// on the author, with the unknown children of the author in front of its extension list and the extensions at <see cref="PreservedAnchor.ExtensionList"/>; those of the
/// list are on the node that the recorder was created for (the part-level node of the caller), with the gap of an unknown child counted in authors. The order
/// of the extensions of an author is kept for the write. The extra content of a presence-information extension (the schema allows one element in an extension)
/// and the attributes of <c>p15:presenceInfo</c> besides <c>userId</c> and <c>providerId</c> are dropped.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Write"/> writes the authors that have a legacy ID, in the order of the collection, with <c>lastIdx</c> from
/// <see cref="LegacyCommentIndex.LastIdx"/>, which the comment model keeps at the largest index used (FR-DOM-169); an author whose user ID or provider ID is set gets
/// the presence information (the one that is <see langword="null"/> is left out). Strings are written as <c>ST_Xstring</c> so that a character that XML forbids does
/// not fail the save.
/// </para>
/// </remarks>
internal static class LegacyCommentAuthorsMapper
{
    /// <summary>The URI of the extension that holds the presence information of a legacy author, upper case with braces ([MS-PPTX] 2.2.10).</summary>
    internal const string PresenceInfoUri = "{19B8F6BF-5375-455C-9EA6-DF929625EA0E}";

    private const string P = PptxNames.PresentationMl;
    private const string P15 = "http://schemas.microsoft.com/office/powerpoint/2012/main";
    private const string PrefixP = "p";
    private const string PrefixP15 = "p15";
    private const string CmAuthorLst = "cmAuthorLst";
    private const string CmAuthor = "cmAuthor";
    private const string PresenceInfo = "presenceInfo";
    private const string UserIdAttribute = "userId";
    private const string ProviderIdAttribute = "providerId";

    private static readonly PptxAttributeOrder s_authorOrder = new("id", "name", "initials", "lastIdx", "clrIdx");
    private static readonly PptxAttributeOrder s_presenceOrder = new(UserIdAttribute, ProviderIdAttribute);

    // The extension table of the part: the one row that this mapper owns, with its delegates. The shipped table of PptxExtensions lists the row as a placeholder
    // until the loader wires the mappers in; this table keeps the mapper complete and testable on its own.
    private static readonly PptxExtensionTable s_extensions = new(
    [
        new PptxExtensionRow(
            [new PptxExtensionParent(P, CmAuthor)],
            PresenceInfoUri,
            "p15:presenceInfo",
            P15,
            PptxExtensionStatus.Confirmed,
            "[MS-PPTX] 2.2.10",
            [7],
            ReadPresenceInfo,
            WritePresenceInfo,
            HasPresenceInfo),
    ]);

    private static readonly ExtensionListHandler s_extensionList = new(s_extensions);

    // The element hand-off table without rows: the children of the list and of an author are dispatched by the callbacks of the read state.
    private static readonly PptxElementHandlerTable s_noRows = new([]);

    // The order of the extensions of each author as read, for the write (FR-PPTX-104).
    private static readonly ConditionalWeakTable<CommentAuthor, ExtensionListLayout> s_layouts = new();

    /// <summary>Tells whether a presentation has an author that the legacy authors part would hold: one with a <see cref="CommentAuthor.LegacyId"/>.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns><see langword="true"/> when at least one author has a legacy ID.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static bool HasAuthors(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        foreach (CommentAuthor author in presentation.CommentAuthors)
        {
            if (author.LegacyId is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads the authors part into the comment authors of <paramref name="presentation"/> (SR-DOM-040, SR-DOM-041).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root element. On return it is on the end tag of the root, or on the root when it is empty.</param>
    /// <param name="presentation">The presentation whose <see cref="Presentation.CommentAuthors"/> receive the authors, in file order.</param>
    /// <param name="recorder">The recorder of the part, whose current target receives what belongs to the list itself; the authors get frames of their own.</param>
    /// <returns>The number of authors added.</returns>
    /// <remarks>A root element that is not <c>p:cmAuthorLst</c> is reported with PS2108 and nothing is read; the caller keeps the part as an unknown part.</remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static int Read(PptxReadContext context, PptxPartReader reader, Presentation presentation, PreservedXmlRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(recorder);

        while (reader.NodeType != XmlNodeType.Element)
        {
            if (!reader.Read())
            {
                return 0;
            }
        }

        if (!string.Equals(reader.NamespaceURI, P, StringComparison.Ordinal) || !string.Equals(reader.LocalName, CmAuthorLst, StringComparison.Ordinal))
        {
            reader.Report(DiagnosticDescriptors.UnexpectedRootElement);
            return 0;
        }

        // The list has no attribute in the schema: whatever is there is kept.
        _ = recorder.RecordUnknownAttributes(static (_, _) => false);
        var state = new ReadState(context, reader, presentation, recorder);
        _ = s_noRows.ReadChildren(context, reader, PartKind.CommentAuthors, presentation, state.OnListChild);
        return state.Count;
    }

    /// <summary>Writes the authors part (SR-DOM-040, SR-DOM-041): the root element and an author element for each author that has a legacy ID.</summary>
    /// <param name="writer">The writer of the part, whose root has not been started. It is completed.</param>
    /// <param name="emitter">The emitter of the part, which writes the preserved payloads and starts the root.</param>
    /// <param name="presentation">The presentation whose <see cref="Presentation.CommentAuthors"/> are written.</param>
    /// <param name="partNode">The node that holds what was preserved on the list itself (the target of the recorder of the read), or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="emitter"/> or <paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static void Write(PptxXmlWriter writer, PreservedXmlEmitter emitter, Presentation presentation, ModelNode? partNode = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(presentation);

        ImmutableArray<CommentAuthor>.Builder written = ImmutableArray.CreateBuilder<CommentAuthor>();
        bool presence = false;
        foreach (CommentAuthor author in presentation.CommentAuthors)
        {
            if (author.LegacyId is null)
            {
                continue;
            }

            written.Add(author);
            _ = emitter.Plan(author);
            presence |= HasPresenceInfo(author);
        }

        if (partNode is not null)
        {
            _ = emitter.Plan(partNode);
        }

        var namespaces = new NamespaceOrder(PrefixP, P);
        if (presence)
        {
            _ = namespaces.UseKnown(PrefixP15);
        }

        emitter.StartRoot(writer, CmAuthorLst, namespaces);
        if (partNode is not null)
        {
            _ = emitter.WriteAttributes(writer.Writer, partNode);
        }

        for (int i = 0; i < written.Count; i++)
        {
            if (partNode is not null)
            {
                _ = emitter.WriteGap(writer.Writer, partNode, i);
            }

            WriteAuthor(writer, emitter, written[i]);
        }

        if (partNode is not null)
        {
            _ = emitter.WriteGap(writer.Writer, partNode, written.Count);
        }

        writer.EndElement();
        writer.Complete();
    }

    private static void WriteAuthor(PptxXmlWriter writer, PreservedXmlEmitter emitter, CommentAuthor author)
    {
        writer.StartElement(PrefixP, CmAuthor, s_authorOrder);
        writer.WriteInt64("id", author.LegacyId!.Value);
        writer.WriteAttribute("name", OoxmlValues.EncodeXstring(author.Name));
        writer.WriteAttribute("initials", OoxmlValues.EncodeXstring(author.Initials));
        writer.WriteInt64("lastIdx", author.LegacyIndexes.LastIdx);
        writer.WriteInt32("clrIdx", author.ColorIndex);
        _ = emitter.WriteAttributes(writer.Writer, author);
        _ = emitter.WriteGap(writer.Writer, author, 0);
        _ = s_layouts.TryGetValue(author, out ExtensionListLayout? layout);
        _ = s_extensionList.Write(writer, PrefixP, P, CmAuthor, author, author.Preserved, layout, emitter.WritePreserved);
        writer.EndElement();
    }

    // The presence information is there when the author has a user ID or a provider ID.
    private static bool HasPresenceInfo(object owner)
    {
        var author = (CommentAuthor)owner;
        return author.UserId is not null || author.ProviderId is not null;
    }

    private static void WritePresenceInfo(PptxXmlWriter writer, object owner)
    {
        var author = (CommentAuthor)owner;
        writer.StartElement(PrefixP15, PresenceInfo, s_presenceOrder);
        if (author.UserId is { } userId)
        {
            writer.WriteAttribute(UserIdAttribute, OoxmlValues.EncodeXstring(userId));
        }

        if (author.ProviderId is { } providerId)
        {
            writer.WriteAttribute(ProviderIdAttribute, OoxmlValues.EncodeXstring(providerId));
        }

        writer.EndElement();
    }

    // The reader is on the start tag of the p:ext. Its first p15:presenceInfo gives the identity; anything else in the extension is not schema content and is dropped.
    private static void ReadPresenceInfo(PptxReadContext partContext, PptxPartReader part, object owner)
    {
        var author = (CommentAuthor)owner;
        using PptxPartReader reader = OfficeExtensionXml.Open(partContext, part, P15, out PptxReadContext context);
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        var values = new PptxValueReader(context, reader);
        bool taken = false;
        bool onNextNode = false;
        while (onNextNode || reader.Read())
        {
            onNextNode = false;
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (!taken
                && string.Equals(reader.NamespaceURI, P15, StringComparison.Ordinal)
                && string.Equals(reader.LocalName, PresenceInfo, StringComparison.Ordinal))
            {
                taken = true;
                author.UserId = values.TryReadString(UserIdAttribute, out string? userId) ? userId : null;
                author.ProviderId = values.TryReadString(ProviderIdAttribute, out string? providerId) ? providerId : null;
            }

            // The element is consumed with its content; the reader is then on the node after it, which the walk handles next.
            reader.Skip();
            onNextNode = true;
        }
    }

    // The state of one read of the part.
    private sealed class ReadState
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly Presentation _presentation;
        private readonly PreservedXmlRecorder _recorder;
        private readonly PptxValueReader _values;
        private CommentAuthor? _current;
        private bool _sawExtensionList;

        public ReadState(PptxReadContext context, PptxPartReader reader, Presentation presentation, PreservedXmlRecorder recorder)
        {
            _context = context;
            _reader = reader;
            _presentation = presentation;
            _recorder = recorder;
            _values = new PptxValueReader(context, reader);
        }

        public int Count { get; private set; }

        // A child of p:cmAuthorLst: an author is read, anything else is kept where it stands among the authors.
        public void OnListChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (string.Equals(child.Namespace, P, StringComparison.Ordinal) && string.Equals(child.LocalName, CmAuthor, StringComparison.Ordinal))
            {
                ReadAuthor();
                return;
            }

            _recorder.OnUnhandledChild(in child, reader);
        }

        private void ReadAuthor()
        {
            CommentAuthorCollection authors = _presentation.CommentAuthors;
            bool hasId = _values.TryReadInteger("id", 0, uint.MaxValue, out long id, required: true);
            _ = _values.TryReadString("name", out string? name, required: true);
            _ = _values.TryReadString("initials", out string? initials, required: true);
            _ = _values.TryReadInteger("lastIdx", 0, uint.MaxValue, out long lastIdx, required: true);
            _ = _values.TryReadInteger("clrIdx", 0, int.MaxValue, out long colorIndex, required: true);

            uint? legacyId = hasId ? (uint)id : null;
            if (legacyId is { } declared && authors.IsLegacyIdUsed(declared))
            {
                _reader.Report(DiagnosticDescriptors.IdListDuplicate);
                legacyId = null;
            }

            CommentAuthor author = authors.AddLoaded(name ?? string.Empty, initials ?? string.Empty, legacyId, modernId: null, userId: null, providerId: null, (int)colorIndex);
            if (legacyId is null)
            {
                _ = authors.EnsureLegacyId(author);
            }

            author.LegacyIndexes.DeclareLastIdx((uint)lastIdx);
            Count++;

            // The author owns what is preserved inside its element; its unknown children all stand in front of its extension list, so they share one gap.
            using (PreservedXmlRecorder.FrameScope frame = _recorder.Enter(author, static _ => 0))
            {
                _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0
                    && localName is "id" or "name" or "initials" or "lastIdx" or "clrIdx");
                _sawExtensionList = false;
                _current = author;
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.CommentAuthors, author, OnAuthorChild);
                _current = null;
            }

            if (author.HasPreserved)
            {
                _presentation.RegisterPreservedHolder(author);
            }
        }

        // A child of the author that is on its start tag: the first extension list goes to its handler, every other child to the recorder, in front of the list.
        private void OnAuthorChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            bool isList = !_sawExtensionList
                && string.Equals(child.Namespace, P, StringComparison.Ordinal)
                && string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal);
            if (!isList)
            {
                _recorder.OnUnhandledChild(in child, reader);
                return;
            }

            _sawExtensionList = true;
            CommentAuthor author = _current!;
            ExtensionListLayout layout = s_extensionList.Read(_context, reader, _recorder, P, CmAuthor, author);
            s_layouts.AddOrUpdate(author, layout);
        }
    }
}
