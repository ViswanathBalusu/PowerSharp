// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Objects;

/// <summary>What the target of a linked object was resolved to (spec 15 FR-MED-092).</summary>
/// <param name="Link">The link.</param>
/// <param name="Data">The bytes of the target in the blob store of the presentation, or <see langword="null"/> when it could not be resolved.</param>
/// <param name="Diagnostic">The <c>PS1512</c> information about a target that could not be resolved, or <see langword="null"/>.</param>
/// <remarks>Maps to <c>p:oleObj/p:link</c> (ECMA-376 Part 1, PresentationML).</remarks>
public sealed record LinkedOleResult(LinkedOle Link, BlobId? Data, Diagnostic? Diagnostic)
{
    /// <summary>Gets a value indicating whether the target was resolved.</summary>
    public bool IsResolved => Data is not null;
}

/// <content>Links (T15.07.05, FR-MED-092).</content>
public sealed partial class OleObjectFrame
{
    private bool _isSourceReplaced;

    /// <summary>Gets a value indicating whether the source is another one than the object was read with, so that a save writes it anew.</summary>
    internal bool IsSourceReplaced => _isSourceReplaced;

    /// <summary>
    /// Makes the object a link. Embedded data is no longer part of the object and is not saved with it. The target is stored as it is given and is not opened; the preview stays and shows the object as it was.
    /// </summary>
    /// <param name="target">The target, which may be relative and may name an item in the file behind an exclamation mark.</param>
    /// <param name="updateAutomatically">Whether the consumer updates the object when it opens the presentation (<c>p:link@updateAutomatic</c>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    public void ChangeToLink(Uri target, bool updateAutomatically)
    {
        ArgumentNullException.ThrowIfNull(target);
        SetSource(new LinkedOle(target, updateAutomatically));
    }

    /// <summary>Reads the target of a linked object through a resolver; nothing else in the library opens it, and the object does not change.</summary>
    /// <param name="resolver">The resolver.</param>
    /// <param name="baseUri">The location of the presentation, which a relative target is resolved against, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token that cancels the call.</param>
    /// <returns>The result, or <see langword="null"/> for an embedded object.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resolver"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The frame is not part of a presentation.</exception>
    /// <remarks>Maps to <c>p:oleObj/p:link</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public async ValueTask<LinkedOleResult?> ResolveLinkAsync(IResourceResolver resolver, Uri? baseUri = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        Presentation presentation = Presentation ?? throw new InvalidOperationException("The object is not part of a presentation, so there is no store for what the link leads to.");
        if (_source is not LinkedOle link)
        {
            return null;
        }

        Diagnostic? raised = null;
        IDiagnosticsSink sink = DiagnosticsSinks.Callback(diagnostic =>
        {
            raised = diagnostic.Code == DiagnosticDescriptors.LinkedMediaOrObjectNotResolved.Code ? diagnostic : raised;
            return DiagnosticAction.Continue;
        });
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var cache = new ResourceCache();
        var service = new ResourceResolutionService(new ResourceResolutionOptions { Resolver = resolver, BaseUri = baseUri }, scope, presentation.Blobs, cache);
        string? owner = ElementRef.TryOf(this, out ElementRef? reference) ? reference.ToString() : null;
        ResourceOutcome outcome = await service
            .ResolveAsync(new ResourceReference(ResourceKind.OleObject, ResourcePurpose.Operation, link.Target.OriginalString) { OwnerRef = owner }, cancellationToken)
            .ConfigureAwait(false);
        if (outcome is { IsResolved: true, Blob: { } data })
        {
            return new LinkedOleResult(link, data, null);
        }

        scope.Diagnostics.Report(DiagnosticDescriptors.LinkedMediaOrObjectNotResolved, elementRef: owner);
        return new LinkedOleResult(link, null, raised);
    }

    internal void SetSource(OleObjectSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.Equals(_source))
        {
            ModelProperty.WillSet(this, ref _isSourceReplaced);
            _isSourceReplaced = true;
            _ = ModelProperty.Set(this, ref _source, source);
        }
    }
}
