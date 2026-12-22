// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// Maps the authors part of the modern comments (<c>/ppt/authors.xml</c>, <c>p188:authorLst</c>, [MS-PPTX] 2.1.6 and 5.14) to the
/// <see cref="CommentAuthorCollection"/> of a presentation and back (spec 07 section 5.5, SR-DOM-050, SR-DOM-057; spec 21 section 4.4).
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> Each <c>p188:author</c> becomes a <see cref="CommentAuthor"/> with its <see cref="CommentAuthor.ModernId"/> (<c>id</c>, an <c>ST_Guid</c>),
/// <see cref="CommentAuthor.Name"/> (<c>name</c>), <see cref="CommentAuthor.Initials"/> (<c>initials</c>, the empty string when absent),
/// <see cref="CommentAuthor.UserId"/> (<c>userId</c>) and <see cref="CommentAuthor.ProviderId"/> (<c>providerId</c>); an absent <c>userId</c> or <c>providerId</c> reads as
/// <see langword="null"/>. The part holds neither the legacy identifier nor the color of an author: an author read here has no <see cref="CommentAuthor.LegacyId"/> until
/// the legacy authors part (<see cref="LegacyCommentAuthorsMapper"/>) or the storage conversion gives it one (the two parts of a deck that holds both are not
/// correlated; spec 07 is silent on how), and its <see cref="CommentAuthor.ColorIndex"/> is the number of authors before it, the rule of
/// <see cref="CommentAuthorCollection.Add"/>.
/// </para>
/// <para>
/// <b>GUIDs.</b> Identifiers are written in braces and in upper case (SR-DOM-057, <c>ST_Guid</c>) and read leniently, with or without braces and in either case. An
/// <c>id</c> that is missing or invalid (PS0410, PS0415) or that an earlier GUID of the presentation already has (PS2109) is replaced by the next deterministic GUID of
/// the presentation (spec 07 section 6.10); a modern comment that refers to the repeated GUID refers to the first author that had it.
/// </para>
/// <para>
/// <b>Preservation.</b> Attributes of <c>p188:authorLst</c> and <c>p188:author</c> that the schema does not have, and child elements other than <c>p188:author</c> and
/// <c>p188:extLst</c>, are kept as preserved payloads (FR-PPTX-100, FR-PPTX-101). The extension list of an author, <c>p188:extLst</c>, holds <c>ext</c> elements that
/// are in the PresentationML namespace in files of Microsoft 365 (the list type is the one of PresentationML) and, in some producers, in the namespace of the list; the
/// mapper takes both. No extension of an author is modelled, so every <c>ext</c> is kept raw at <see cref="PreservedAnchor.ExtensionList"/> in file order, and an element
/// of the list that is not an <c>ext</c> is dropped, as the extension list handler of the other parts does. The list is written back as <c>p188:extLst</c>.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Write"/> writes the authors that have a modern ID, in the order of the collection. <c>initials</c> is left out when empty.
/// A <see langword="null"/> <c>userId</c> is written as the name and a <see langword="null"/> <c>providerId</c> as <c>None</c>. Strings are written as <c>ST_Xstring</c> so that a character that XML forbids does not fail the
/// save.
/// </para>
/// </remarks>
internal static class ModernAuthorsMapper
{
    private const string P188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
    private const string PrefixP188 = "p188";
    private const string AuthorList = "authorLst";
    private const string Author = "author";

    private static readonly PptxAttributeOrder s_authorOrder = new("id", "name", "initials", "userId", "providerId");

    // The children of an author and of its extension list are dispatched by the callbacks of the read state.
    private static readonly PptxElementHandlerTable s_noRows = new([]);

    /// <summary>Tells whether a presentation has an author that the modern authors part would hold: one with a <see cref="CommentAuthor.ModernId"/>.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns><see langword="true"/> when at least one author has a modern ID.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static bool HasAuthors(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        foreach (CommentAuthor author in presentation.CommentAuthors)
        {
            if (author.ModernId is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads the authors part into the comment authors of <paramref name="presentation"/> (SR-DOM-050).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root element. On return it is on the end tag of the root, or on the root when it is empty.</param>
    /// <param name="presentation">The presentation whose <see cref="Presentation.CommentAuthors"/> receive the authors, in file order.</param>
    /// <param name="recorder">The recorder of the part, whose current target receives what belongs to the list itself; the authors get frames of their own.</param>
    /// <returns>The number of authors added.</returns>
    /// <remarks>A root element that is not <c>p188:authorLst</c> is reported with PS2108 and nothing is read; the caller keeps the part as an unknown part.</remarks>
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

        if (!string.Equals(reader.NamespaceURI, P188, StringComparison.Ordinal) || !string.Equals(reader.LocalName, AuthorList, StringComparison.Ordinal))
        {
            reader.Report(DiagnosticDescriptors.UnexpectedRootElement);
            return 0;
        }

        // The list has no attribute in the schema: whatever is there is kept.
        _ = recorder.RecordUnknownAttributes(static (_, _) => false);
        var state = new ReadState(context, reader, presentation, recorder);
        _ = s_noRows.ReadChildren(context, reader, PartKind.ModernAuthors, presentation, state.OnListChild);
        return state.Count;
    }

    /// <summary>Writes the authors part (SR-DOM-050, SR-DOM-057): the root element and an author element for each author that has a modern ID.</summary>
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
        foreach (CommentAuthor author in presentation.CommentAuthors)
        {
            if (author.ModernId is not null)
            {
                written.Add(author);
                _ = emitter.Plan(author);
            }
        }

        if (partNode is not null)
        {
            _ = emitter.Plan(partNode);
        }

        emitter.StartRoot(writer, AuthorList, new NamespaceOrder(PrefixP188, P188));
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
        writer.StartElement(PrefixP188, Author, s_authorOrder);
        writer.WriteGuid("id", author.ModernId!.Value);
        writer.WriteAttribute("name", OoxmlValues.EncodeXstring(author.Name));
        writer.WriteAttribute("initials", OoxmlValues.EncodeXstring(author.Initials), omitWhen: string.Empty);
        // PowerPoint 16.0 build 20625 refuses to open a file with an author without one of the two.
        writer.WriteAttribute("userId", OoxmlValues.EncodeXstring(author.UserId ?? author.Name));
        writer.WriteAttribute("providerId", OoxmlValues.EncodeXstring(author.ProviderId ?? CommentAuthor.DefaultProviderId));

        _ = emitter.WriteAttributes(writer.Writer, author);
        _ = emitter.WriteGap(writer.Writer, author, 0);
        if (HasWrittenExtensions(author))
        {
            writer.StartElement(PrefixP188, PptxNames.ExtLst);
            _ = emitter.WriteExtensions(writer.Writer, author);
            writer.EndElement();
        }

        writer.EndElement();
    }

    // Whether the author keeps an extension that the emitter writes (OOXML text).
    private static bool HasWrittenExtensions(CommentAuthor author)
    {
        if (!author.HasPreserved)
        {
            return false;
        }

        foreach (PreservedPayload payload in author.Preserved.GetOfKind(PreservedAnchorKind.ExtensionList))
        {
            if (payload.Format == PreservedFormat.Ooxml && payload.Text is not null)
            {
                return true;
            }
        }

        return false;
    }

    // The state of one read of the part.
    private sealed class ReadState
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly Presentation _presentation;
        private readonly PreservedXmlRecorder _recorder;
        private readonly PptxValueReader _values;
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

        // A child of p188:authorLst: an author is read, anything else is kept where it stands among the authors.
        public void OnListChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (string.Equals(child.Namespace, P188, StringComparison.Ordinal) && string.Equals(child.LocalName, Author, StringComparison.Ordinal))
            {
                ReadAuthor();
                return;
            }

            _recorder.OnUnhandledChild(in child, reader);
        }

        private void ReadAuthor()
        {
            CommentAuthorCollection authors = _presentation.CommentAuthors;
            bool hasId = _values.TryReadGuid("id", out Guid id, required: true);
            _ = _values.TryReadString("name", out string? name, required: true);
            _ = _values.TryReadString("initials", out string? initials);
            string? userId = _values.TryReadString("userId", out string? readUserId) ? readUserId : null;
            string? providerId = _values.TryReadString("providerId", out string? readProviderId) ? readProviderId : null;

            Guid? modernId = hasId ? id : null;
            if (modernId is { } declared && authors.IsModernIdUsed(declared))
            {
                _reader.Report(DiagnosticDescriptors.IdListDuplicate);
                modernId = null;
            }

            CommentAuthor author = authors.AddLoaded(name ?? string.Empty, initials ?? string.Empty, legacyId: null, modernId, userId, providerId, authors.Count);
            if (modernId is null)
            {
                _ = authors.EnsureModernId(author);
            }

            Count++;

            // The author owns what is preserved inside its element; its unknown children all stand in front of its extension list, so they share one gap.
            using (PreservedXmlRecorder.FrameScope frame = _recorder.Enter(author, static _ => 0))
            {
                _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0
                    && localName is "id" or "name" or "initials" or "userId" or "providerId");
                _sawExtensionList = false;
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.ModernAuthors, author, OnAuthorChild);
            }

            if (author.HasPreserved)
            {
                _presentation.RegisterPreservedHolder(author);
            }
        }

        // A child of the author that is on its start tag: the first extension list is walked, every other child goes to the recorder, in front of the list.
        private void OnAuthorChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            bool isList = !_sawExtensionList
                && string.Equals(child.Namespace, P188, StringComparison.Ordinal)
                && string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal);
            if (!isList)
            {
                _recorder.OnUnhandledChild(in child, reader);
                return;
            }

            _sawExtensionList = true;
            _ = s_noRows.ReadChildren(_context, reader, PartKind.ModernAuthors, this, OnExtensionListChild);
        }

        // A child of the extension list: an ext, in either namespace, is kept raw; anything else is not content of the schema and is dropped.
        private void OnExtensionListChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (string.Equals(child.LocalName, PptxNames.Ext, StringComparison.Ordinal)
                && (string.Equals(child.Namespace, PptxNames.PresentationMl, StringComparison.Ordinal) || string.Equals(child.Namespace, P188, StringComparison.Ordinal)))
            {
                _ = _recorder.RecordExtension();
            }
        }
    }
}
