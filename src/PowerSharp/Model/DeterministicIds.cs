// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp;

/// <summary>
/// The deterministic identifier service of one presentation: the ID seed, the GUIDs of sections, modern comments and
/// comment authors, custom XML items and fields, and the creation IDs of pages (spec 07 section 6.10, FR-DOM-006,
/// FR-DOM-150).
/// </summary>
/// <remarks>
/// <para>
/// Nothing here reads randomness or the wall clock, so the same seed gives the same identifiers in the same order on
/// every machine (constraint C8, IR-ARC-009). The seed is chosen once, when the presentation is created or loaded:
/// <see cref="ForCreate"/> takes <see cref="CreateOptions.IdSeed"/> or derives a seed from the <see cref="TimeProvider"/>
/// of the options, and <see cref="ForLoad"/> takes <see cref="LoadOptions.IdSeed"/> or derives a seed from the bytes of
/// the main part. The seed is not written to the file: loading the same bytes again gives the same seed, so a loaded
/// presentation allocates the same new identifiers every time. The presentation owns one instance for its lifetime.
/// </para>
/// <para>
/// GUIDs are UUID version 5 values with the seed as namespace and the name <c>kind:counter</c> (see
/// <see cref="GuidIdAllocator"/>). Creation IDs (<c>p14:creationId</c>, an unsigned 32-bit integer) are the first four
/// bytes, read as a big-endian unsigned integer, of SHA-256 over the 16 bytes of the seed in RFC 9562 network order
/// followed by the UTF-8 name <c>creationId:counter</c>, where the counter starts at 1. A candidate that is 0 or already
/// used is skipped, and the counter still advances, so counters only increase and a skipped value is never retried.
/// Identifiers read from a file are reserved and keep their value.
/// </para>
/// <para>
/// A transaction that is rolled back gives back every identifier that was handed out or reserved while it was open, so that a dry run and the
/// real run after it give the same ones (spec 38 FR-AIX-034); undo and redo give none back.
/// </para>
/// <para>The service is not thread-safe; mutation of a presentation is single-threaded (spec 01 section 8).</para>
/// </remarks>
internal sealed class DeterministicIds
{
    /// <summary>The kind name of section IDs (<c>p14:section@id</c>, FR-DOM-150).</summary>
    internal const string SectionKind = GuidIdAllocator.SectionKind;

    /// <summary>The kind name of modern comment IDs.</summary>
    internal const string CommentKind = GuidIdAllocator.CommentKind;

    /// <summary>The kind name of modern comment-author IDs.</summary>
    internal const string CommentAuthorKind = GuidIdAllocator.CommentAuthorKind;

    /// <summary>The kind name of custom XML item IDs.</summary>
    internal const string CustomXmlItemKind = "customXmlItem";

    /// <summary>The kind name of the GUIDs of automatic date, slide-number and other fields.</summary>
    internal const string FieldKind = "field";

    /// <summary>The name that precedes the counter when a creation ID is hashed.</summary>
    internal const string CreationIdKind = "creationId";

    /// <summary>The prefix of the text hashed to derive the seed of a presentation made by <c>Create</c>.</summary>
    internal const string CreateSeedPrefix = "PowerSharp/Create/";

    private readonly GuidIdAllocator _guids;
    private readonly HashSet<uint> _creationIds = [];
    private long _creationIdCounter;
    private Presentation? _presentation;

    /// <summary>Initializes the service for <paramref name="seed"/>.</summary>
    /// <param name="seed">The ID seed of the presentation.</param>
    internal DeterministicIds(Guid seed)
    {
        _guids = new GuidIdAllocator(seed);
    }

    /// <summary>Gets the ID seed of the presentation.</summary>
    internal Guid Seed => _guids.Seed;

    private IAllocatorJournal? Journal => ModelJournal.FindAllocators(_presentation);

    /// <summary>Gets the number of creation IDs reserved or allocated so far.</summary>
    internal int CreationIdCount => _creationIds.Count;

    /// <summary>Gets the number of GUIDs reserved or allocated so far.</summary>
    internal int GuidCount => _guids.Count;

    /// <summary>
    /// Creates the service of a new presentation: the seed is <see cref="CreateOptions.IdSeed"/> when given, otherwise
    /// <see cref="SeedFromCreateTime"/> of the <see cref="CreateOptions.TimeProvider"/>.
    /// </summary>
    /// <param name="options">The options of <c>Create</c>, or <see langword="null"/> for the defaults.</param>
    /// <returns>The service.</returns>
    internal static DeterministicIds ForCreate(CreateOptions? options)
    {
        options ??= new CreateOptions();
        Guid seed = options.IdSeed ?? SeedFromCreateTime(options.TimeProvider);
        return new DeterministicIds(seed);
    }

    /// <summary>
    /// Creates the service of a loaded presentation: the seed is <see cref="LoadOptions.IdSeed"/> when given, otherwise
    /// <see cref="SeedFromMainPart(ReadOnlySpan{byte})"/> of the bytes of the main part (the presentation part, the <c>content.xml</c> of
    /// ODP or the PowerPoint Document stream).
    /// </summary>
    /// <param name="options">The options of <c>Load</c>, or <see langword="null"/> for the defaults.</param>
    /// <param name="mainPart">The bytes of the main part exactly as stored in the file.</param>
    /// <returns>The service.</returns>
    internal static DeterministicIds ForLoad(LoadOptions? options, ReadOnlySpan<byte> mainPart)
    {
        Guid seed = options?.IdSeed ?? SeedFromMainPart(mainPart);
        return new DeterministicIds(seed);
    }

    /// <summary>Derives the seed of a loaded file: the first 16 bytes of SHA-256 over the bytes of its main part.</summary>
    /// <param name="mainPart">The bytes of the main part.</param>
    /// <returns>The seed.</returns>
    internal static Guid SeedFromMainPart(ReadOnlySpan<byte> mainPart)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(mainPart, hash);
        return new Guid(hash[..16], bigEndian: true);
    }

    /// <summary>Derives the seed of a loaded file from a stream over its main part, without holding the part in memory.</summary>
    /// <param name="mainPart">The stream, which is read to its end.</param>
    /// <returns>The seed, equal to that of <see cref="SeedFromMainPart(ReadOnlySpan{byte})"/> for the same bytes.</returns>
    internal static Guid SeedFromMainPart(Stream mainPart)
    {
        ArgumentNullException.ThrowIfNull(mainPart);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(mainPart, hash);
        return new Guid(hash[..16], bigEndian: true);
    }

    /// <summary>
    /// Derives the seed of a new presentation: the first 16 bytes of SHA-256 over <see cref="CreateSeedPrefix"/> followed
    /// by the UTC ticks of the clock as invariant decimal digits.
    /// </summary>
    /// <param name="timeProvider">The clock of <see cref="CreateOptions.TimeProvider"/>.</param>
    /// <returns>The seed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="timeProvider"/> is <see langword="null"/>.</exception>
    internal static Guid SeedFromCreateTime(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        long ticks = timeProvider.GetUtcNow().UtcTicks;
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(CreateSeedPrefix + ticks.ToString(CultureInfo.InvariantCulture)), hash);
        return new Guid(hash[..16], bigEndian: true);
    }

    /// <summary>Makes <paramref name="presentation"/> the owner of the service, whose open transaction then journals the identifiers. The presentation calls it once.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>This service.</returns>
    internal DeterministicIds AttachTo(Presentation presentation)
    {
        _presentation = presentation;
        return this;
    }

    /// <summary>Allocates the next section ID (FR-DOM-150).</summary>
    /// <returns>The GUID.</returns>
    internal Guid NewSectionId()
    {
        return _guids.Allocate(SectionKind, Journal);
    }

    /// <summary>Allocates the next ID of a modern comment.</summary>
    /// <returns>The GUID.</returns>
    internal Guid NewCommentId()
    {
        return _guids.Allocate(CommentKind, Journal);
    }

    /// <summary>Allocates the next ID of a modern comment author.</summary>
    /// <returns>The GUID.</returns>
    internal Guid NewCommentAuthorId()
    {
        return _guids.Allocate(CommentAuthorKind, Journal);
    }

    /// <summary>Allocates the next ID of a custom XML item.</summary>
    /// <returns>The GUID.</returns>
    internal Guid NewCustomXmlItemId()
    {
        return _guids.Allocate(CustomXmlItemKind, Journal);
    }

    /// <summary>Allocates the next GUID of a field.</summary>
    /// <returns>The GUID.</returns>
    internal Guid NewFieldId()
    {
        return _guids.Allocate(FieldKind, Journal);
    }

    /// <summary>Allocates the next GUID of a caller-defined <paramref name="kind"/>.</summary>
    /// <param name="kind">The kind; it is part of the hashed name and each kind has its own counter.</param>
    /// <returns>The GUID.</returns>
    /// <exception cref="ArgumentException"><paramref name="kind"/> is <see langword="null"/> or empty.</exception>
    internal Guid NewGuid(string kind)
    {
        return _guids.Allocate(kind, Journal);
    }

    /// <summary>Returns whether <paramref name="id"/> was reserved or allocated.</summary>
    /// <param name="id">The GUID.</param>
    /// <returns><see langword="true"/> when the GUID is used.</returns>
    internal bool IsGuidUsed(Guid id)
    {
        return _guids.IsUsed(id);
    }

    /// <summary>Marks a GUID read from a file as used; it keeps its value.</summary>
    /// <param name="id">The GUID.</param>
    /// <returns><see langword="true"/> when it is now reserved; <see langword="false"/> when it was already used.</returns>
    internal bool TryReserveGuid(Guid id)
    {
        return _guids.TryReserve(id, Journal);
    }

    /// <summary>Returns whether <paramref name="id"/> was reserved or allocated as a creation ID.</summary>
    /// <param name="id">The creation ID.</param>
    /// <returns><see langword="true"/> when the ID is used.</returns>
    internal bool IsCreationIdUsed(uint id)
    {
        return _creationIds.Contains(id);
    }

    /// <summary>Marks a creation ID read from a file as used; it keeps its value.</summary>
    /// <param name="id">The creation ID.</param>
    /// <returns>
    /// <see langword="true"/> when it is now reserved; <see langword="false"/> when it is 0, which is never valid, or was
    /// already used, so the caller can replace it with <see cref="NewCreationId"/> and report the repair.
    /// </returns>
    internal bool TryReserveCreationId(uint id)
    {
        if (id == 0 || !_creationIds.Add(id))
        {
            return false;
        }

        Journal?.Reserved(_creationIds, id);
        return true;
    }

    /// <summary>Allocates the next creation ID: not 0 and not used, from the next counter value that gives one.</summary>
    /// <returns>The creation ID.</returns>
    internal uint NewCreationId()
    {
        Span<byte> input = stackalloc byte[16 + 32];
        _ = _guids.Seed.TryWriteBytes(input, bigEndian: true, out _);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        long previous = _creationIdCounter;
        while (true)
        {
            _creationIdCounter++;
            string name = CreationIdKind + ":" + _creationIdCounter.ToString(CultureInfo.InvariantCulture);
            int length = 16 + Encoding.UTF8.GetBytes(name, input[16..]);
            SHA256.HashData(input[..length], hash);
            uint candidate = BinaryPrimitives.ReadUInt32BigEndian(hash);
            if (TryReserveCreationId(candidate))
            {
                Journal?.CounterAdvanced(this, ref _creationIdCounter, previous);
                return candidate;
            }
        }
    }
}
