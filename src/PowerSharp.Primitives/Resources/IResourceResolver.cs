// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Primitives.Resources;

/// <summary>
/// Supplies the content of a resource that lies outside the document package: a linked picture, a linked media file, an external
/// workbook, an external stylesheet (spec 05 section 3.5, FR-DIA-230). PowerSharp reaches external content only through this
/// interface, and its default is <see cref="ResourceResolvers.DenyAll"/>, so a caller that sets no resolver never causes file or network
/// access. Loading a document never asks a resolver for anything (FR-DIA-231); requests happen only when content is needed.
/// </summary>
/// <remarks>
/// <para>
/// <b>Thread safety.</b> An implementation must be thread-safe: PowerSharp may call <see cref="ResolveAsync"/> from several
/// threads at once, for different requests and, when caching is off, for the same one. The library keeps no lock around a call.
/// </para>
/// <para>
/// <b>Answering.</b> The result says what to do with the request (<see cref="ResourceResolution"/>). A resolver answers
/// <see cref="ResourceResolution.UseDefault"/> for a target it does not handle, so that the next resolver of a chain can; it
/// answers <see cref="ResourceResolution.Denied"/> or <see cref="ResourceResolution.NotFound"/> instead of throwing for an
/// expected failure. An exception other than <see cref="System.OperationCanceledException"/> is caught by the library, reported
/// and treated as not found (FR-DIA-240); the caller's cancellation propagates.
/// </para>
/// <para>
/// <b>Ownership of streams.</b> A resolver hands out content through <see cref="ResourceContent"/>, which opens a stream when
/// asked. The stream that <see cref="ResourceContent.OpenAsync"/> returns belongs to the caller of that delegate, normally the
/// resolution service, which reads it up to <see cref="ResourceRequest.MaxBytes"/> and disposes it. A resolver never keeps a
/// stream it returned, never disposes one after returning it, and does not assume that the stream is read to the end.
/// </para>
/// <para>
/// <b>Cancellation and limits.</b> A resolver observes the token: it carries the caller's cancellation and the per-resource timeout.
/// It may refuse a request whose content is longer than <see cref="ResourceRequest.MaxBytes"/> early, but the library enforces the
/// limit itself (FR-DIA-237), so a resolver need not.
/// </para>
/// </remarks>
public interface IResourceResolver
{
    /// <summary>Resolves one request.</summary>
    /// <param name="request">What is asked for and why. It is immutable and is not kept by the library after the call.</param>
    /// <param name="cancellationToken">
    /// A token that is canceled when the caller cancels the operation or when the per-resource timeout elapses.
    /// </param>
    /// <returns>
    /// The answer: the content, a redirect, a denial, a miss, an intentional absence or the request to try the next resolver.
    /// It is never <see langword="null"/>.
    /// </returns>
    ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken);
}
