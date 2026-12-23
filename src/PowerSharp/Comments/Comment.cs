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
/// <see cref="AddReply"/> adds a reply to a top-level comment, whatever the storage; a reply to a reply goes to the top-level
/// comment (FR-DOM-165). <see cref="Status"/> and the optional attributes <see cref="StartDate"/>, <see cref="DueDate"/>,
/// <see cref="AssignedTo"/>, <see cref="Complete"/> and <see cref="Title"/> belong to modern comments (FR-DOM-166, FR-DOM-172).
/// A modern comment can be anchored to a shape or a text range of its slide through <see cref="Anchor"/>; deleting that shape
/// retargets the comment to the slide (FR-DOM-167, FR-DOM-168).
/// </para>
/// </remarks>
public sealed partial class Comment : ModelNode, IAuthoredComment
{
    private static readonly SlideAnchor s_slideAnchor = new();

    private readonly CommentReplyCollection _replies;
    private string _text;
    private CommentStorage _storage;
    private DateTimeOffset? _created;
    private Point2D? _position;
    private CommentStatus _status;
    private DateTimeOffset? _startDate;
    private DateTimeOffset? _dueDate;
    private string? _assignedTo;
    private int? _complete;
    private string? _title;
    private CommentAnchor? _anchor;
    private bool _isAnchorRetargeted;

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
        _storage = storage;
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

            ModelProperty.WillSet(this, ref _text);
            _text = value;
            RichBodyXml = null;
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

            ModelProperty.WillSet(this, ref _created);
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

            ModelProperty.WillSet(this, ref _position);
            _position = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Gets the storage of the comment, <see cref="CommentStorage.Legacy"/> or <see cref="CommentStorage.Modern"/>. A reply has the storage of its parent.</summary>
    public CommentStorage Storage => _storage;

    /// <summary>
    /// Gets or sets the status of a modern comment or reply (<c>status</c>, SR-DOM-053): <see cref="CommentStatus.Active"/> until
    /// it is changed or the file says otherwise. A legacy comment has no status: the getter returns <see langword="null"/> and
    /// the setter throws (FR-DOM-166). Setting <see langword="null"/> on a modern comment restores <see cref="CommentStatus.Active"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The comment is stored as <see cref="CommentStorage.Legacy"/>. Nothing changes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The new value is not a defined <see cref="CommentStatus"/>. Nothing changes.</exception>
    public CommentStatus? Status
    {
        get => Storage == CommentStorage.Modern ? _status : null;
        set
        {
            ThrowIfLegacy(nameof(Status));
            CommentStatus status = value ?? CommentStatus.Active;
            if (!Enum.IsDefined(status))
            {
                throw new ArgumentOutOfRangeException(nameof(value), status, "The comment status is not a defined CommentStatus value.");
            }

            if (_status == status)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _status);
            _status = status;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets what the comment is attached to (FR-DOM-167): a <see cref="SlideAnchor"/> until another anchor is set, a
    /// <see cref="ShapeAnchor"/>, a <see cref="TextRangeAnchor"/> or an <see cref="UnknownAnchor"/>. A legacy comment is always
    /// anchored to its slide, and a reply has the anchor of the top-level comment it answers. Never <see langword="null"/>.
    /// </summary>
    /// <remarks>
    /// A shape or text range anchor has to name a shape of the comment's slide, at any depth in a group; when the anchor has a
    /// creation ID and the shape has one too, they have to be equal. The range of a text range anchor is not compared with the text
    /// of the shape. When the shape is removed from the slide, the comment is retargeted to a <see cref="SlideAnchor"/> and
    /// <c>PS0709</c> is reported to the diagnostics of the edit (FR-DOM-168); a shape that is removed in order to be inserted
    /// elsewhere is removed as well, so its comments are retargeted too.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The new value is <see langword="null"/>. Nothing changes.</exception>
    /// <exception cref="InvalidOperationException">
    /// A value other than a <see cref="SlideAnchor"/> is set on a legacy comment, or any other value on a reply; or a shape or text
    /// range anchor is set on a comment that was removed from its slide. Nothing changes.
    /// </exception>
    /// <exception cref="ArgumentException">The anchor names a shape that is not on the slide or has another creation ID, or is an unknown anchor without XML. Nothing changes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The start or length of a text range anchor is negative or the range ends beyond the largest <see cref="int"/>. Nothing changes.</exception>
    public CommentAnchor Anchor
    {
        get => Parent is { } thread ? thread.Anchor : _anchor ?? s_slideAnchor;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (Anchor.Equals(value))
            {
                return;
            }

            CommentAnchorTracker.ThrowIfCannotAnchor(this, value);
            ReplaceAnchor(value);
        }
    }

    /// <summary>
    /// Gets or sets the start date of the task of a modern top-level comment (<c>p188:cm@startDate</c>, FR-DOM-172), or
    /// <see langword="null"/> when it has none (the default). Always <see langword="null"/> for legacy comments and replies.
    /// </summary>
    /// <exception cref="InvalidOperationException">A value is set on a legacy comment or on a reply. Nothing changes.</exception>
    public DateTimeOffset? StartDate
    {
        get => _startDate;
        set => SetModernAttribute(ref _startDate, value, nameof(StartDate));
    }

    /// <summary>
    /// Gets or sets the due date of the task of a modern top-level comment (<c>p188:cm@dueDate</c>, FR-DOM-172), or
    /// <see langword="null"/> when it has none (the default). Always <see langword="null"/> for legacy comments and replies.
    /// </summary>
    /// <exception cref="InvalidOperationException">A value is set on a legacy comment or on a reply. Nothing changes.</exception>
    public DateTimeOffset? DueDate
    {
        get => _dueDate;
        set => SetModernAttribute(ref _dueDate, value, nameof(DueDate));
    }

    /// <summary>
    /// Gets or sets the people the task of a modern top-level comment is assigned to (<c>p188:cm@assignedTo</c>, FR-DOM-172), as
    /// the file stores them (a space-separated list of author GUIDs), or <see langword="null"/> when it is not assigned (the
    /// default). Always <see langword="null"/> for legacy comments and replies. The value is kept as given and not interpreted.
    /// </summary>
    /// <exception cref="InvalidOperationException">A value is set on a legacy comment or on a reply. Nothing changes.</exception>
    public string? AssignedTo
    {
        get => _assignedTo;
        set => SetModernAttribute(ref _assignedTo, value, nameof(AssignedTo));
    }

    /// <summary>
    /// Gets or sets how much of the task of a modern top-level comment is complete (<c>p188:cm@complete</c>, FR-DOM-172), in whole
    /// percent from 0 to 100, or <see langword="null"/> when it states none (the default). Always <see langword="null"/> for legacy
    /// comments and replies.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The new value is negative or greater than 100. Nothing changes.</exception>
    /// <exception cref="InvalidOperationException">A value is set on a legacy comment or on a reply. Nothing changes.</exception>
    public int? Complete
    {
        get => _complete;
        set
        {
            if (value is < 0 or > 100)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The completion of a comment is a percentage from 0 to 100.");
            }

            SetModernAttribute(ref _complete, value, nameof(Complete));
        }
    }

    /// <summary>
    /// Gets or sets the title of a modern top-level comment (<c>p188:cm@title</c>, FR-DOM-172), or <see langword="null"/> when it
    /// has none (the default). Always <see langword="null"/> for legacy comments and replies.
    /// </summary>
    /// <exception cref="InvalidOperationException">A value is set on a legacy comment or on a reply. Nothing changes.</exception>
    public string? Title
    {
        get => _title;
        set => SetModernAttribute(ref _title, value, nameof(Title));
    }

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
    /// Adds a reply (FR-DOM-165): a new comment with the storage of this one, listed in <see cref="Replies"/> after the replies
    /// that exist and in <see cref="CommentAuthor.Comments"/> of <paramref name="author"/>. Replies are one level deep, so when
    /// this comment is itself a reply the new reply is added to the top-level comment it answers. The writers store a modern
    /// reply in the reply list of its parent and a legacy reply as a comment with <c>p15:threadingInfo</c> that names the parent.
    /// </summary>
    /// <param name="author">The author of the reply, one of <see cref="Presentation.CommentAuthors"/> of the presentation.</param>
    /// <param name="text">The text of the reply; may be empty.</param>
    /// <param name="created">
    /// The time of the reply, or <see langword="null"/> for the current time of the presentation's <see cref="TimeProvider"/>.
    /// </param>
    /// <returns>The new reply; its <see cref="Parent"/> is the top-level comment.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="author"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="author"/> is not an author of the presentation of this comment.</exception>
    /// <exception cref="InvalidOperationException">This comment, or the comment it replies to, was removed from its slide.</exception>
#pragma warning disable RS0026 // A single new overload; the creation time is optional by the specification of FR-DOM-165.
    public Comment AddReply(CommentAuthor author, string text, DateTimeOffset? created = null)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(author);
        ArgumentNullException.ThrowIfNull(text);
        Comment target = Parent ?? this;
        DateTimeOffset? when = created ?? target.Slide?.HomePresentation.TimeProvider.GetUtcNow();
        return target.AddReplyCore(author, text, when, null);
    }

    /// <summary>
    /// Adds a reply as a format reader reads it: the new comment has the storage of this comment, is registered with its author
    /// and is appended to <see cref="Replies"/>. <see cref="AddReply"/> adds the flattening of replies to replies and the creation
    /// time on top of it.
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

    /// <summary>
    /// Gets whether the removal of a shape has moved this comment to its slide. That is recorded as the one change of the removal, on the shape tree, so the part of the comment does not count as
    /// changed; the saver asks here. An undo of the removal takes it back with the anchor.
    /// </summary>
    internal bool IsAnchorRetargeted => _isAnchorRetargeted;

    /// <summary>Notes that the removal of a shape moves this comment to its slide (<see cref="IsAnchorRetargeted"/>).</summary>
    internal void MarkAnchorRetargeted()
    {
        ModelProperty.WillSet(this, ref _isAnchorRetargeted);
        _isAnchorRetargeted = true;
    }

    /// <summary>Stores <paramref name="anchor"/> without checking it; the caller has checked it or knows that its target is gone.</summary>
    /// <param name="anchor">The new anchor.</param>
    internal void ReplaceAnchor(CommentAnchor anchor)
    {
        if (Anchor.Equals(anchor))
        {
            return;
        }

        ModelProperty.WillSet(this, ref _anchor);
        _anchor = anchor is SlideAnchor ? null : anchor;
        OnChanged(ChangeKind.Property);
    }

    private void ThrowIfLegacy(string property)
    {
        if (Storage == CommentStorage.Legacy)
        {
            throw new InvalidOperationException(
                "Cannot use " + property + " on " + DiagnosticName + ": it is stored as a legacy comment, which has no "
                + property + ". Only modern threaded comments have it.");
        }
    }

    // The optional attributes of p188:cm: not part of a legacy comment, nor of p188:reply, which has no such attributes. Clearing a
    // value that is not there is allowed on any comment, so that code that copies the attributes need not test the storage.
    private void SetModernAttribute<T>(ref T field, T value, string property)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        ThrowIfLegacy(property);
        if (base.Parent is Comment)
        {
            throw new InvalidOperationException(
                "Cannot set " + property + " on " + DiagnosticName + ": it is a reply, and replies have no " + property + ".");
        }

        ModelProperty.WillSet(this, ref field);
        field = value;
        OnChanged(ChangeKind.Property);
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
