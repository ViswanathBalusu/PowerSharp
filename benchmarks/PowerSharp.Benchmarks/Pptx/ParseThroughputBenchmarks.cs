// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Benchmarks.Pptx;

/// <summary>
/// Measures how fast one thread parses slide parts against the budget of NFR-PPTX-007 (T21.21.03): at least 60 MB of uncompressed part data in a second after warm-up on the reference machine of chapter 35.
/// </summary>
/// <remarks>
/// Each slide part of the deck of <see cref="LoadBenchmarks"/> is decompressed, checked and read to its last node with the reader that a load uses for parts (<see cref="SafeXml.CreatePartReader"/>). Making the model from the
/// nodes is not part of the result; NFR-PPTX-001 holds it.
/// </remarks>
public static class ParseThroughputBenchmarks
{
    /// <summary>The least throughput in megabytes (10^6 bytes) of uncompressed part data per second (NFR-PPTX-007).</summary>
    public const double BudgetMegabytesPerSecond = 60.0;

    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";

    /// <summary>Times parsing the slides of the deck on one thread.</summary>
    /// <param name="warmup">The rounds that are not measured.</param>
    /// <param name="iterations">The measured rounds; the median of them is the result.</param>
    /// <returns>The size of the slide parts and the median time and allocation of one round.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warmup"/> is negative or <paramref name="iterations"/> is below 1.</exception>
    public static ParseThroughputResult Measure(int warmup = 3, int iterations = 15)
    {
        using var parts = new SlideParts(LoadBenchmarks.CreateDeck());
        (double milliseconds, long allocated) = PptxBenchmarkSupport.Time(_ => parts.Parse(), warmup, iterations);
        return new ParseThroughputResult(parts.UncompressedBytes, milliseconds, allocated);
    }

    /// <summary>The slide parts of an open package.</summary>
    public sealed class SlideParts : IDisposable
    {
        private readonly OperationScope _scope;
        private readonly OpcPackage _package;
        private readonly List<OpcPart> _parts = [];

        /// <summary>Opens a deck.</summary>
        /// <param name="deck">The bytes of the PPTX package.</param>
        /// <exception cref="ArgumentNullException"><paramref name="deck"/> is <see langword="null"/>.</exception>
        /// <exception cref="InvalidOperationException">The deck has no slides.</exception>
        public SlideParts(byte[] deck)
        {
            ArgumentNullException.ThrowIfNull(deck);

            // The rounds add up in one operation, so its totals have no bound.
            _scope = new OperationScope(ResourceLimits.Server with { MaxTotalUncompressedBytes = long.MaxValue, MaxDuration = null }, new DiagnosticsReporter(DiagnosticsSinks.Null));
            _package = OpcPackage.Open(new MemoryStream(deck, writable: false), PackageReadOptions.Default, _scope);
            foreach (OpcPart part in _package.Parts)
            {
                if (string.Equals(part.ContentType, SlideContentType, StringComparison.OrdinalIgnoreCase))
                {
                    _parts.Add(part);
                    UncompressedBytes += part.Length ?? 0;
                }
            }

            if (UncompressedBytes == 0)
            {
                throw new InvalidOperationException("The deck has no slides.");
            }
        }

        /// <summary>Gets the uncompressed size of the parts together.</summary>
        public long UncompressedBytes { get; }

        /// <summary>Reads every part to its end.</summary>
        /// <returns>The number of nodes.</returns>
        public long Parse()
        {
            var resources = new SafeXmlReaderResources();
            var options = new SafeXmlReaderOptions();
            long nodes = 0;
            foreach (OpcPart part in _parts)
            {
                Stream? stream = null;
                try
                {
                    using System.Xml.XmlReader reader = SafeXml.CreatePartReader(part, part.OpenRead, options, _scope, part.Name.Value, resources, part.Length, isCheck: false, out stream);
                    while (reader.Read())
                    {
                        nodes++;
                    }
                }
                finally
                {
                    stream?.Dispose();
                }
            }

            return nodes;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            _package.Dispose();
            _scope.Dispose();
        }
    }
}

/// <summary>The result of <see cref="ParseThroughputBenchmarks.Measure"/>.</summary>
/// <param name="UncompressedBytes">The size of the slide parts.</param>
/// <param name="Milliseconds">The median time of parsing them all on one thread.</param>
/// <param name="AllocatedBytes">The median number of bytes allocated by that.</param>
public readonly record struct ParseThroughputResult(long UncompressedBytes, double Milliseconds, long AllocatedBytes)
{
    /// <summary>Gets the throughput in megabytes (10^6 bytes) per second.</summary>
    public double MegabytesPerSecond => UncompressedBytes / 1000.0 / Milliseconds;

    /// <summary>Gets a value indicating whether the budget of NFR-PPTX-007 holds.</summary>
    public bool WithinBudget => MegabytesPerSecond >= ParseThroughputBenchmarks.BudgetMegabytesPerSecond;
}
