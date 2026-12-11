// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Primitives.Resources;

/// <summary>
/// The content of an external resource that an <see cref="IResourceResolver"/> provides (spec 05 section 3.5, FR-DIA-232): a
/// delegate that opens a stream over the bytes, with what is known about them without reading them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Ownership.</b> Each call of <see cref="OpenAsync"/> returns a stream that belongs to the caller of the delegate, who reads
/// it and disposes it; the resolver does not keep or dispose it. The library calls the delegate at most once for a resolved
/// resource and bounds what it reads with <see cref="ResourceRequest.MaxBytes"/>, whatever <see cref="Length"/> says.
/// </para>
/// <para>
/// <b>Thread safety.</b> The record is immutable. The delegate may be called from any thread and must not depend on the thread
/// that created it. Whether it may be called more than once is up to the creator: the content of <see cref="FromBytes"/> can be
/// opened any number of times and each stream has its own position.
/// </para>
/// <para>
/// Equality compares the delegate by reference, like any record member of a delegate type, so two contents made by separate
/// calls of <see cref="FromBytes"/> are not equal even when their bytes are.
/// </para>
/// </remarks>
/// <param name="OpenAsync">
/// Opens a readable stream over the content. It is never <see langword="null"/>. The stream starts at the first byte; it need not
/// be seekable.
/// </param>
/// <param name="Length">The length of the content in bytes when it is known, otherwise <see langword="null"/>. It is not negative.</param>
/// <param name="MediaType">The media type of the content when it is known, for example <c>image/png</c>, otherwise <see langword="null"/>.</param>
/// <param name="CacheKey">
/// An absolute URI that identifies this content for the cache of the resolution service, or <see langword="null"/> to key the
/// cache by the resolved URI of the request.
/// </param>
public sealed record ResourceContent(Func<CancellationToken, ValueTask<Stream>> OpenAsync, long? Length, string? MediaType, Uri? CacheKey = null)
{
    /// <summary>Gets the delegate that opens a stream over the content; never <see langword="null"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public Func<CancellationToken, ValueTask<Stream>> OpenAsync { get; init; } = OpenAsync ?? throw new ArgumentNullException(nameof(OpenAsync));

    /// <summary>Gets the length of the content in bytes when it is known, otherwise <see langword="null"/>; it is not negative.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public long? Length { get; init; } = Length is < 0 ? throw new ArgumentOutOfRangeException(nameof(Length), Length, "The value must not be negative.") : Length;

    /// <summary>
    /// Creates content from bytes that are already in memory.
    /// </summary>
    /// <param name="bytes">The bytes. They are copied, so the caller may reuse or change its buffer afterwards.</param>
    /// <param name="mediaType">The media type of the bytes, or <see langword="null"/> when it is not known.</param>
    /// <returns>
    /// Content whose <see cref="Length"/> is the number of bytes and whose <see cref="OpenAsync"/> returns, on every call, a new
    /// read-only, seekable <see cref="MemoryStream"/> over a private copy of the bytes. It completes synchronously and throws
    /// <see cref="OperationCanceledException"/> when its token is already canceled.
    /// </returns>
    public static ResourceContent FromBytes(ReadOnlyMemory<byte> bytes, string? mediaType)
    {
        byte[] copy = bytes.ToArray();

        return new ResourceContent(
            cancellationToken =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return new ValueTask<Stream>(new MemoryStream(copy, 0, copy.Length, writable: false, publiclyVisible: false));
            },
            copy.Length,
            mediaType);
    }
}
