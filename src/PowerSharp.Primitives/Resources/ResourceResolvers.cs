// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Primitives.Resources;

/// <summary>
/// The built-in <see cref="IResourceResolver"/> implementations (spec 05 section 3.5, FR-DIA-230, FR-DIA-234, FR-DIA-235): a resolver
/// that denies everything, one that serves content held in memory, one that delegates to a function, and one that asks several
/// resolvers in order, and the sandboxed file-system resolver (<see cref="FileSystem"/>). Only the last touches the file system, and only
/// below its roots; none uses the network, and the sample HTTP resolver is outside the library.
/// </summary>
/// <remarks>
/// All resolvers that this class returns are immutable and thread-safe. They never return <see langword="null"/>.
/// </remarks>
public static class ResourceResolvers
{
    private static readonly ResourceResolution s_useDefault = new ResourceResolution.UseDefault();

    /// <summary>
    /// Gets the resolver that denies every request without touching anything (FR-DIA-230). It is the default of
    /// <see cref="ResourceResolutionOptions.Resolver"/>, so a caller that sets no resolver never causes file or network access.
    /// </summary>
    /// <value>The one shared instance, which is thread-safe.</value>
    public static IResourceResolver DenyAll => DenyAllResourceResolver.Instance;

    /// <summary>
    /// Creates the sandboxed file-system resolver (spec 05 section 6.9, FR-DIA-261 to FR-DIA-265): it serves <c>file:</c> URIs, and
    /// relative targets that reach it without a base URI, from below <see cref="FileSystemResolverOptions.AllowedRoots"/> only.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It denies (PS0530) UNC paths unless <see cref="FileSystemResolverOptions.AllowUncPaths"/> is set, device and extended paths
    /// (<c>\\?\</c>, <c>\\.\</c>) and reserved device names such as <c>CON</c>, alternate data streams, control characters, paths that
    /// canonicalize to a place outside the roots, links whose final target lies outside the roots (and any link when
    /// <see cref="FileSystemResolverOptions.AllowLinksInsideRoots"/> is <see langword="false"/>), directories, and files larger than
    /// <see cref="FileSystemResolverOptions.MaxBytes"/>. A file that does not exist is <see cref="ResourceResolution.NotFound"/>. The
    /// text checks are the same on every platform; only the case rule of a root is the one its file system reports.
    /// </para>
    /// <para>
    /// A request in another scheme gets <see cref="ResourceResolution.UseDefault"/>, so the resolver can be part of a <see cref="Chain"/>.
    /// The provided content opens the file read-only with <see cref="System.IO.FileShare.Read"/> each time it is opened; its media type is
    /// not set, because the resolver does not read the file to find it out.
    /// </para>
    /// </remarks>
    /// <param name="options">The sandbox. The roots are canonicalized and probed when the resolver is created.</param>
    /// <returns>An immutable, thread-safe resolver.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options are invalid (see <see cref="FileSystemResolverOptions.Validate"/>).</exception>
    public static IResourceResolver FileSystem(FileSystemResolverOptions options)
    {
        return new FileSystemResourceResolver(options);
    }

    /// <summary>
    /// Creates a resolver that serves the content in <paramref name="resources"/>, matched by the resolved URI of the request
    /// after RFC 3986 normalization (FR-DIA-235): the scheme and host in lower case, percent escapes in upper case with
    /// unreserved characters decoded (<c>%7E</c> equals <c>~</c>), dot segments removed, default ports dropped, and the fragment
    /// ignored (see <see cref="ResourceUris.Normalize"/>).
    /// </summary>
    /// <param name="resources">
    /// The content by absolute URI. The dictionary is copied, so later changes do not affect the resolver. Two keys that are equal
    /// after normalization are an error.
    /// </param>
    /// <returns>
    /// A resolver that answers <see cref="ResourceResolution.Provided"/> for a request whose resolved URI matches a key and
    /// <see cref="ResourceResolution.UseDefault"/> for any other, including a request that has no resolved URI, so that it can be
    /// the first of a <see cref="Chain"/>. The content is the same instance on every call, so it must be safe to open concurrently
    /// (the content of <see cref="ResourceContent.FromBytes"/> is).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="resources"/> or one of its values is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A key is not an absolute URI, or two keys are equal after normalization.</exception>
    public static IResourceResolver InMemory(IReadOnlyDictionary<Uri, ResourceContent> resources)
    {
        ArgumentNullException.ThrowIfNull(resources);

        Dictionary<string, ResourceContent> copy = new(resources.Count, StringComparer.Ordinal);
        foreach (KeyValuePair<Uri, ResourceContent> pair in resources)
        {
            if (pair.Key is null)
            {
                throw new ArgumentException("A key is null.", nameof(resources));
            }

            if (pair.Value is null)
            {
                throw new ArgumentNullException(nameof(resources), "A value is null.");
            }

            if (!pair.Key.IsAbsoluteUri)
            {
                throw new ArgumentException($"The key \"{pair.Key.OriginalString}\" is not an absolute URI.", nameof(resources));
            }

            string key = ResourceUris.Normalize(pair.Key);
            if (!copy.TryAdd(key, pair.Value))
            {
                throw new ArgumentException($"Two keys are the same URI after normalization: \"{key}\".", nameof(resources));
            }
        }

        return new InMemoryResourceResolver(copy.ToFrozenDictionary(StringComparer.Ordinal));
    }

    /// <summary>
    /// Creates a resolver that delegates every request to a function of the caller (FR-DIA-235).
    /// </summary>
    /// <param name="callback">
    /// The function. It must be thread-safe, observe its token, and answer with a non-null <see cref="ResourceResolution"/>; an
    /// exception that it throws is handled by the caller of the resolver like one of any resolver (FR-DIA-240).
    /// </param>
    /// <returns>A resolver that returns what <paramref name="callback"/> returns.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="callback"/> is <see langword="null"/>.</exception>
    public static IResourceResolver Callback(Func<ResourceRequest, CancellationToken, ValueTask<ResourceResolution>> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return new CallbackResourceResolver(callback);
    }

    /// <summary>
    /// Creates a resolver that asks <paramref name="resolvers"/> in order and returns the first answer other than
    /// <see cref="ResourceResolution.UseDefault"/> (FR-DIA-234). The later resolvers are not called once one has answered.
    /// </summary>
    /// <param name="resolvers">The resolvers, in the order in which they are asked. The array is copied; it may be empty.</param>
    /// <returns>
    /// A resolver that answers <see cref="ResourceResolution.UseDefault"/> when every resolver did (or when there are none), so
    /// chains nest, and the caller of the outermost chain denies, as it does at the end of any chain (FR-DIA-233).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="resolvers"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="resolvers"/> contains <see langword="null"/>.</exception>
    public static IResourceResolver Chain(params IResourceResolver[] resolvers)
    {
        ArgumentNullException.ThrowIfNull(resolvers);

        var copy = (IResourceResolver[])resolvers.Clone();
        foreach (IResourceResolver resolver in copy)
        {
            if (resolver is null)
            {
                throw new ArgumentException("A resolver is null.", nameof(resolvers));
            }
        }

        return new ChainResourceResolver(copy);
    }

    private static InvalidOperationException NullResult(string resolver)
    {
        return new InvalidOperationException($"The {resolver} returned null; a resolver answers with a ResourceResolution.");
    }

    private sealed class InMemoryResourceResolver(FrozenDictionary<string, ResourceContent> resources) : IResourceResolver
    {
        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            cancellationToken.ThrowIfCancellationRequested();

            if (request.ResolvedUri is { IsAbsoluteUri: true } uri && resources.TryGetValue(ResourceUris.Normalize(uri), out ResourceContent? content))
            {
                return new ValueTask<ResourceResolution>(new ResourceResolution.Provided(content));
            }

            return new ValueTask<ResourceResolution>(s_useDefault);
        }
    }

    private sealed class CallbackResourceResolver(Func<ResourceRequest, CancellationToken, ValueTask<ResourceResolution>> callback) : IResourceResolver
    {
        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            ValueTask<ResourceResolution> pending = callback(request, cancellationToken);
            if (pending.IsCompletedSuccessfully)
            {
                return new ValueTask<ResourceResolution>(pending.Result ?? throw NullResult("callback of the callback resolver"));
            }

            return AwaitAsync(pending);
        }

        private static async ValueTask<ResourceResolution> AwaitAsync(ValueTask<ResourceResolution> pending)
        {
            ResourceResolution? result = await pending.ConfigureAwait(false);
            return result ?? throw NullResult("callback of the callback resolver");
        }
    }

    private sealed class ChainResourceResolver(IResourceResolver[] resolvers) : IResourceResolver
    {
        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            return ResolveFromAsync(request, cancellationToken);
        }

        private async ValueTask<ResourceResolution> ResolveFromAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            foreach (IResourceResolver resolver in resolvers)
            {
                cancellationToken.ThrowIfCancellationRequested();

                ResourceResolution? result = await resolver.ResolveAsync(request, cancellationToken).ConfigureAwait(false);
                if (result is null)
                {
                    throw NullResult("resolver in the chain");
                }

                if (result is not ResourceResolution.UseDefault)
                {
                    return result;
                }
            }

            return s_useDefault;
        }
    }
}
