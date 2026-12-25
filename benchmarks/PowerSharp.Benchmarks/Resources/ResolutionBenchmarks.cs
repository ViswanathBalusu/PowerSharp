// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Benchmarks.Resources;

/// <summary>
/// T05.14.04: 100 requests through <see cref="ResourceResolutionService"/> with a resolver that answers from memory and no result cache, so
/// the median divided by 100 is the time that the service adds to one request (under 50 µs, NFR-DIA-006).
/// </summary>
internal static class ResolutionBenchmarks
{
    private const int Requests = 100;

    public static IEnumerable<IBenchmark> Create()
    {
        yield return new Case<Holder>(
            static () => Micro.Describe("diag.resolution.x100", "diagnostics", "NFR-DIA-006"),
            static () => new Holder(),
            static holder => holder.Resolve(),
            before: static holder => holder.Open(),
            after: static holder => holder.Dispose());
    }

    private sealed class Holder : IDisposable, IResourceResolver
    {
        private static readonly byte[] s_content = new byte[1024];

        private OperationScope? _scope;
        private BlobStore? _blobs;
        private ResourceCache? _cache;
        private ResourceResolutionService? _service;

        public void Open()
        {
            _scope = new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
            _blobs = new BlobStore();
            _cache = new ResourceCache();
            _service = new ResourceResolutionService(new ResourceResolutionOptions { Resolver = this, CacheResults = false }, _scope, _blobs, _cache);
        }

        public void Resolve()
        {
            for (int i = 0; i < Requests; i++)
            {
                var reference = new ResourceReference(ResourceKind.Image, ResourcePurpose.Render, string.Create(CultureInfo.InvariantCulture, $"https://example.test/{i}.png"));
                ResourceOutcome outcome = _service!.ResolveAsync(reference).AsTask().GetAwaiter().GetResult();
                if (!outcome.IsResolved)
                {
                    throw new InvalidOperationException("A resource was not resolved: " + outcome.Status);
                }
            }
        }

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            return new ValueTask<ResourceResolution>(new ResourceResolution.Provided(ResourceContent.FromBytes(s_content, "image/png")));
        }

        public void Dispose()
        {
            _cache?.Dispose();
            _blobs?.Dispose();
            _scope?.Dispose();
            (_cache, _blobs, _scope, _service) = (null, null, null, null);
        }
    }
}
