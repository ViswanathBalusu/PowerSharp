// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp;

/// <summary>
/// A comment on a slide, in legacy (<c>p:cm</c>) or modern threaded (<c>p188:cm</c>) storage, or a reply to one (spec 07
/// section 3.4, FR-DOM-163).
/// </summary>
/// <remarks>
/// <para>
/// A top-level comment is owned by the <see cref="SlideCommentCollection"/> of its slide, a reply by the comment it answers, so
/// <see cref="ModelNode.Parent"/> is the <see cref="PowerSharp.Slide"/> or the parent <see cref="Comment"/>. Comments are created
/// by <see cref="SlideCommentCollection.Add"/> and by the format readers. Every comment references one author of the
/// presentation (INV-DOM-6) and appears in <see cref="CommentAuthor.Comments"/> of that author until it is removed.
/// </para>
/// <para>
/// <see cref="RefNumber"/> is the number a <c>comment:&lt;n&gt;</c> reference uses. It is allocated when the comment is created,
/// from a counter of the presentation that only grows, so the number of a removed comment is never given to another (FR-DOM-174).
/// </para>
/// <para>
/// Replies, the status of modern comments and the anchor follow with T07.04.03 (<c>AddReply</c>, <c>Status</c> and the optional
/// modern attributes) and T07.04.04 (<c>Anchor</c>); until then <see cref="Replies"/> holds the replies that the format readers
/// attach.
/// </para>
/// </remarks>
public sealed class Comment : ModelNode, IAuthoredComment
{
    private readonly CommentReplyCollection _replies;
    private string _text;
    private DateTimeOffset? _created;
    private Point2D? _position;

    /// <summary>Initializes a detached comment.</summary>
    /// <param name="refNumber">The ref number allocated for it.</param>
    /// <param name="author">The author, an author of the presentation of the comment's slide.</param>
    /// <param name="text">The text.</param>
    /// <param name="storage"><see cref="CommentStorage.Legacy"/> or <see cref="CommentStorage.Modern"/>.</param>
    /// <param name="created">The creation time, or <see langword="null"/> when the file has none.</param>
    /// <param name="position">The marker position, or <see langword="null"/>.</param>
    internal Comment(
        int refNumber,
        CommentAuthor author,
        string text,
        CommentStorage storage,
        DateTimeOffset? created,
        Point2D? position)
    {
        RefNumber = refNumber;
        Author = author;
        Storage = storage;
        _text = text;
        _created = created;
        _position = position;
        _replies = new CommentReplyCollection(this);
    }

    /// <summary>
    /// Gets the number that <c>comment:&lt;n&gt;</c> references use: positive, unique in the presentation and never reused after the
    /// comment is removed (FR-DOM-174). Not stored in the file; a reloaded presentation numbers its comments again in document
    /// order.
    /// </summary>
    public int RefNumber { get; }

    /// <summary>
    /// Gets the slide the comment is on: the slide of its collection, for a reply the slide of its parent. <see langword="null"/>
    /// once the comment, or the comment it replied to, was removed.
    /// </summary>
    public Slide? Slide => FindAncestor<Slide>();

    /// <summary>Gets the author of the comment, an author of the presentation. It does not change.</summary>
    public CommentAuthor Author { get; }

    /// <summary>Gets or sets the text of the comment. Never <see langword="null"/>; may be empty.</summary>
    /// <exception cref="ArgumentNullException">The new value is <see langword="null"/>. Nothing changes.</exception>
    public string Text
    {
        get => _text;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (string.Equals(_text, value, StringComparison.Ordinal))
            {
                return;
            }

            _text = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets the time the comment was written (<c>p:cm@dt</c>, <c>p188:cm@created</c>), or <see langword="null"/> when the
    /// file stores none. A comment made with <see cref="SlideCommentCollection.Add"/> has the time of the presentation's
    /// <see cref="TimeProvider"/> unless the options gave one.
    /// </summary>
    public DateTimeOffset? Created
    {
        get => _created;
        set
        {
            if (_created == value)
            {
                return;
            }

            _created = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets the position of the comment marker relative to the top-left corner of the slide, or <see langword="null"/>
    /// when the comment has none. Legacy comments store it in eighth points ([MS-OI29500] 2.1.1136 and 2.1.1137, FR-DOM-175); the
    /// model holds it as an exact length either way.
    /// </summary>
    public Point2D? Position
    {
        get => _position;
        set
        {
            if (_position == value)
            {
                return;
            }

            _position = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Gets the storage of the comment, <see cref="CommentStorage.Legacy"/> or <see cref="CommentStorage.Modern"/>. A reply has the storage of its parent.</summary>
    public CommentStorage Storage { get; }

    /// <summary>Gets the comment this one replies to, or <see langword="null"/> for a top-level comment and for a removed one.</summary>
    public new Comment? Parent => base.Parent as Comment;

    /// <summary>Gets the replies to this comment in the order they were made. Empty for a reply, since replies are never nested (FR-DOM-165).</summary>
    public IReadOnlyList<Comment> Replies => _replies;

    /// <inheritdoc/>
    internal override string DiagnosticName => "comment " + RefNumber;

    /// <summary>
    /// Removes the comment from its slide, or the reply from its parent, together with the replies it carries. Their authors no
    /// longer list them in <see cref="CommentAuthor.Comments"/>. The ref numbers are not reused. Removing a comment that was
    /// removed already does nothing.
    /// </summary>
    public void Remove()
    {
        ModelNode? owner = base.Parent;
        if (owner is null)
        {
            return;
        }

        using var mutation = MutationScope.Begin(PresentationVersion.Find(this));
        UnregisterFromAuthors();
        if (owner is Slide slide)
        {
            slide.Comments.DetachItem(this);
        }
        else
        {
            ((Comment)owner)._replies.DetachItem(this);
        }
    }

    /// <inheritdoc/>
    void IAuthoredComment.RemoveForAuthorRemoval()
    {
        if (Slide is null)
        {
            return;
        }

        Remove();
    }

    /// <summary>
    /// Adds a reply as a format reader reads it: the new comment has the storage of this comment, is registered with its author
    /// and is appended to <see cref="Replies"/>. The public <c>AddReply</c> of T07.04.03 adds the flattening of replies to replies
    /// and the creation time on top of it.
    /// </summary>
    /// <param name="author">The author of the reply, an author of the presentation of this comment.</param>
    /// <param name="text">The text.</param>
    /// <param name="created">The creation time, or <see langword="null"/>.</param>
    /// <param name="position">The marker position, or <see langword="null"/>.</param>
    /// <returns>The reply.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="author"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="author"/> is not an author of the presentation of this comment.</exception>
    /// <exception cref="InvalidOperationException">This comment is a reply, or it was removed.</exception>
    internal Comment AddReplyCore(CommentAuthor author, string text, DateTimeOffset? created, Point2D? position)
    {
        ArgumentNullException.ThrowIfNull(author);
        ArgumentNullException.ThrowIfNull(text);
        if (base.Parent is not Slide slide)
        {
            throw new InvalidOperationException(
                "Cannot add a reply to " + DiagnosticName + ": only a comment on a slide can be replied to, not a reply or a removed comment.");
        }

        Presentation home = slide.HomePresentation;
        SlideCommentCollection.ThrowIfForeignAuthor(home, author);
        var reply = new Comment(home.AllocateCommentRefNumber(), author, text, Storage, created, position);
        _replies.AttachLast(reply);
        author.RegisterComment(reply);
        return reply;
    }

    private void UnregisterFromAuthors()
    {
        Author.UnregisterComment(this);
        foreach (Comment reply in _replies)
        {
            reply.UnregisterFromAuthors();
        }
    }
}

/// <summary>The replies of one comment: an owned collection that the comment manages (FR-DOM-165).</summary>
internal sealed class CommentReplyCollection : ModelCollection<Comment>
{
    /// <summary>Initializes the empty reply collection of <paramref name="owner"/>.</summary>
    /// <param name="owner">The comment that is replied to.</param>
    internal CommentReplyCollection(Comment owner)
        : base(owner)
    {
    }
}
