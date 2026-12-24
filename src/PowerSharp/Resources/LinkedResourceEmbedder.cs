// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Resources;

namespace PowerSharp;

/// <summary>
/// What <see cref="LinkedResourceEmbedder"/> did with the external links of one presentation. The counts add up:
/// <see cref="Considered"/> = <see cref="Embedded"/> + <see cref="Unresolved"/> + <see cref="Declined"/> + <see cref="Retained"/>.
/// </summary>
/// <param name="Considered">The links of the sources that can embed.</param>
/// <param name="Embedded">The links that now hold embedded content; each was reported.</param>
/// <param name="Unresolved">
/// The links whose target the resolver did not provide (denied, not found, too large, timed out, skipped and the rest of
/// <see cref="ResourceOutcomeStatus"/>); they stay links and the resolution service reported each failure.
/// </param>
/// <param name="Declined">The links whose owner refused the content; they stay links.</param>
/// <param name="Retained">The links of a kind that is never embedded (OLE objects, workbooks, stylesheets and the like), and those of parts that are kept as they were read; they were not resolved.</param>
internal readonly record struct LinkedResourceEmbedResult(int Considered, int Embedded, int Unresolved, int Declined, int Retained);

/// <summary>
/// The embedding service of <see cref="LinkedResourceSavePolicy.EmbedResolved"/> (spec 05 section 3.5, FR-DIA-243,
/// T05.11.02): before a writer writes, it resolves each external image and media target with the purpose
/// <see cref="ResourcePurpose.Embed"/>, stores the content in the blob store of the presentation, and asks the model area that owns the
/// link to switch from the link to the embedded content.
/// </summary>
/// <remarks>
/// <para>
/// <b>The resolver.</b> The save uses <see cref="SaveOptions.Resources"/> and nothing kept from the load: the presentation holds no
/// load-time resolver, a created presentation never had one, and IR-DIA-002 puts the resource policy into the options of the
/// operation that fetches. With the default options the resolver denies everything, so <c>EmbedResolved</c> without a resolver embeds
/// nothing and reports each link as denied (PS0530). The embedder never opens a file or a socket; the resolver decides.
/// </para>
/// <para>
/// <b>Which links.</b> Only the links of the registered sources that implement <see cref="IEmbeddableResourceSource"/>, and only those of
/// kind <see cref="ResourceKind.Image"/>, <see cref="ResourceKind.SvgImage"/>, <see cref="ResourceKind.Audio"/> and
/// <see cref="ResourceKind.Video"/> (FR-DIA-243 names images and media). Every other link stays as it is and is counted in
/// <see cref="LinkedResourceEmbedResult.Retained"/>. The links are listed, in registration and model order, before the first
/// switch, so what an owner does to its own list during <see cref="IEmbeddableResourceSource.TryEmbed"/> does not change the walk.
/// </para>
/// <para>
/// <b>Limits and diagnostics.</b> Resolution goes through <see cref="ResourceResolutionService"/>, which applies the scheme policy,
/// <c>MaxExternalResources</c>, <c>MaxExternalResourceBytes</c>, the per-resource timeout, redirects and the byte-limited read into the
/// blob store, and reports each failure as PS0530 to PS0540 once per target and kind. Each conversion is reported as PS0538 with the
/// redacted target, once per owner and target (the catalogue has no code of its own for it; see the spec 05 open question 9). An
/// unresolved link never fails the save (FR-DIA-241); cancellation, the time budget of the operation and a full blob store do.
/// </para>
/// <para>
/// <b>The cache.</b> One <see cref="ResourceCache"/> lives for one call, so a target that several pictures share is resolved once
/// and stored once.
/// </para>
/// </remarks>
internal static class LinkedResourceEmbedder
{
    private const string OctetStream = "application/octet-stream";

    // A resolver that cannot tell the type of a file may declare the generic one; a declared type of another family is refused (PS0531, "type").
    private static readonly string[] s_images = ["image/*", OctetStream];
    private static readonly string[] s_svg = ["image/svg+xml", OctetStream];
    private static readonly string[] s_audio = ["audio/*", OctetStream];
    private static readonly string[] s_video = ["video/*", OctetStream];

    /// <summary>
    /// Embeds the resolvable links of <paramref name="presentation"/> when <see cref="SaveOptions.LinkedResources"/> asks for it; with
    /// <see cref="LinkedResourceSavePolicy.KeepLinks"/> it does nothing at all, not even listing the links.
    /// </summary>
    /// <param name="presentation">The presentation that is about to be written.</param>
    /// <param name="options">The options of the save, validated by the caller.</param>
    /// <param name="scope">The operation of the save: its limits, diagnostics, clock and cancellation.</param>
    /// <param name="cancellationToken">A further token that cancels the embedding.</param>
    /// <returns>What happened to the links.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException">The operation or <paramref name="cancellationToken"/> was cancelled.</exception>
    /// <exception cref="ResourceLimitExceededException">The time budget is spent, or the blob store is full.</exception>
    /// <exception cref="DiagnosticAbortedException">The operation was asked to abort.</exception>
    internal static async ValueTask<LinkedResourceEmbedResult> EmbedAsync(
        Presentation presentation,
        SaveOptions options,
        OperationScope scope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        if (options.LinkedResources != LinkedResourceSavePolicy.EmbedResolved)
        {
            return default;
        }

        List<(IEmbeddableResourceSource Owner, ExternalResourceInfo Item)> links = ListLinks(presentation);
        if (links.Count == 0)
        {
            return default;
        }

        using var cache = new ResourceCache();
        var service = new ResourceResolutionService(options.Resources, scope, presentation.Blobs, cache);
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(1);
        int embedded = 0;
        int unresolved = 0;
        int declined = 0;
        int retained = 0;
        var embedders = new Dictionary<IEmbeddableResourceSource, Func<ExternalResourceInfo, EmbeddedResourceContent, bool>>(ReferenceEqualityComparer.Instance);
        foreach ((IEmbeddableResourceSource owner, ExternalResourceInfo item) in links)
        {
            checkpoint.Check();
            cancellationToken.ThrowIfCancellationRequested();

            // A part that is kept as it was read keeps its links too, so nothing is fetched for it.
            IReadOnlyList<string>? accepted = item.SourcePartName is null ? AcceptedMediaTypes(item.Kind) : null;
            if (accepted is null)
            {
                retained++;
                continue;
            }

            var reference = new ResourceReference(item.Kind, ResourcePurpose.Embed, item.Target)
            {
                OwnerRef = item.OwnerRef,
                RelationshipId = item.RelationshipId,
                AcceptedMediaTypes = accepted,
            };
            ResourceOutcome outcome = await service.ResolveAsync(reference, cancellationToken).ConfigureAwait(false);
            if (!outcome.IsResolved)
            {
                unresolved++;
                continue;
            }

            var content = new EmbeddedResourceContent(outcome.Blob!.Value, outcome.Length, outcome.MediaType);
            if (!embedders.TryGetValue(owner, out Func<ExternalResourceInfo, EmbeddedResourceContent, bool>? embed))
            {
                embed = owner.BeginEmbedding(presentation);
                embedders.Add(owner, embed);
            }

            if (embed(item, content))
            {
                embedded++;
                service.ReportEmbedded(reference, outcome);
            }
            else
            {
                declined++;
            }
        }

        return new LinkedResourceEmbedResult(links.Count, embedded, unresolved, declined, retained);
    }

    /// <summary>
    /// Embeds the resolvable links of <paramref name="presentation"/>, waiting for the resolver; the same as
    /// <see cref="EmbedAsync"/> for the writers that save synchronously. Nothing in the embedder resumes on the caller's context, so a
    /// synchronization context does not deadlock it.
    /// </summary>
    /// <param name="presentation">The presentation that is about to be written.</param>
    /// <param name="options">The options of the save, validated by the caller.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <returns>What happened to the links.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    /// <exception cref="ResourceLimitExceededException">The time budget is spent, or the blob store is full.</exception>
    internal static LinkedResourceEmbedResult Embed(Presentation presentation, SaveOptions options, OperationScope scope)
    {
        return EmbedAsync(presentation, options, scope).AsTask().GetAwaiter().GetResult();
    }

    private static List<(IEmbeddableResourceSource Owner, ExternalResourceInfo Item)> ListLinks(Presentation presentation)
    {
        var links = new List<(IEmbeddableResourceSource, ExternalResourceInfo)>();
        foreach (IExternalResourceSource source in presentation.ExternalResourceSources)
        {
            if (source is not IEmbeddableResourceSource owner)
            {
                continue;
            }

            foreach (ExternalResourceInfo item in source.GetExternalResources(presentation))
            {
                links.Add((owner, item));
            }
        }

        return links;
    }

    private static string[]? AcceptedMediaTypes(ResourceKind kind)
    {
        return kind switch
        {
            ResourceKind.Image => s_images,
            ResourceKind.SvgImage => s_svg,
            ResourceKind.Audio => s_audio,
            ResourceKind.Video => s_video,
            _ => null,
        };
    }
}
