// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// The comment authors of a presentation (spec 07 section 3.4, FR-DOM-161, FR-DOM-162, INV-DOM-6): the list behind
/// <c>p:cmAuthorLst</c> and the modern <c>p188:authorLst</c> parts, in file order. Every comment of the presentation, legacy
/// or modern, references one author of this collection.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Add"/> assigns both identities of the new author: the legacy ID, one greater than the largest legacy ID ever
/// used in the presentation (so the first author has ID 0 and an ID is never reused, also after the author was removed), and a
/// deterministic modern GUID from the ID seed of the presentation (spec 07 section 6.10). The finders compare names and
/// initials ordinally. <see cref="Remove"/> removes the comments and replies of the author with it.
/// </para>
/// <para>
/// A new author has <see cref="CommentAuthor.ProviderId"/> <c>None</c>, <see cref="CommentAuthor.UserId"/> equal to its name and
/// the color index equal to the number of authors before it, so the authors of a deck made through the API get different
/// colors (spec 07 is silent on the color of a new author).
/// </para>
/// </remarks>
public sealed class CommentAuthorCollection : ModelCollection<CommentAuthor>
{
    private readonly Presentation _presentation;
    private readonly IdAllocator _legacyIds = IdAllocator.ForCommentNumbers();

    /// <summary>Initializes the empty author collection of <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation that owns the authors.</param>
    internal CommentAuthorCollection(Presentation presentation)
        : base(presentation)
    {
        _presentation = presentation;
    }

    private IAllocatorJournal? Journal => ModelJournal.FindAllocators(_presentation);

    /// <summary>
    /// Creates an author with the next legacy ID, a new deterministic modern ID, the provider <c>None</c> and the user ID
    /// <paramref name="name"/>, and appends it (FR-DOM-161). Several authors may share a name; each call creates a new author.
    /// </summary>
    /// <param name="name">The display name.</param>
    /// <param name="initials">The initials.</param>
    /// <returns>The new author.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="initials"/> is <see langword="null"/>.</exception>
    public CommentAuthor Add(string name, string initials)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(initials);
        uint legacyId = _legacyIds.Allocate(Journal);
        Guid modernId = _presentation.Ids.NewCommentAuthorId();
        var author = new CommentAuthor(name, initials, legacyId, modernId);
        author.SetColorIndex(Count);
        author.UserId = name;
        author.ProviderId = CommentAuthor.DefaultProviderId;
        AttachLast(author);
        return author;
    }

    /// <summary>Returns the first author whose name is <paramref name="name"/>, compared ordinally (FR-DOM-161).</summary>
    /// <param name="name">The name.</param>
    /// <returns>The author, or <see langword="null"/> when none has the name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public CommentAuthor? FindByName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (CommentAuthor author in this)
        {
            if (string.Equals(author.Name, name, StringComparison.Ordinal))
            {
                return author;
            }
        }

        return null;
    }

    /// <summary>Returns the first author with this name and these initials, both compared ordinally (FR-DOM-161).</summary>
    /// <param name="name">The name.</param>
    /// <param name="initials">The initials.</param>
    /// <returns>The author, or <see langword="null"/> when none matches both.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="initials"/> is <see langword="null"/>.</exception>
    public CommentAuthor? FindByNameAndInitials(string name, string initials)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(initials);
        foreach (CommentAuthor author in this)
        {
            if (string.Equals(author.Name, name, StringComparison.Ordinal)
                && string.Equals(author.Initials, initials, StringComparison.Ordinal))
            {
                return author;
            }
        }

        return null;
    }

    /// <summary>
    /// Removes <paramref name="author"/> and, first, every comment and reply the author wrote, each with the replies it
    /// carries (FR-DOM-162). The legacy ID of the author is not reused.
    /// </summary>
    /// <param name="author">The author to remove.</param>
    /// <returns><see langword="true"/> when the author was removed; <see langword="false"/> when it is not in this collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="author"/> is <see langword="null"/>.</exception>
    public bool Remove(CommentAuthor author)
    {
        ArgumentNullException.ThrowIfNull(author);
        int index = IndexOf(author);
        if (index < 0)
        {
            return false;
        }

        using var mutation = MutationScope.Begin(_presentation.VersionStamp);
        author.RemoveAllComments();
        DetachAt(index);
        return true;
    }

    /// <summary>Removes every author with all their comments and replies. Clearing an empty collection changes nothing.</summary>
    public void Clear()
    {
        if (Count == 0)
        {
            return;
        }

        using var mutation = MutationScope.Begin(_presentation.VersionStamp);
        foreach (CommentAuthor author in this)
        {
            author.RemoveAllComments();
        }

        DetachAll();
    }

    /// <summary>
    /// Appends an author read from a file with the IDs it carries, which are reserved and kept (spec 07 section 6.10). The
    /// format readers call it.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="initials">The initials.</param>
    /// <param name="legacyId">The <c>p:cmAuthor@id</c>, or <see langword="null"/> when the file has legacy comments for none.</param>
    /// <param name="modernId">The <c>p188:author@id</c>, or <see langword="null"/> when the file has modern comments for none.</param>
    /// <param name="userId">The user ID, or <see langword="null"/>.</param>
    /// <param name="providerId">The provider ID, or <see langword="null"/>.</param>
    /// <param name="colorIndex">The color index as read.</param>
    /// <returns>The new author.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="initials"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="legacyId"/> or <paramref name="modernId"/> is already used; nothing is reserved. Readers test
    /// <see cref="IsLegacyIdUsed"/> and <see cref="IsModernIdUsed"/> first and repair the ID.
    /// </exception>
    internal CommentAuthor AddLoaded(
        string name,
        string initials,
        uint? legacyId,
        Guid? modernId,
        string? userId,
        string? providerId,
        int colorIndex)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(initials);
        if (legacyId is { } legacy && IsLegacyIdUsed(legacy))
        {
            throw new ArgumentException("The legacy comment author ID " + legacy + " is already used.", nameof(legacyId));
        }

        if (modernId is { } modern && IsModernIdUsed(modern))
        {
            throw new ArgumentException("The modern comment author ID " + modern + " is already used.", nameof(modernId));
        }

        if (legacyId is { } reservedLegacy)
        {
            _legacyIds.TryReserve(reservedLegacy, Journal);
        }

        if (modernId is { } reservedModern)
        {
            _presentation.Ids.TryReserveGuid(reservedModern);
        }

        var author = new CommentAuthor(name, initials, legacyId, modernId);
        author.SetColorIndex(colorIndex);
        author.UserId = userId;
        author.ProviderId = providerId;
        AttachLast(author);
        return author;
    }

    /// <summary>Gives an author the IDs that another part of the file has for it, where it has none.</summary>
    /// <param name="author">An author of this collection.</param>
    /// <param name="legacyId">The legacy ID, or <see langword="null"/> for none.</param>
    /// <param name="modernId">The modern ID, or <see langword="null"/> for none.</param>
    /// <returns><see langword="false"/>, and nothing changes, when the author has such an ID already or another author has the same.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="author"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="author"/> is not in this collection.</exception>
    internal bool TryTakeIds(CommentAuthor author, uint? legacyId, Guid? modernId)
    {
        ThrowIfNotMember(author);
        if ((legacyId is { } usedLegacy && (author.LegacyId is not null || IsLegacyIdUsed(usedLegacy)))
            || (modernId is { } usedModern && (author.ModernId is not null || IsModernIdUsed(usedModern))))
        {
            return false;
        }

        if (legacyId is { } legacy)
        {
            _legacyIds.TryReserve(legacy, Journal);
            author.SetLegacyId(legacy);
        }

        if (modernId is { } modern)
        {
            _presentation.Ids.TryReserveGuid(modern);
            author.SetModernId(modern);
        }

        return true;
    }

    /// <summary>Returns whether a legacy author ID was reserved or allocated, also for an author that was removed.</summary>
    /// <param name="id">The ID.</param>
    /// <returns><see langword="true"/> when the ID is used and will not be allocated again.</returns>
    internal bool IsLegacyIdUsed(uint id)
    {
        return _legacyIds.IsUsed(id);
    }

    /// <summary>Returns whether a GUID was reserved or allocated in the presentation, by an author or by anything else.</summary>
    /// <param name="id">The GUID.</param>
    /// <returns><see langword="true"/> when the GUID is used.</returns>
    internal bool IsModernIdUsed(Guid id)
    {
        return _presentation.Ids.IsGuidUsed(id);
    }

    /// <summary>Returns the author with the legacy ID <paramref name="id"/>.</summary>
    /// <param name="id">The <c>p:cmAuthor@id</c>.</param>
    /// <returns>The author, or <see langword="null"/>.</returns>
    internal CommentAuthor? FindByLegacyId(uint id)
    {
        foreach (CommentAuthor author in this)
        {
            if (author.LegacyId == id)
            {
                return author;
            }
        }

        return null;
    }

    /// <summary>Returns the author with the modern ID <paramref name="id"/>.</summary>
    /// <param name="id">The <c>p188:author@id</c>.</param>
    /// <returns>The author, or <see langword="null"/>.</returns>
    internal CommentAuthor? FindByModernId(Guid id)
    {
        foreach (CommentAuthor author in this)
        {
            if (author.ModernId == id)
            {
                return author;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the legacy ID of <paramref name="author"/>, allocating the next one when it has none (storage conversion,
    /// spec 07 section 6.8).
    /// </summary>
    /// <param name="author">An author of this collection.</param>
    /// <returns>The legacy ID.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="author"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="author"/> is not in this collection.</exception>
    internal uint EnsureLegacyId(CommentAuthor author)
    {
        ThrowIfNotMember(author);
        if (author.LegacyId is { } existing)
        {
            return existing;
        }

        uint id = _legacyIds.Allocate(Journal);
        author.SetLegacyId(id);
        return id;
    }

    /// <summary>
    /// Returns the modern ID of <paramref name="author"/>, allocating the next deterministic one when it has none (storage
    /// conversion, spec 07 section 6.8).
    /// </summary>
    /// <param name="author">An author of this collection.</param>
    /// <returns>The modern ID.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="author"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="author"/> is not in this collection.</exception>
    internal Guid EnsureModernId(CommentAuthor author)
    {
        ThrowIfNotMember(author);
        if (author.ModernId is { } existing)
        {
            return existing;
        }

        Guid id = _presentation.Ids.NewCommentAuthorId();
        author.SetModernId(id);
        return id;
    }

    private void ThrowIfNotMember(CommentAuthor author)
    {
        ArgumentNullException.ThrowIfNull(author);
        if (!Contains(author))
        {
            throw new ArgumentException("The comment author is not in the comment authors of this presentation.", nameof(author));
        }
    }
}
