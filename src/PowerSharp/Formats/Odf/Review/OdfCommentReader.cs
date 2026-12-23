// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Review;

/// <summary>An annotation of a page as it was read, before its slide is in the presentation.</summary>
internal sealed class OdfAnnotation
{
    /// <summary>Gets or sets the author, empty when the annotation names none.</summary>
    public string Author { get; set; } = string.Empty;

    /// <summary>Gets or sets the initials, empty when the annotation has none.</summary>
    public string Initials { get; set; } = string.Empty;

    /// <summary>Gets or sets the time, or <see langword="null"/>.</summary>
    public DateTimeOffset? Created { get; set; }

    /// <summary>Gets or sets the text, one line for each paragraph.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Gets the position of the marker, or <see langword="null"/>.</summary>
    public Point2D? Position { get; init; }

    /// <summary>Gets the <c>office:name</c> that replies refer to, or <see langword="null"/>.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the name of the annotation this one replies to, or <see langword="null"/>.</summary>
    public string? ParentName { get; init; }

    /// <summary>Gets a value indicating whether the thread is resolved.</summary>
    public bool IsResolved { get; init; }

    /// <summary>Gets where the element is, or <see langword="null"/>.</summary>
    public DiagnosticLocation? Location { get; init; }

    /// <summary>Gets the node that keeps what nothing maps, until the comment exists.</summary>
    public ModelNode Extras { get; } = new AutoShape();

    /// <summary>Gets or sets the comment that the annotation became.</summary>
    public Comment? Comment { get; set; }
}

/// <summary>Reads <c>office:annotation</c> and <c>officeooo:annotation</c> of a page into the comments of its slide (FR-ODP-323).</summary>
/// <remarks>
/// <para>
/// The standard has no replies in presentations. The links that PowerSharp writes with the LibreOffice extension (<c>office:name</c> on the comment and
/// <c>loext:parent-name</c> on the reply, with <c>loext:resolved</c>) are read; a reply to a reply joins the thread of the first comment, because a thread
/// of the model has one level. LibreOffice Impress 26.8 itself drops these attributes when it saves, so its files have top-level comments only.
/// </para>
/// <para>A time without a zone keeps its fields and gets the offset zero. The date <c>0000-00-00T00:00:00</c>, which LibreOffice writes for a comment without one, is no date.</para>
/// </remarks>
internal sealed class OdfCommentReader
{
    // The date part of what LibreOffice writes for a comment without a date.
    private const string NoDate = "0000-00-00";

    private readonly OdfPartContext _part;

    /// <summary>Initializes the reader.</summary>
    /// <param name="part">The part that holds the pages.</param>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public OdfCommentReader(OdfPartContext part)
    {
        ArgumentNullException.ThrowIfNull(part);
        _part = part;
    }

    /// <summary>Reads a child of a page when it is an annotation.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element when the method returns <see langword="true"/>.</param>
    /// <param name="annotations">Receives the annotation.</param>
    /// <returns><see langword="false"/> for another element; the reader is not moved.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The page has more comments than <see cref="ResourceLimits.MaxCommentsPerSlide"/> (PS0511).</exception>
    public bool TryRead(XmlReader reader, List<OdfAnnotation> annotations)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(annotations);
        if (!OdfNamespaces.IsElement(reader, OdfNamespace.Office, "annotation")
            && !(OdfNamespaces.IsElement(reader, OdfNamespace.Officeooo, "annotation") && _part.Capture.IsHonoured(reader.NamespaceURI)))
        {
            return false;
        }

        DiagnosticLocation? location = _part.Locate(reader);
        long limit = _part.Scope.Limits.MaxCommentsPerSlide;
        if (annotations.Count >= limit)
        {
            _part.Scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxCommentsPerSlide, limit, annotations.Count + 1L, location);
        }

        bool extensions = _part.Document.Options.ReadExtensions;
        bool hasX = ShapeCommonReader.TryReadCoordinate(reader, _part, "x", location, out Length x);
        bool hasY = ShapeCommonReader.TryReadCoordinate(reader, _part, "y", location, out Length y);
        bool resolved = false;
        if (extensions)
        {
            _ = OdfBoolean.TryRead(OdfNamespaces.GetAttribute(reader, OdfNamespace.Loext, "resolved"), _part.Scope, "loext:resolved", location, out resolved);
        }

        var annotation = new OdfAnnotation
        {
            Position = hasX && hasY ? new Point2D(x, y) : null,
            Name = OdfNamespaces.GetAttribute(reader, OdfNamespace.Office, "name"),
            ParentName = extensions ? OdfNamespaces.GetAttribute(reader, OdfNamespace.Loext, "parent-name") : null,
            IsResolved = resolved,
            Location = location,
        };
        _ = _part.Capture.CaptureAttributes(reader, annotation.Extras, static r => OdfNamespaces.Identify(r.NamespaceURI) switch
        {
            OdfNamespace.Svg => r.LocalName is "x" or "y",
            OdfNamespace.Office => r.LocalName == "name",
            OdfNamespace.Loext => r.LocalName is "parent-name" or "resolved",
            _ => false,
        });
        OdfTextBodyBuilder? body = null;
        OdfXmlWalk.ReadChildren(reader, child => ReadChild(child, annotation, ref body));
        if (body is not null)
        {
            annotation.Text = Join(body.Complete());
        }

        annotations.Add(annotation);
        return true;
    }

    /// <summary>Adds the annotations of a page to its slide, in document order.</summary>
    /// <param name="slide">The slide, in the presentation.</param>
    /// <param name="annotations">The annotations.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void Attach(Slide slide, IReadOnlyList<OdfAnnotation> annotations)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(annotations);
        if (annotations.Count == 0)
        {
            return;
        }

        var byName = new Dictionary<string, OdfAnnotation>(StringComparer.Ordinal);
        foreach (OdfAnnotation annotation in annotations)
        {
            if (annotation.Name is { Length: > 0 } name)
            {
                _ = byName.TryAdd(name, annotation);
            }
        }

        // The comments first: a reply can stand before the comment it belongs to.
        var roots = new OdfAnnotation[annotations.Count];
        for (int i = 0; i < roots.Length; i++)
        {
            roots[i] = FindRoot(annotations[i], byName);
            if (ReferenceEquals(roots[i], annotations[i]))
            {
                Add(slide, annotations[i], null);
            }
        }

        for (int i = 0; i < roots.Length; i++)
        {
            if (!ReferenceEquals(roots[i], annotations[i]))
            {
                Add(slide, annotations[i], roots[i].Comment);
            }
        }
    }

    private void Add(Slide slide, OdfAnnotation annotation, Comment? parent)
    {
        Presentation presentation = _part.Document.Presentation;
        CommentAuthor author = presentation.CommentAuthors.FindByNameAndInitials(annotation.Author, annotation.Initials)
            ?? presentation.CommentAuthors.Add(annotation.Author, annotation.Initials);
        Comment comment = parent is null
            ? slide.Comments.AddLoaded(author, annotation.Text, presentation.ResolveCommentStorage(CommentStorage.AsLoaded), annotation.Created, annotation.Position)
            : parent.AddReplyCore(author, annotation.Text, annotation.Created, annotation.Position);
        annotation.Comment = comment;
        if (annotation.IsResolved && comment.Storage == CommentStorage.Modern)
        {
            comment.Status = CommentStatus.Resolved;
        }

        foreach (PreservedPayload payload in annotation.Extras.Preserved)
        {
            comment.Preserved.Add(payload);
        }
    }

    // The first comment of the thread; the annotation itself when it is no reply, its parent is missing, or the links go round in a circle.
    private OdfAnnotation FindRoot(OdfAnnotation annotation, Dictionary<string, OdfAnnotation> byName)
    {
        OdfAnnotation current = annotation;
        for (int steps = 0; current.ParentName is { Length: > 0 } name; steps++)
        {
            if (steps > byName.Count || !byName.TryGetValue(name, out OdfAnnotation? parent))
            {
                _part.Scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, annotation.Location, deduplicationKey: "odf.annotation:" + name);
                return steps > byName.Count ? annotation : current;
            }

            current = parent;
        }

        return current;
    }

    private void ReadChild(XmlReader child, OdfAnnotation annotation, ref OdfTextBodyBuilder? body)
    {
        DiagnosticLocation? location = _part.Locate(child);
        if (OdfNamespaces.IsElement(child, OdfNamespace.Dc, "creator"))
        {
            annotation.Author = OdfXmlWalk.ReadText(child, _part).Trim();
        }
        else if (OdfNamespaces.IsElement(child, OdfNamespace.Dc, "date"))
        {
            string text = OdfXmlWalk.ReadText(child, _part).Trim();
            if (!text.StartsWith(NoDate, StringComparison.Ordinal) && OdfDateTime.TryRead(text, _part.Scope, "dc:date", location, out OdfDateTime date))
            {
                annotation.Created = date.ToLocalFields();
            }
        }
        else if (OdfNamespaces.IsElement(child, OdfNamespace.Meta, "creator-initials")
            || (OdfNamespaces.IsElement(child, OdfNamespace.Loext, "sender-initials") && _part.Capture.IsHonoured(child.NamespaceURI)))
        {
            string initials = OdfXmlWalk.ReadText(child, _part).Trim();
            if (initials.Length > 0)
            {
                annotation.Initials = initials;
            }
        }
        else if (OdfTextReader.IsTextContent(child))
        {
            body ??= _part.BeginText(new OdfShapeStyleRefs(null, null, null, _part.Source), null, null);
            _ = body.TryReadChild(child);
        }
        else
        {
            _part.Capture.CaptureElement(child, annotation.Extras, PreservedAnchor.PartLevel);
        }
    }

    private static string Join(TextBody body)
    {
        var text = new StringBuilder();
        for (int i = 0; i < body.Paragraphs.Count; i++)
        {
            if (i > 0)
            {
                _ = text.Append('\n');
            }

            _ = text.Append(body.Paragraphs[i].Text);
        }

        return text.ToString();
    }
}
