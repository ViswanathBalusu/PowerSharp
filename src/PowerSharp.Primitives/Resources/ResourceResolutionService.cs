// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Primitives.Resources;

/// <summary>
/// A reference to external content that an operation needs (spec 05 section 6.6 step 1): the target as written and where it came
/// from. The resolution service turns it into a <see cref="ResourceRequest"/> (FR-DIA-232).
/// </summary>
/// <param name="Kind">The kind of content.</param>
/// <param name="Purpose">Why the content is needed.</param>
/// <param name="Target">The target exactly as the document or the caller wrote it.</param>
public sealed record ResourceReference(ResourceKind Kind, ResourcePurpose Purpose, string Target)
{
    /// <summary>Gets the target as written; never <see langword="null"/>.</summary>
    public string Target { get; init; } = Target ?? throw new ArgumentNullException(nameof(Target));

    /// <summary>Gets the part that holds the reference, or <see langword="null"/>.</summary>
    public string? SourcePartName { get; init; }

    /// <summary>Gets the relationship ID of the reference, or <see langword="null"/>.</summary>
    public string? RelationshipId { get; init; }

    /// <summary>Gets the reference of the owning model element, or <see langword="null"/>.</summary>
    public string? OwnerRef { get; init; }

    /// <summary>Gets the media types the caller can use; empty accepts any.</summary>
    public IReadOnlyList<string> AcceptedMediaTypes { get; init; } = [];
}

/// <summary>How a <see cref="ResourceReference"/> ended (spec 05 section 6.6 step 7), with the diagnostic each status is reported with.</summary>
public enum ResourceOutcomeStatus
{
    /// <summary>The content is in the blob store; PS0538 when a redirect substituted it.</summary>
    Resolved,

    /// <summary>The resolver skipped the resource on purpose; no diagnostic.</summary>
    Skipped,

    /// <summary>The policy, the sandbox or the resolver denied it, or no resolver of the chain answered (PS0530).</summary>
    Denied,

    /// <summary>The resolver found no content (PS0531).</summary>
    NotFound,

    /// <summary>The content has a media type that the request does not accept (PS0531, reason "type").</summary>
    UnacceptableMediaType,

    /// <summary>The content exceeds <c>MaxExternalResourceBytes</c> (PS0532).</summary>
    TooLarge,

    /// <summary>The request took longer than <see cref="ResourceResolutionOptions.PerResourceTimeout"/> (PS0533); treated as not found.</summary>
    TimedOut,

    /// <summary>The target, a redirect target or a data URI is malformed (PS0534).</summary>
    InvalidTarget,

    /// <summary>The scheme is not allowed (PS0535).</summary>
    SchemeNotAllowed,

    /// <summary>The resolver or its content threw (PS0536); treated as not found.</summary>
    ResolverFailed,

    /// <summary>More than <see cref="ResourceResolutionOptions.MaxRedirects"/> redirects (PS0537).</summary>
    RedirectLimit,

    /// <summary><c>MaxExternalResources</c> was reached and the request was skipped (PS0540, once per operation).</summary>
    QuotaReached,
}

/// <summary>
/// The outcome of one resolution by <see cref="ResourceResolutionService"/>; only <see cref="ResourceOutcomeStatus.Resolved"/> carries
/// content, as a blob of the blob store that the service was given. The service creates outcomes; they are immutable and may be shared
/// between the requests of several operations through the cache.
/// </summary>
public sealed record ResourceOutcome
{
    internal ResourceOutcome(ResourceOutcomeStatus status)
    {
        Status = status;
    }

    /// <summary>Gets how the resolution ended.</summary>
    public ResourceOutcomeStatus Status { get; }

    /// <summary>Gets the blob that holds the content when resolved, otherwise <see langword="null"/>.</summary>
    public BlobId? Blob { get; internal init; }

    /// <summary>Gets the length of the content in bytes when resolved, otherwise zero.</summary>
    public long Length { get; internal init; }

    /// <summary>Gets the media type that the resolver or the data URI declared, or <see langword="null"/> when none was declared.</summary>
    public string? MediaType { get; internal init; }

    /// <summary>Gets the absolute URI that was requested last, or <see langword="null"/> (a data URI, a relative target without a base).</summary>
    public Uri? ResolvedUri { get; internal init; }

    /// <summary>Gets the redirect target as written when the content came through a redirect, otherwise <see langword="null"/>.</summary>
    public string? Substitute { get; internal init; }

    /// <summary>
    /// Gets the reason of a denial or an absence, the scheme that was refused, or the type name of the exception of a failed resolver;
    /// <see langword="null"/> otherwise. It never holds content of the resource or an exception message.
    /// </summary>
    public string? Detail { get; internal init; }

    /// <summary>Gets a value that tells whether the content is available in <see cref="Blob"/>.</summary>
    public bool IsResolved => Status == ResourceOutcomeStatus.Resolved;
}

/// <summary>
/// The resource resolution service of one operation (spec 05 section 6.6, FR-DIA-231, FR-DIA-233, FR-DIA-236 to FR-DIA-242): it applies
/// the scheme policy, decodes data URIs, counts requests against <c>MaxExternalResources</c>, asks the resolver of the options with a
/// per-resource timeout, follows redirects, reads provided content through <see cref="LimitedReadStream"/> into the blob store, caches
/// the outcomes in the presentation's <see cref="ResourceCache"/>, and reports each outcome once per target and kind.
/// </summary>
/// <remarks>
/// <para>
/// Only the operations that need content create a service (render, export, embed, import, link-checking lint, or an explicit request
/// of the caller); loading never does (FR-DIA-231). The cancellation of the operation, its <c>MaxDuration</c> and the abort flag of its
/// diagnostics are checked before every resolver call (spec 05 section 6.4). An <see cref="OperationCanceledException"/> for the caller's
/// token propagates (FR-DIA-240), as does a limit failure of the blob store; everything else ends as an outcome, so an unresolved
/// resource never fails the operation (FR-DIA-241).
/// </para>
/// <para>
/// Counting: a request counts once per distinct key (resolved URI and kind) per operation, also when it is answered from the cache;
/// each redirect target is a request of its own. Data URIs are decoded without a request and are not counted. When the quota is spent,
/// later keys are skipped with PS0540, which is reported once per operation.
/// </para>
/// <para>
/// Caching: with <see cref="ResourceResolutionOptions.CacheResults"/>, concurrent requests for one key share one resolver call. Answers of
/// the resolver (content, denial, absence, skip) are kept for later operations; outcomes that depend on the operation (timeouts, resolver
/// failures, size and media-type rejections, limits of the options) are given to the requests that waited and then forgotten. When the
/// operation fails, the entries it created are released (spec 05 section 6.7).
/// </para>
/// <para>The service is thread-safe; the workers of one operation share it.</para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ResourceResolutionService
{
    private const string DataScheme = "data";
    private const string NoResolverReason = "No resolver handled the request.";
    private const string MediaTypeReason = "type";
    private const string QuotaDeduplicationKey = "quota";

    private static readonly string s_nullResultType = typeof(InvalidOperationException).FullName!;

    private readonly ResourceResolutionOptions _options;
    private readonly OperationScope _scope;
    private readonly BlobStore _blobs;
    private readonly ResourceCache _cache;
    private readonly DiagnosticsReporter _quiet = new(DiagnosticsSinks.Null) { EmitTelemetry = false };
    private readonly long _maxRequests;
    private readonly long _maxBytes;
    private readonly Lock _gate = new();
    private readonly Dictionary<ResourceCacheKey, bool> _counted = [];
    private readonly ConcurrentDictionary<(string Target, ResourceKind Kind), byte> _reported = new();
    private long _requestCount;
    private int _quotaReported;

    /// <summary>Initializes the service of one operation.</summary>
    /// <param name="options">The resource policy of the operation.</param>
    /// <param name="scope">The operation: its limits, diagnostics, cancellation and clock.</param>
    /// <param name="blobs">The blob store that receives resolved content (the presentation's).</param>
    /// <param name="cache">The presentation's cache.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    public ResourceResolutionService(ResourceResolutionOptions options, OperationScope scope, BlobStore blobs, ResourceCache cache)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(cache);
        options.Validate();

        _options = options;
        _scope = scope;
        _blobs = blobs;
        _cache = cache;
        _maxRequests = scope.Limits.MaxExternalResources;
        _maxBytes = scope.Limits.MaxExternalResourceBytes;
        scope.RegisterCleanup(ReleaseIfFailed);
    }

    /// <summary>Gets the number of requests that counted against <c>MaxExternalResources</c> so far.</summary>
    public long RequestCount
    {
        get
        {
            lock (_gate)
            {
                return _requestCount;
            }
        }
    }

    /// <summary>Resolves a reference and reports its outcome once per target and kind (spec 05 section 6.6).</summary>
    /// <param name="reference">The reference.</param>
    /// <param name="cancellationToken">
    /// A token that cancels this request in addition to the cancellation of the operation (<see cref="OperationScope.Cancellation"/>),
    /// for example when the page that needs the resource is no longer wanted.
    /// </param>
    /// <returns>The outcome; resolved content is in the blob store.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the operation, or <paramref name="cancellationToken"/> was cancelled.</exception>
    /// <exception cref="ResourceLimitExceededException">The time budget of the operation is spent, or the blob store is full.</exception>
    /// <exception cref="DiagnosticAbortedException">The operation was asked to abort.</exception>
    /// <exception cref="ObjectDisposedException">The cache or the blob store was disposed.</exception>
    public async ValueTask<ResourceOutcome> ResolveAsync(ResourceReference reference, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        using CancellationTokenSource? linked = cancellationToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(_scope.Cancellation, cancellationToken)
            : null;
        var call = new Call(reference, cancellationToken, linked?.Token ?? _scope.Cancellation);
        ResourceOutcome outcome = await ResolveCoreAsync(call).ConfigureAwait(false);
        Report(reference, outcome);
        return outcome;
    }

    /// <summary>
    /// Reports that the content of a resolved reference now stands in place of the link that named it (spec 05 FR-DIA-243,
    /// <c>LinkedResourceSavePolicy.EmbedResolved</c>), as PS0538 with the redacted target and a description of the embedded content.
    /// It is reported once per owner and target, and only for a resolved outcome. The failures of the resolution have been reported by
    /// <see cref="ResolveAsync"/> already.
    /// </summary>
    /// <param name="reference">The reference that was resolved.</param>
    /// <param name="outcome">Its outcome, which must be <see cref="ResourceOutcomeStatus.Resolved"/>; any other outcome is ignored.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void ReportEmbedded(ResourceReference reference, ResourceOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(outcome);
        DiagnosticsReporter diagnostics = _scope.Diagnostics;
        if (!outcome.IsResolved || !diagnostics.IsEnabled(DiagnosticDescriptors.ResourceSubstituted))
        {
            return;
        }

        string mediaType = string.IsNullOrWhiteSpace(outcome.MediaType) ? "unknown type" : MessageText.Sanitize(outcome.MediaType);
        string substitute = string.Concat("embedded content (", mediaType, ", ", MessageText.Invariant(outcome.Length), " bytes)");
        ReadOnlySpan<KeyValuePair<string, string>> arguments =
        [
            new KeyValuePair<string, string>("target", ResourceDiagnostics.Target(reference.Target)),
            new KeyValuePair<string, string>("substitute", substitute),
        ];
        string deduplicationKey = string.Concat("embedded\n", reference.Kind.ToString(), "\n", reference.OwnerRef, "\n", reference.Target);
        diagnostics.Report(DiagnosticDescriptors.ResourceSubstituted, Location(reference), arguments, deduplicationKey, reference.OwnerRef);
    }

    private static bool IsCacheable(ResourceOutcome outcome)
    {
        return outcome.Status is ResourceOutcomeStatus.Resolved or ResourceOutcomeStatus.Denied
            or ResourceOutcomeStatus.NotFound or ResourceOutcomeStatus.Skipped;
    }

    // "image/png" against "image/png", "image/*" and "*/*", without regard to case and parameters; an unknown type is accepted.
    private static bool IsAccepted(string? mediaType, IReadOnlyList<string> accepted)
    {
        if (accepted.Count == 0 || string.IsNullOrWhiteSpace(mediaType))
        {
            return true;
        }

        ReadOnlySpan<char> essence = Essence(mediaType);
        foreach (string candidate in accepted)
        {
            ReadOnlySpan<char> wanted = Essence(candidate);
            if (wanted.SequenceEqual("*/*") || essence.Equals(wanted, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (wanted.EndsWith("/*", StringComparison.Ordinal)
                && essence.StartsWith(wanted[..^1], StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static ReadOnlySpan<char> Essence(string? mediaType)
    {
        ReadOnlySpan<char> text = mediaType;
        int semicolon = text.IndexOf(';');
        return (semicolon < 0 ? text : text[..semicolon]).Trim();
    }

    private static ResourceCacheKey KeyOf(Uri? resolvedUri, string target, ResourceKind kind)
    {
        if (resolvedUri is null)
        {
            // A relative target without a base; the marker keeps it apart from every absolute URI.
            return new ResourceCacheKey("\0" + target, kind);
        }

        string normalized;
        try
        {
            normalized = ResourceUris.Normalize(resolvedUri);
        }
        catch (ArgumentException)
        {
            normalized = resolvedUri.AbsoluteUri;
        }

        return new ResourceCacheKey(normalized, kind);
    }

    // A task that was abandoned on timeout must not surface later as an unobserved exception.
    private static void Observe(Task task)
    {
        _ = task.ContinueWith(
            static completed => _ = completed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    // Waits for a value task under a token, also when the code behind it ignores the token (a resolver that hangs).
    private static async ValueTask<T> AwaitAsync<T>(ValueTask<T> pending, CancellationToken token)
    {
        if (pending.IsCompleted)
        {
            return await pending.ConfigureAwait(false);
        }

        Task<T> task = pending.AsTask();
        try
        {
            return await task.WaitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested && !task.IsCompleted)
        {
            Observe(task);
            throw;
        }
    }

    private static DiagnosticLocation? Location(ResourceReference reference)
    {
        return reference.SourcePartName is null ? null : new DiagnosticLocation(reference.SourcePartName);
    }

    /// <summary>
    /// Looks at the caller's token, the <c>MaxDuration</c> timer and the abort flag, and throws as spec 05 section 6.4 says; then at the
    /// token of the request.
    /// </summary>
    private void Checkpoint(Call call)
    {
        _scope.CreateCheckpoint(1).Check();
        call.Request.ThrowIfCancellationRequested();
    }

    private void ReleaseIfFailed()
    {
        if (!_scope.Succeeded)
        {
            _ = _cache.RemoveCreatedBy(this);
        }
    }

    /// <summary>Counts a key against <c>MaxExternalResources</c> once per operation; <see langword="false"/> when the quota is spent.</summary>
    private bool TryCount(ResourceCacheKey key)
    {
        lock (_gate)
        {
            if (_counted.TryGetValue(key, out bool allowed))
            {
                return allowed;
            }

            allowed = _requestCount < _maxRequests;
            if (allowed)
            {
                _requestCount++;
            }

            _counted[key] = allowed;
            return allowed;
        }
    }

    private async ValueTask<ResourceOutcome> ResolveCoreAsync(Call call)
    {
        // Steps 1 to 3: the target, its resolution against the base URI and the scheme policy; data URIs are decoded here.
        ResourceReference reference = call.Reference;
        Checkpoint(call);
        ResourceTargetCheck check = ResourceUris.Evaluate(reference.Target, _options.BaseUri, _options.AllowedSchemes);
        switch (check.Outcome)
        {
            case ResourceTargetOutcome.Malformed:
                return new ResourceOutcome(ResourceOutcomeStatus.InvalidTarget);
            case ResourceTargetOutcome.SchemeNotAllowed:
                return new ResourceOutcome(ResourceOutcomeStatus.SchemeNotAllowed) { Detail = check.Scheme };
        }

        if (check.Scheme == DataScheme && _options.DecodeDataUris)
        {
            return DecodeData(reference.Target, reference, substitute: null);
        }

        // Step 4: the quota, then the cache.
        ResourceCacheKey key = KeyOf(check.ResolvedUri, reference.Target, reference.Kind);
        if (!TryCount(key))
        {
            return new ResourceOutcome(ResourceOutcomeStatus.QuotaReached);
        }

        if (!_options.CacheResults)
        {
            return await ResolveWithTimeoutAsync(call, check.ResolvedUri).ConfigureAwait(false);
        }

        while (true)
        {
            Checkpoint(call);
            if (_cache.TryBegin(key, this, out ResourceCache.Entry entry))
            {
                ResourceOutcome result;
                try
                {
                    result = await ResolveWithTimeoutAsync(call, check.ResolvedUri).ConfigureAwait(false);
                }
                catch
                {
                    _cache.Abandon(entry);
                    throw;
                }

                _cache.Complete(entry, result, IsCacheable(result));
                return result;
            }

            ResourceOutcome shared;
            try
            {
                shared = await entry.Task.WaitAsync(call.Operation).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!call.Operation.IsCancellationRequested)
            {
                // The owner abandoned the entry (its operation was cancelled); ask again, perhaps as the new owner.
                continue;
            }
            catch (OperationCanceledException)
            {
                Checkpoint(call);
                throw;
            }

            return Adapt(shared, reference);
        }
    }

    // A shared outcome was made for another request; the byte limit and the media types of this one still apply.
    private ResourceOutcome Adapt(ResourceOutcome shared, ResourceReference reference)
    {
        if (!shared.IsResolved)
        {
            return shared;
        }

        if (shared.Length > _maxBytes)
        {
            return new ResourceOutcome(ResourceOutcomeStatus.TooLarge) { ResolvedUri = shared.ResolvedUri };
        }

        return IsAccepted(shared.MediaType, reference.AcceptedMediaTypes)
            ? shared
            : new ResourceOutcome(ResourceOutcomeStatus.UnacceptableMediaType) { ResolvedUri = shared.ResolvedUri, MediaType = shared.MediaType };
    }

    private async ValueTask<ResourceOutcome> ResolveWithTimeoutAsync(Call call, Uri? resolvedUri)
    {
        // Step 5: one timeout for the request, its redirects and the reading of its content (FR-DIA-238).
        using var timeout = new CancellationTokenSource(_options.PerResourceTimeout, _scope.TimeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(call.Operation, timeout.Token);
        try
        {
            return await FollowAsync(call, resolvedUri, linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !call.Operation.IsCancellationRequested)
        {
            return new ResourceOutcome(ResourceOutcomeStatus.TimedOut) { ResolvedUri = resolvedUri };
        }
        catch (OperationCanceledException) when (call.Operation.IsCancellationRequested)
        {
            // The caller's token (OperationCanceledException) or MaxDuration (PS0512); the checkpoint tells them apart.
            Checkpoint(call);
            throw;
        }
    }

    private async ValueTask<ResourceOutcome> FollowAsync(Call call, Uri? resolvedUri, CancellationToken token)
    {
        ResourceReference reference = call.Reference;
        Uri? current = resolvedUri;
        string written = reference.Target;
        string? substitute = null;
        int redirects = 0;
        while (true)
        {
            Checkpoint(call);
            token.ThrowIfCancellationRequested();
            var request = new ResourceRequest(
                reference.Kind,
                reference.Purpose,
                written,
                current,
                _options.BaseUri,
                reference.SourcePartName,
                reference.RelationshipId,
                reference.OwnerRef,
                reference.AcceptedMediaTypes,
                _maxBytes);

            (ResourceResolution? result, string? failure) = await InvokeAsync(request, token).ConfigureAwait(false);
            if (failure is not null)
            {
                return new ResourceOutcome(ResourceOutcomeStatus.ResolverFailed) { ResolvedUri = current, Detail = failure };
            }

            switch (result)
            {
                case ResourceResolution.Provided provided:
                    {
                        ResourceOutcome read = await ReadAsync(provided.Content, reference, current, token).ConfigureAwait(false);
                        if (read.IsResolved)
                        {
                            AddAliases(provided.Content, reference.Kind, read, substitute is null ? null : current);
                        }

                        return read with { Substitute = read.IsResolved ? substitute : null };
                    }

                case ResourceResolution.Redirect redirect:
                    {
                        if (redirects >= _options.MaxRedirects)
                        {
                            return new ResourceOutcome(ResourceOutcomeStatus.RedirectLimit) { ResolvedUri = current };
                        }

                        redirects++;
                        string next = redirect.Target.OriginalString;
                        ResourceTargetCheck check = ResourceUris.Evaluate(next, current ?? _options.BaseUri, _options.AllowedSchemes);
                        switch (check.Outcome)
                        {
                            case ResourceTargetOutcome.Malformed:
                                return new ResourceOutcome(ResourceOutcomeStatus.InvalidTarget) { Detail = ResourceDiagnostics.Redact(next) };
                            case ResourceTargetOutcome.SchemeNotAllowed:
                                return new ResourceOutcome(ResourceOutcomeStatus.SchemeNotAllowed) { Detail = check.Scheme };
                        }

                        if (check.Scheme == DataScheme && _options.DecodeDataUris)
                        {
                            return DecodeData(next, reference, next);
                        }

                        // Steps 2 to 4 again for the new target: it counts as a request and may be cached already.
                        ResourceCacheKey key = KeyOf(check.ResolvedUri, next, reference.Kind);
                        if (!TryCount(key))
                        {
                            return new ResourceOutcome(ResourceOutcomeStatus.QuotaReached);
                        }

                        if (_options.CacheResults && _cache.TryGetCompleted(key, out ResourceOutcome? cached))
                        {
                            ResourceOutcome adapted = Adapt(cached!, reference);
                            return adapted.IsResolved ? adapted with { Substitute = next } : adapted;
                        }

                        current = check.ResolvedUri;
                        written = next;
                        substitute = next;
                        continue;
                    }

                case ResourceResolution.Denied denied:
                    return new ResourceOutcome(ResourceOutcomeStatus.Denied) { ResolvedUri = current, Detail = denied.Reason };
                case ResourceResolution.NotFound notFound:
                    return new ResourceOutcome(ResourceOutcomeStatus.NotFound) { ResolvedUri = current, Detail = notFound.Reason };
                case ResourceResolution.Skip:
                    return new ResourceOutcome(ResourceOutcomeStatus.Skipped) { ResolvedUri = current };
                case ResourceResolution.UseDefault:
                    // The end of the chain denies (FR-DIA-233).
                    return new ResourceOutcome(ResourceOutcomeStatus.Denied) { ResolvedUri = current, Detail = NoResolverReason };
                default:
                    return new ResourceOutcome(ResourceOutcomeStatus.ResolverFailed) { ResolvedUri = current, Detail = s_nullResultType };
            }
        }
    }

    // The content of a redirect is also cached under the final URI, and under the cache key that the content names.
    private void AddAliases(ResourceContent content, ResourceKind kind, ResourceOutcome outcome, Uri? finalUri)
    {
        if (!_options.CacheResults)
        {
            return;
        }

        if (finalUri is not null)
        {
            _cache.TryAddCompleted(KeyOf(finalUri, string.Empty, kind), this, outcome);
        }

        if (content.CacheKey is { IsAbsoluteUri: true } cacheKey)
        {
            _cache.TryAddCompleted(KeyOf(cacheKey, string.Empty, kind), this, outcome);
        }
    }

    /// <summary>Calls the resolver; an exception other than the cancellation of <paramref name="token"/> becomes the type name of a failure (FR-DIA-240).</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A resolver exception is isolated and reported as PS0536 (FR-DIA-240).")]
    private async ValueTask<(ResourceResolution? Result, string? Failure)> InvokeAsync(ResourceRequest request, CancellationToken token)
    {
        try
        {
            ResourceResolution? result = await AwaitAsync(_options.Resolver.ResolveAsync(request, token), token).ConfigureAwait(false);
            return (result, null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return (null, ResourceDiagnostics.ExceptionType(exception));
        }
    }

    /// <summary>Step 6: the size, the media type, the limited read into the blob store.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failing content stream is isolated and reported as PS0536 (FR-DIA-240).")]
    private async ValueTask<ResourceOutcome> ReadAsync(ResourceContent content, ResourceReference reference, Uri? resolvedUri, CancellationToken token)
    {
        if (content.Length is long declared && declared > _maxBytes)
        {
            return new ResourceOutcome(ResourceOutcomeStatus.TooLarge) { ResolvedUri = resolvedUri };
        }

        if (!IsAccepted(content.MediaType, reference.AcceptedMediaTypes))
        {
            return new ResourceOutcome(ResourceOutcomeStatus.UnacceptableMediaType) { ResolvedUri = resolvedUri, MediaType = content.MediaType };
        }

        Stream? stream;
        try
        {
            stream = await AwaitAsync(content.OpenAsync(token), token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return new ResourceOutcome(ResourceOutcomeStatus.ResolverFailed) { ResolvedUri = resolvedUri, Detail = ResourceDiagnostics.ExceptionType(exception) };
        }

        if (stream is null)
        {
            return new ResourceOutcome(ResourceOutcomeStatus.ResolverFailed) { ResolvedUri = resolvedUri, Detail = s_nullResultType };
        }

        await using (stream.ConfigureAwait(false))
        {
            var limited = new LimitedReadStream(stream, _maxBytes, LimitIds.MaxExternalResourceBytes, _quiet, Location(reference), leaveOpen: true);
            await using (limited.ConfigureAwait(false))
            {
                try
                {
                    BlobId id = await _blobs.AddAsync(limited, token).ConfigureAwait(false);
                    return new ResourceOutcome(ResourceOutcomeStatus.Resolved)
                    {
                        Blob = id,
                        Length = limited.BytesRead,
                        MediaType = content.MediaType,
                        ResolvedUri = resolvedUri,
                    };
                }
                catch (ResourceLimitExceededException exception) when (exception.LimitId == LimitIds.MaxExternalResourceBytes)
                {
                    return new ResourceOutcome(ResourceOutcomeStatus.TooLarge) { ResolvedUri = resolvedUri };
                }
                catch (Exception exception) when ((exception is OperationCanceledException && token.IsCancellationRequested)
                    || exception is ResourceLimitExceededException
                    || (exception is ObjectDisposedException && _blobs.IsDisposed))
                {
                    // The cancellation of the request, or a limit of the operation (the blob store is full): not the content's fault.
                    throw;
                }
                catch (Exception exception)
                {
                    return new ResourceOutcome(ResourceOutcomeStatus.ResolverFailed) { ResolvedUri = resolvedUri, Detail = ResourceDiagnostics.ExceptionType(exception) };
                }
            }
        }
    }

    private ResourceOutcome DecodeData(string text, ResourceReference reference, string? substitute)
    {
        // FR-DIA-236: decoded without a resolver, within MaxExternalResourceBytes.
        DataUriStatus status = DataUri.TryDecode(text, _maxBytes, out DataUriContent? content);
        if (status == DataUriStatus.Malformed)
        {
            return new ResourceOutcome(ResourceOutcomeStatus.InvalidTarget);
        }

        if (status == DataUriStatus.TooLarge)
        {
            return new ResourceOutcome(ResourceOutcomeStatus.TooLarge);
        }

        if (!IsAccepted(content!.MediaType, reference.AcceptedMediaTypes))
        {
            return new ResourceOutcome(ResourceOutcomeStatus.UnacceptableMediaType) { MediaType = content.MediaType };
        }

        BlobId id = _blobs.Add(content.Bytes.Span);
        return new ResourceOutcome(ResourceOutcomeStatus.Resolved)
        {
            Blob = id,
            Length = content.Bytes.Length,
            MediaType = content.MediaType,
            Substitute = substitute,
        };
    }

    /// <summary>Step 7: one diagnostic per target and kind per operation; PS0540 once per operation.</summary>
    private void Report(ResourceReference reference, ResourceOutcome outcome)
    {
        if (outcome.Status == ResourceOutcomeStatus.Skipped || (outcome.IsResolved && outcome.Substitute is null))
        {
            return;
        }

        if (!_reported.TryAdd((reference.Target, reference.Kind), 0))
        {
            return;
        }

        DiagnosticsReporter diagnostics = _scope.Diagnostics;
        if (outcome.Status == ResourceOutcomeStatus.QuotaReached)
        {
            if (Interlocked.Exchange(ref _quotaReported, 1) == 0 && diagnostics.IsEnabled(DiagnosticDescriptors.ExternalResourceQuotaReached))
            {
                diagnostics.Report(
                    DiagnosticDescriptors.ExternalResourceQuotaReached,
                    Location(reference),
                    [new KeyValuePair<string, string>("maxExternalResources", MessageText.Invariant(_maxRequests))],
                    QuotaDeduplicationKey);
            }

            return;
        }

        DiagnosticDescriptor descriptor = outcome.Status switch
        {
            ResourceOutcomeStatus.Resolved => DiagnosticDescriptors.ResourceSubstituted,
            ResourceOutcomeStatus.Denied => DiagnosticDescriptors.ExternalResourceDenied,
            ResourceOutcomeStatus.NotFound or ResourceOutcomeStatus.UnacceptableMediaType => DiagnosticDescriptors.ExternalResourceNotFound,
            ResourceOutcomeStatus.TooLarge => DiagnosticDescriptors.ExternalResourceTooLarge,
            ResourceOutcomeStatus.TimedOut => DiagnosticDescriptors.ExternalResourceTimeout,
            ResourceOutcomeStatus.InvalidTarget => DiagnosticDescriptors.InvalidResourceTarget,
            ResourceOutcomeStatus.SchemeNotAllowed => DiagnosticDescriptors.ResourceSchemeNotAllowed,
            ResourceOutcomeStatus.ResolverFailed => DiagnosticDescriptors.ResourceResolverFailed,
            _ => DiagnosticDescriptors.ResourceRedirectLimit,
        };
        if (!diagnostics.IsEnabled(descriptor))
        {
            return;
        }

        // FR-DIA-267: the target as written (redacted and truncated), sizes, limits and reasons; never content or an exception message.
        var target = new KeyValuePair<string, string>("target", ResourceDiagnostics.Target(reference.Target));
        KeyValuePair<string, string> second = outcome.Status switch
        {
            ResourceOutcomeStatus.Resolved => new("substitute", ResourceDiagnostics.Target(outcome.Substitute)),
            ResourceOutcomeStatus.Denied or ResourceOutcomeStatus.NotFound => new("reason", ResourceDiagnostics.Reason(outcome.Detail, "not found")),
            ResourceOutcomeStatus.UnacceptableMediaType => new("reason", MediaTypeReason),
            ResourceOutcomeStatus.TooLarge => new("maxBytes", MessageText.Invariant(_maxBytes)),
            ResourceOutcomeStatus.TimedOut => new("timeout", MessageText.Invariant(_options.PerResourceTimeout)),
            ResourceOutcomeStatus.SchemeNotAllowed => new("scheme", MessageText.Sanitize(outcome.Detail)),
            ResourceOutcomeStatus.ResolverFailed => new("exceptionType", MessageText.Sanitize(outcome.Detail)),
            ResourceOutcomeStatus.RedirectLimit => new("maxRedirects", MessageText.Invariant(_options.MaxRedirects)),
            _ => default,
        };

        ReadOnlySpan<KeyValuePair<string, string>> arguments = second.Key is null ? [target] : [target, second];
        string deduplicationKey = string.Concat(reference.Kind.ToString(), "\n", reference.Target);
        diagnostics.Report(descriptor, Location(reference), arguments, deduplicationKey, reference.OwnerRef);
    }

    /// <summary>One call of <see cref="ResolveAsync"/>: the reference, the token of the request, and that token linked with the operation's.</summary>
    private readonly record struct Call(ResourceReference Reference, CancellationToken Request, CancellationToken Operation);
}
