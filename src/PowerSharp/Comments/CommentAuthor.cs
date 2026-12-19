// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// An author of comments: the identity behind <c>p:cmAuthor</c> (legacy comments, ECMA-376 Part 1 section 19.4.2) and
/// <c>p188:author</c> (modern threaded comments) in one object (spec 07 section 3.4, FR-DOM-160).
/// </summary>
/// <remarks>
/// <para>
/// An author carries both identities because a deck can hold comments of either storage: <see cref="LegacyId"/> is the
/// <c>p:cmAuthor@id</c> that legacy comments reference and <see cref="ModernId"/> is the <c>p188:author@id</c> that modern
/// comments reference. Both are <see langword="null"/> only for an author read from a file that stored the other kind alone;
/// the storage conversion of spec 07 section 6.8 assigns the missing one. Authors are created by
/// <see cref="CommentAuthorCollection.Add"/> and are never <see langword="null"/>-named: the name and the initials are plain
/// strings that may be empty.
/// </para>
/// <para>
/// <see cref="UserId"/> and <see cref="ProviderId"/> identify the person in a directory and are personal data (spec 07
/// section 8.3, FR-DOM-189).
/// </para>
/// <para>
/// The comments of an author (FR-DOM-160) are created with <see cref="SlideCommentCollection.Add"/>; each registers with its
/// author, appears in <see cref="Comments"/> and implements the internal hook that removing an author uses (FR-DOM-162).
/// </para>
/// </remarks>
public sealed class CommentAuthor : ModelNode
{
    /// <summary>The <c>ProviderId</c> of an author that <see cref="CommentAuthorCollection.Add"/> creates (FR-DOM-161).</summary>
    internal const string DefaultProviderId = "None";

    private readonly List<IAuthoredComment> _comments = [];
    private readonly CommentList _commentList;
    private readonly LegacyCommentIndex _legacyIndexes;
    private string _name;
    private string _initials;
    private string? _userId;
    private string? _providerId;
    private int _colorIndex;
    private uint? _legacyId;
    private Guid? _modernId;
    private bool _removingComments;

    /// <summary>Initializes a detached author. The collection creates authors.</summary>
    /// <param name="name">The display name.</param>
    /// <param name="initials">The initials.</param>
    /// <param name="legacyId">The legacy author ID, or <see langword="null"/> when none is assigned yet.</param>
    /// <param name="modernId">The modern author ID, or <see langword="null"/> when none is assigned yet.</param>
    internal CommentAuthor(string name, string initials, uint? legacyId, Guid? modernId)
    {
        _name = name;
        _initials = initials;
        _legacyId = legacyId;
        _modernId = modernId;
        _commentList = new CommentList(_comments);
        _legacyIndexes = new LegacyCommentIndex(this);
    }

    /// <summary>Gets or sets the display name of the author (<c>p:cmAuthor@name</c>, <c>p188:author@name</c>). Never <see langword="null"/>.</summary>
    /// <exception cref="ArgumentNullException">The new value is <see langword="null"/>. Nothing changes.</exception>
    public string Name
    {
        get => _name;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (string.Equals(_name, value, StringComparison.Ordinal))
            {
                return;
            }

            ModelProperty.WillSet(this, ref _name);
            _name = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Gets or sets the initials of the author (<c>p:cmAuthor@initials</c>). Never <see langword="null"/>.</summary>
    /// <exception cref="ArgumentNullException">The new value is <see langword="null"/>. Nothing changes.</exception>
    public string Initials
    {
        get => _initials;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (string.Equals(_initials, value, StringComparison.Ordinal))
            {
                return;
            }

            ModelProperty.WillSet(this, ref _initials);
            _initials = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets the ID that legacy comments use to reference this author (<c>p:cmAuthor@id</c>), or <see langword="null"/> when the
    /// author was read from modern comments only and has not been converted yet. Unique among the authors of a presentation and
    /// never reused after the author is removed.
    /// </summary>
    public uint? LegacyId => _legacyId;

    /// <summary>
    /// Gets the ID that modern comments use to reference this author (<c>p188:author@id</c>), or <see langword="null"/> when the
    /// author was read from legacy comments only and has not been converted yet. Unique among the GUIDs of the presentation.
    /// </summary>
    public Guid? ModernId => _modernId;

    /// <summary>
    /// Gets or sets the identity of the person in the identity provider (<c>userId</c> of the presence information or the
    /// modern author), or <see langword="null"/> when none is stored. A new author has the user ID equal to its name
    /// (FR-DOM-161). Personal data.
    /// </summary>
    public string? UserId
    {
        get => _userId;
        set
        {
            if (string.Equals(_userId, value, StringComparison.Ordinal))
            {
                return;
            }

            ModelProperty.WillSet(this, ref _userId);
            _userId = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets the identity provider of <see cref="UserId"/> (<c>providerId</c>), or <see langword="null"/> when none is
    /// stored. A new author has the provider <c>None</c> (FR-DOM-161). Personal data.
    /// </summary>
    public string? ProviderId
    {
        get => _providerId;
        set
        {
            if (string.Equals(_providerId, value, StringComparison.Ordinal))
            {
                return;
            }

            ModelProperty.WillSet(this, ref _providerId);
            _providerId = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Gets or sets the color index of the author (<c>p:cmAuthor@clrIdx</c>): which of the colors of the application marks the author's comments.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The new value is negative. Nothing changes.</exception>
    public int ColorIndex
    {
        get => _colorIndex;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            SetColorIndex(value);
        }
    }

    /// <summary>
    /// Gets the comments this author wrote, top-level comments and replies, in the order they were created (FR-DOM-160). A live
    /// view: removing a comment, or its slide's comments, takes it out. Comments of a slide that was removed from the
    /// presentation but not discarded are still listed.
    /// </summary>
    public IReadOnlyList<Comment> Comments => _commentList;

    /// <inheritdoc/>
    internal override string DiagnosticName => "comment author '" + _name + "'";

    /// <summary>Gets the comments of this author, top-level comments and replies, in the order they were registered.</summary>
    internal IReadOnlyList<IAuthoredComment> AuthoredComments => _comments;

    /// <summary>Gets the legacy comment indexes of this author (<c>p:cm@idx</c>, <c>p:cmAuthor@lastIdx</c>, FR-DOM-169).</summary>
    internal LegacyCommentIndex LegacyIndexes => _legacyIndexes;

    /// <summary>Gets a value indicating whether the comments of the author are being removed because the author is.</summary>
    internal bool IsRemovingComments => _removingComments;

    /// <summary>Assigns the legacy ID. The collection calls it after it reserved the ID.</summary>
    /// <param name="id">The ID.</param>
    internal void SetLegacyId(uint id)
    {
        if (_legacyId == id)
        {
            return;
        }

        ModelProperty.WillSet(this, ref _legacyId);
        _legacyId = id;
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Assigns the modern ID. The collection calls it after it reserved the ID.</summary>
    /// <param name="id">The ID.</param>
    internal void SetModernId(Guid id)
    {
        if (_modernId == id)
        {
            return;
        }

        ModelProperty.WillSet(this, ref _modernId);
        _modernId = id;
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Assigns the color index as read from a file, which is kept even where the public setter would refuse it.</summary>
    /// <param name="value">The value.</param>
    internal void SetColorIndex(int value)
    {
        if (_colorIndex == value)
        {
            return;
        }

        ModelProperty.WillSet(this, ref _colorIndex);
        _colorIndex = value;
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Registers a comment that this author wrote. The comment model calls it when it creates or attaches the comment.</summary>
    /// <param name="comment">The comment.</param>
    internal void RegisterComment(IAuthoredComment comment)
    {
        ArgumentNullException.ThrowIfNull(comment);
        ModelJournal.ListChanging(this, _comments, recorded: false);
        _comments.Add(comment);
    }

    /// <summary>
    /// Forgets a comment that this author wrote. The comment model calls it when the comment is removed or reassigned. Does
    /// nothing for a comment that is not registered and while the comments of the author are being removed.
    /// </summary>
    /// <param name="comment">The comment.</param>
    internal void UnregisterComment(IAuthoredComment comment)
    {
        ArgumentNullException.ThrowIfNull(comment);
        if (_removingComments)
        {
            return;
        }

        for (int i = _comments.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_comments[i], comment))
            {
                ModelJournal.ListChanging(this, _comments, recorded: false);
                _comments.RemoveAt(i);
                return;
            }
        }
    }

    /// <summary>
    /// Removes every comment and reply of this author from their slides (FR-DOM-162), each with the replies it carries, then
    /// forgets them. Called by the author collection before it removes the author.
    /// </summary>
    internal void RemoveAllComments()
    {
        if (_comments.Count == 0)
        {
            return;
        }

        IAuthoredComment[] snapshot = [.. _comments];
        _removingComments = true;
        try
        {
            for (int i = 0; i < snapshot.Length; i++)
            {
                snapshot[i].RemoveForAuthorRemoval();
            }
        }
        finally
        {
            ModelJournal.ListChanging(this, _comments, recorded: false);
            _comments.Clear();
            _removingComments = false;
        }
    }

    // The read-only list behind Comments. Every registered item is a Comment: the comment model is the only implementer of
    // IAuthoredComment that is ever registered with a real author.
    private sealed class CommentList : IReadOnlyList<Comment>
    {
        private readonly List<IAuthoredComment> _items;

        internal CommentList(List<IAuthoredComment> items)
        {
            _items = items;
        }

        public int Count => _items.Count;

        public Comment this[int index] => (Comment)_items[index];

        public IEnumerator<Comment> GetEnumerator()
        {
            foreach (IAuthoredComment item in _items)
            {
                yield return (Comment)item;
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}

/// <summary>
/// The side of a comment that its author needs (T07.04.01): the comment model of T07.04.02 implements it so that removing an
/// author removes the comments and replies the author wrote (FR-DOM-162, INV-DOM-6).
/// </summary>
internal interface IAuthoredComment
{
    /// <summary>
    /// Removes the comment from its slide together with the replies it carries, as part of removing its author. Does nothing
    /// when the comment is no longer on a slide, for example because the comment it replied to was removed first. Replies by
    /// other authors that go with it are unregistered from their own authors (<see cref="CommentAuthor.UnregisterComment"/>);
    /// the author being removed clears its own registrations itself, so unregistering from it is harmless.
    /// </summary>
    void RemoveForAuthorRemoval();
}
