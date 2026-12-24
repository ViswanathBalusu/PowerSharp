// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Objects;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>
/// Gives the counterparts of what the copies of slides refer to (spec 07 section 6.7 steps 3 and 6, FR-DOM-284 to FR-DOM-286, T07.14.05): slides of the same import, comment authors, and macros,
/// which have none.
/// </summary>
internal sealed class ReferenceRemapper
{
    private readonly Dictionary<Slide, Slide> _slides = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CommentAuthor, CommentAuthor> _authors = new(ReferenceEqualityComparer.Instance);
    private readonly Presentation _target;
    private CommentStorage? _storage;

    /// <summary>Initializes the remapper of one import.</summary>
    /// <param name="target">The presentation that receives the copies.</param>
    public ReferenceRemapper(Presentation target)
    {
        ArgumentNullException.ThrowIfNull(target);
        _target = target;
    }

    /// <summary>Records the copy of a slide.</summary>
    /// <param name="source">The slide of the source.</param>
    /// <param name="copy">The copy.</param>
    public void Add(Slide source, Slide copy)
    {
        _slides.Add(source, copy);
    }

    /// <summary>Gets the counterpart of the target of a link.</summary>
    /// <param name="target">A slide or custom show of the source.</param>
    /// <returns>The copy of the slide, or <see langword="null"/>: the link is then reset. Custom shows are not copied.</returns>
    public ModelNode? Map(ModelNode target)
    {
        return target is Slide slide ? _slides.GetValueOrDefault(slide) : null;
    }

    /// <summary>Gives the author of the target for one of the source: the one with the same modern ID, else with the same name and initials, else a new one (FR-DOM-285).</summary>
    /// <param name="author">The author of the source.</param>
    /// <returns>The author of the target.</returns>
    public CommentAuthor Map(CommentAuthor author)
    {
        ArgumentNullException.ThrowIfNull(author);
        if (_authors.TryGetValue(author, out CommentAuthor? known))
        {
            return known;
        }

        CommentAuthorCollection authors = _target.CommentAuthors;
        CommentAuthor own = (author.ModernId is { } id ? authors.FindByModernId(id) : null) ?? authors.FindByNameAndInitials(author.Name, author.Initials) ?? Create();
        _authors.Add(author, own);
        return own;

        CommentAuthor Create()
        {
            // An ID that something else has already is not taken; the writer gives a new one when it needs it.
            return authors.AddLoaded(
                author.Name,
                author.Initials,
                author.LegacyId is { } legacy && !authors.IsLegacyIdUsed(legacy) ? legacy : null,
                author.ModernId is { } modern && !authors.IsModernIdUsed(modern) ? modern : null,
                author.UserId,
                author.ProviderId,
                author.ColorIndex);
        }
    }

    /// <summary>Copies the comments of a slide with their replies.</summary>
    /// <param name="source">The slide.</param>
    /// <param name="copy">The copy, which is one of the slides of the target.</param>
    public void CopyComments(Slide source, Slide copy)
    {
        if (source.CommentsOrNull is not { Count: > 0 } comments)
        {
            return;
        }

        foreach (Comment comment in comments)
        {
            CopyComment(comment, copy);
        }
    }

    /// <summary>Copies a comment with its replies.</summary>
    /// <param name="comment">The comment.</param>
    /// <param name="copy">The slide of the target that gets the copy.</param>
    public void CopyComment(Comment comment, Slide copy)
    {
        // One deck keeps its comments in one storage, so those of another deck take that of the target, if it has comments.
        bool isImport = IsImport(comment);
        CommentStorage storage = isImport ? _storage ??= StorageFor(comment) : comment.Storage;
        bool isKept = storage == CommentStorage.Modern && comment.Storage == CommentStorage.Modern;
        CommentAuthor author = isImport ? Map(comment.Author) : comment.Author;
        Comment own = copy.Comments.AddLoaded(author, comment.Text, storage, comment.Created, comment.Position);
        CopyDetails(comment, own, isKept);
        if (isKept && comment.Anchor is not UnknownAnchor)
        {
            // The shapes of the copy have the same IDs.
            own.ReplaceAnchor(comment.Anchor);
        }

        foreach (Comment reply in comment.Replies)
        {
            CopyReply(reply, own);
        }
    }

    /// <summary>Copies a reply.</summary>
    /// <param name="reply">The reply.</param>
    /// <param name="comment">The comment of the target that gets the copy.</param>
    public void CopyReply(Comment reply, Comment comment)
    {
        bool isKept = comment.Storage == CommentStorage.Modern && reply.Storage == CommentStorage.Modern;
        CopyDetails(reply, comment.AddReplyCore(IsImport(reply) ? Map(reply.Author) : reply.Author, reply.Text, reply.Created, reply.Position), isKept);
    }

    private bool IsImport(Comment comment)
    {
        return !ReferenceEquals(comment.Slide?.HomePresentation, _target);
    }

    /// <summary>Reports the content of a copied slide that needs the VBA project of the source, which does not come along (FR-DOM-286).</summary>
    /// <param name="source">The slide of the source.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="importer">The import.</param>
    public static void ReportMacros(Slide source, Slide copy, ShapeImporter importer)
    {
        foreach (HyperlinkUse use in HyperlinkQuery.OfPage(copy, null))
        {
            if (use.Value.ActionType == HyperlinkActionType.Macro)
            {
                importer.Report(DiagnosticDescriptors.ImportMacroDependency, HyperlinkQuery.FormatRef(use.Container));
            }
        }

        if (source.HomePresentation.VbaProject is not null && source.ControlsOrNull is { Count: > 0 })
        {
            importer.Report(DiagnosticDescriptors.ImportMacroDependency, "slide:" + copy.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    // A target without comments takes the storage of the first copied one, which loses nothing.
    private CommentStorage StorageFor(Comment comment)
    {
        foreach (Comment _ in _target.EnumerateComments())
        {
            return _target.ResolveCommentStorage(CommentStorage.AsLoaded);
        }

        return comment.Storage;
    }

    private static void CopyDetails(Comment source, Comment copy, bool isModern)
    {
        if (!isModern)
        {
            return;
        }

        copy.Status = source.Status;
        copy.StartDate = source.StartDate;
        copy.DueDate = source.DueDate;
        copy.AssignedTo = source.AssignedTo;
        copy.Complete = source.Complete;
        copy.Title = source.Title;
        copy.RichBodyXml = source.RichBodyXml;
    }
}
