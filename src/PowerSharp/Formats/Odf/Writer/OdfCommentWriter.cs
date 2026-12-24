// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// Writes the comments of a slide as <c>office:annotation</c> children of its <c>draw:page</c> (spec 23 FR-ODP-388, the reverse of FR-ODP-323).
/// </summary>
/// <remarks>
/// <para>
/// <b>Annotation.</b> Each comment is one <c>office:annotation</c> with <c>svg:x</c> and <c>svg:y</c> from its position (omitted when it has none),
/// <c>dc:creator</c> (the author's name), <c>dc:date</c> (the creation time with the offset it has, <c>Z</c> for UTC; omitted when the file has none),
/// <c>meta:creator-initials</c> (ODF 1.3: the target profile drops it for ODF 1.2 and records the omission) and one <c>text:p</c> per line of the text
/// (a text without line breaks is one paragraph, an empty one an empty paragraph). The annotations come in the order of the comments, each followed by
/// its replies.
/// </para>
/// <para>
/// <b>Replies.</b> With <see cref="OdfExtensions.LibreOffice"/> a comment that has replies carries <c>office:name</c> <c>__Annotation__&lt;n&gt;</c> (n is
/// the ref number) and each reply is an annotation of its own with <c>loext:parent-name</c> naming that comment (spec gap: the specification names no
/// attribute for reply links; these are the ones the LibreOffice extension uses). A resolved or closed modern comment also gets <c>loext:resolved</c>
/// <c>true</c>. Without the extension a reply is flattened: it is written as a top-level annotation after its parent, at its own position or, when it has
/// none, at the position of the parent, and PS2353 is reported (once as a diagnostic and once per reply as an omission of the target profile under the
/// key <c>comment.reply</c>).
/// </para>
/// <para>
/// <b>Not written.</b> The anchor of a modern comment, its title, due and start dates, assignee and completion have no ODF form and are dropped; the
/// user and provider IDs of the author are personal data that ODF does not carry. The text is plain text: the rich body of a modern comment is not
/// written. The seam to a slide is <see cref="ForSlide"/>: the page writer calls the callback of a <see cref="PageShapes"/> element among the shapes of
/// the slide, and the annotations belong before the first shape. The writer is not thread-safe: it belongs to one save.
/// </para>
/// </remarks>
internal sealed class OdfCommentWriter
{
    private const string FlattenedKey = "odf.comments.flattened";
    private const string ReplyFeature = "comment.reply";
    private const string AnnotationNamePrefix = "__Annotation__";

    private readonly OdfTargetProfile _profile;
    private readonly OperationScope _scope;

    /// <summary>Initializes a writer for one save.</summary>
    /// <param name="profile">The target profile: it decides the reply links, drops what the edition does not have and receives the omissions.</param>
    /// <param name="scope">The operation scope that receives the diagnostics.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfCommentWriter(OdfTargetProfile profile, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(scope);
        _profile = profile;
        _scope = scope;
        Losses = new OdfSaveLosses(scope);
    }

    /// <summary>Gets what receives the losses of the save: the diagnostics, unless the save is planned.</summary>
    internal OdfSaveLosses Losses { get; init; }

    /// <summary>Makes the element of a slide's shapes that writes its comments, to be put first among <see cref="PageSource.Elements"/>.</summary>
    /// <param name="comments">The top-level comments of the slide with their replies, as <see cref="Slide.Comments"/> lists them.</param>
    /// <returns>The element; the page writer calls it once, while the slide is added.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="comments"/> is <see langword="null"/>.</exception>
    public PageShapes ForSlide(IReadOnlyList<Comment> comments)
    {
        ArgumentNullException.ThrowIfNull(comments);
        return new PageShapes((xml, _) => Write(xml, comments));
    }

    /// <summary>Writes the comments as <c>office:annotation</c> elements, the next children of the element the writer is in.</summary>
    /// <param name="xml">The writer of <c>content.xml</c>, positioned in <c>draw:page</c>.</param>
    /// <param name="comments">The top-level comments with their replies.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void Write(XmlWriter xml, IReadOnlyList<Comment> comments)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(comments);
        bool linked = _profile.WritesLibreOfficeExtensions;
        foreach (Comment comment in comments)
        {
            ArgumentNullException.ThrowIfNull(comment, nameof(comments));
            _scope.Cancellation.ThrowIfCancellationRequested();
            IReadOnlyList<Comment> replies = comment.Replies;
            string? name = linked && replies.Count > 0 ? AnnotationNamePrefix + comment.RefNumber.ToString(CultureInfo.InvariantCulture) : null;
            WriteAnnotation(xml, comment, name, parentName: null, comment.Position);
            foreach (Comment reply in replies)
            {
                if (linked)
                {
                    WriteAnnotation(xml, reply, null, name, reply.Position);
                }
                else
                {
                    Losses.Report(DiagnosticDescriptors.CommentThreadsFlattened, FlattenedKey);
                    _profile.Omit("PS2353", ReplyFeature);
                    WriteAnnotation(xml, reply, null, null, reply.Position ?? comment.Position);
                }
            }
        }
    }

    private void WriteAnnotation(XmlWriter xml, Comment comment, string? name, string? parentName, Point2D? position)
    {
        MasterPageWriter.Start(xml, OdfNamespace.Office, "annotation");
        if (name is not null)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Office, "name", name);
        }

        if (position is { } at)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Svg, "x", OdfLength.Format(at.X));
            MasterPageWriter.Attribute(xml, OdfNamespace.Svg, "y", OdfLength.Format(at.Y));
        }

        if (_profile.WritesLibreOfficeExtensions)
        {
            if (parentName is not null)
            {
                MasterPageWriter.Attribute(xml, OdfNamespace.Loext, "parent-name", parentName);
            }

            if (comment.Status is CommentStatus.Resolved or CommentStatus.Closed)
            {
                MasterPageWriter.Attribute(xml, OdfNamespace.Loext, "resolved", OdfBoolean.Format(true));
            }
        }

        string author = OdfMetaWriter.XmlSafe(comment.Author.Name);
        if (author.Length > 0)
        {
            WriteText(xml, OdfNamespace.Dc, "creator", author);
        }

        if (comment.Created is { } created)
        {
            WriteText(xml, OdfNamespace.Dc, "date", OdfMetaWriter.FormatDateTime(created));
        }

        string initials = OdfMetaWriter.XmlSafe(comment.Author.Initials);
        if (initials.Length > 0 && _profile.Allows(OdfNamespaces.MetaUri, "creator-initials", isElement: true))
        {
            WriteText(xml, OdfNamespace.Meta, "creator-initials", initials);
        }

        MasterPageWriter.WritePrompt(xml, comment.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'), inList: false);
        xml.WriteEndElement();
    }

    private static void WriteText(XmlWriter xml, OdfNamespace ns, string localName, string text)
    {
        MasterPageWriter.Start(xml, ns, localName);
        xml.WriteString(text);
        xml.WriteEndElement();
    }
}
