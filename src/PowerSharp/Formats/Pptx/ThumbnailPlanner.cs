// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx;

/// <summary>What a save does with the thumbnail part.</summary>
internal enum ThumbnailAction
{
    /// <summary>The package keeps the loaded thumbnail, if it has one.</summary>
    Keep,

    /// <summary>The package gets no thumbnail.</summary>
    Remove,

    /// <summary>The package gets the rendered thumbnail in the place of the loaded one.</summary>
    Write,
}

/// <summary>The decision of <see cref="ThumbnailPlanner"/>.</summary>
/// <param name="Action">What to do.</param>
/// <param name="Jpeg">The rendered thumbnail of <see cref="ThumbnailAction.Write"/>, else empty.</param>
internal readonly record struct ThumbnailPlan(ThumbnailAction Action, ReadOnlyMemory<byte> Jpeg = default);

/// <summary>How the loaded thumbnail relates to the slide that the saved package shows first.</summary>
internal enum LoadedThumbnail
{
    /// <summary>There is no loaded thumbnail.</summary>
    None,

    /// <summary>It shows the slide as it is.</summary>
    Current,

    /// <summary>The slide changed since the load, or another slide is the first one now.</summary>
    Stale,

    /// <summary>The slide that it shows is not in the package.</summary>
    Foreign,
}

/// <summary>
/// Decides whether a save keeps, removes or renders the thumbnail of the package (spec 21 sections 4.9 and 6.11, FR-PPTX-210 to FR-PPTX-213).
/// </summary>
internal static class ThumbnailPlanner
{
    /// <summary>The name of the part that a rendered thumbnail is written to.</summary>
    internal const string PartName = "/docProps/thumbnail.jpeg";

    /// <summary>Checks the options before anything is written.</summary>
    /// <param name="policy">The policy.</param>
    /// <param name="service">The service, or <see langword="null"/>.</param>
    /// <exception cref="InvalidOperationException">The policy is <see cref="ThumbnailPolicy.Regenerate"/> and there is no service (FR-PPTX-210).</exception>
    internal static void RequireService(ThumbnailPolicy policy, IThumbnailService? service)
    {
        if (policy == ThumbnailPolicy.Regenerate && service is null)
        {
            throw new InvalidOperationException("ThumbnailPolicy.Regenerate needs a thumbnail service in SaveOptions.Layout (FR-PPTX-210).");
        }
    }

    /// <summary>Applies the policy, and renders the thumbnail when it asks for that.</summary>
    /// <param name="policy">The policy.</param>
    /// <param name="service">The service, or <see langword="null"/>.</param>
    /// <param name="slide">The first slide of the save that is not hidden, else the first one; <see langword="null"/> when the package has no slides.</param>
    /// <param name="loaded">The state of the loaded thumbnail.</param>
    /// <param name="scope">The operation of the save, which receives <c>PS2117</c> and <c>PS2122</c>.</param>
    /// <returns>The decision.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The policy is <see cref="ThumbnailPolicy.Regenerate"/> and there is no service (FR-PPTX-210).</exception>
    internal static ThumbnailPlan Plan(ThumbnailPolicy policy, IThumbnailService? service, Slide? slide, LoadedThumbnail loaded, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        RequireService(policy, service);
        if (policy == ThumbnailPolicy.Remove)
        {
            return new ThumbnailPlan(ThumbnailAction.Remove);
        }

        if (policy != ThumbnailPolicy.Preserve && service is not null)
        {
            if (slide is null)
            {
                return new ThumbnailPlan(ThumbnailAction.Remove);
            }

            ReadOnlyMemory<byte> jpeg = Render(service, slide, scope.Cancellation);
            if (jpeg.Span.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8]))
            {
                return new ThumbnailPlan(ThumbnailAction.Write, jpeg);
            }

            scope.Diagnostics.Report(DiagnosticDescriptors.ThumbnailRejected, new DiagnosticLocation(PartName: PartName));
        }

        if (loaded == LoadedThumbnail.Foreign)
        {
            return new ThumbnailPlan(ThumbnailAction.Remove);
        }

        if (loaded == LoadedThumbnail.Stale)
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.ThumbnailStale, new DiagnosticLocation(PartName: PartName));
        }

        return new ThumbnailPlan(ThumbnailAction.Keep);
    }

    // A save is synchronous. Where the thread has a synchronization context, the service runs on the pool, so that a service that returns to its context cannot wait for this thread.
    private static ReadOnlyMemory<byte> Render(IThumbnailService service, Slide slide, CancellationToken cancellationToken)
    {
        var request = new ThumbnailRequest();
        return SynchronizationContext.Current is null
            ? service.RenderThumbnailAsync(slide, request, cancellationToken).AsTask().GetAwaiter().GetResult()
            : Task.Run(() => service.RenderThumbnailAsync(slide, request, cancellationToken).AsTask(), cancellationToken).GetAwaiter().GetResult();
    }
}
