// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.CorpusGen;
using PowerSharp.Inspection;
using PowerSharp.Sanitization;

namespace PowerSharp.Benchmarks.Enhancements;

/// <summary>
/// T40.38.03: the inspection of a loaded deck of 100 slides with pictures (under 200 ms, NFR-ENH-003) and its sanitizing with every category
/// (under 500 ms, NFR-ENH-005). The bytes that the inspection reads of the media files are counted before the measurement, which does not start when there are any.
/// </summary>
internal static class InspectSanitizeBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Built("built/inspect-100.pptx", "M", static () =>
        {
            using Presentation presentation = BenchmarkDeck.Create(100, seed: 1);
            return CorpusGenerator.Save(presentation, DocumentFormat.Pptx);
        });
        yield return new Case<Holder>(
            () => deck.Describe("enh.inspect.100", "enhancements", "NFR-ENH-003"),
            () =>
            {
                RequireNoMediaRead(deck.Bytes);
                return new Holder();
            },
            static holder => _ = holder.Presentation!.Inspect(),
            before: holder => holder.Load(deck.Bytes),
            after: static holder => holder.Dispose());

        var options = new SanitizeOptions { Categories = Enum.GetValues<SanitizeCategory>() };
        yield return new Case<Holder>(
            () => deck.Describe("enh.sanitize.all.100", "enhancements", "NFR-ENH-005"),
            static () => new Holder(),
            holder => _ = holder.Presentation!.Sanitize(options),
            before: holder => holder.Load(deck.Bytes),
            after: static holder => holder.Dispose());
    }

    private static void RequireNoMediaRead(byte[] deck)
    {
        using var source = new EntryReadCounter(deck, static name => name.StartsWith("ppt/media/", StringComparison.Ordinal));
        using var presentation = Presentation.Load(source);
        source.Restart();
        _ = presentation.Inspect();
        if (source.Entries == 0 || source.Total != 0)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The inspection read {source.Total} bytes of {source.Entries} media files."));
        }
    }

    private sealed class Holder : IDisposable
    {
        public Presentation? Presentation { get; private set; }

        public void Load(byte[] deck)
        {
            Presentation = Presentation.Load(deck);
        }

        public void Dispose()
        {
            Presentation?.Dispose();
            Presentation = null;
        }
    }
}
