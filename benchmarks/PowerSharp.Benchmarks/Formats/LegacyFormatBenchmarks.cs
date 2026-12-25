// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Load;
using PowerSharp.CorpusGen;
using PowerSharp.Packaging.Detection;
using PowerSharp.Security;

namespace PowerSharp.Benchmarks.Formats;

/// <summary>
/// T35.04.04: PPT, ODP and FODP load and save of the M deck, RC4 decryption and format detection (NFR-NFR-070 to 073). The added time of RC4
/// is <c>load.ppt.encrypted.M</c> less <c>load.ppt.M</c>.
/// </summary>
internal static class LegacyFormatBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        foreach ((DocumentFormat format, string budget) in new[] { (DocumentFormat.Ppt, "NFR-NFR-070"), (DocumentFormat.Odp, "NFR-NFR-071"), (DocumentFormat.Fodp, "NFR-NFR-071") })
        {
            string name = format.ToString().ToLowerInvariant();
            var deck = Input.Deck(SizeClass.M, format);
            yield return new Case<byte[]>(
                () => deck.Describe("load." + name + ".M", "load", budget),
                () => deck.Bytes,
                bytes => PptxLoadBenchmarks.Load(bytes, format));
            if (format != DocumentFormat.Fodp)
            {
                var source = Input.Deck(SizeClass.M);
                yield return new Case<Tuple<Presentation, MemoryStream>>(
                    () => source.Describe("save." + name + ".M", "save", budget),
                    () => Tuple.Create(Presentation.Load(source.Bytes), new MemoryStream()),
                    state => state.Item1.Save(state.Item2, format),
                    before: static state => state.Item2.SetLength(0));
            }
        }

        var ppt = Input.Deck(SizeClass.M, DocumentFormat.Ppt);
        yield return new Case<Tuple<byte[], SecretValue>>(
            () => ppt.Describe("load.ppt.encrypted.M", "load", "NFR-NFR-072"),
            () =>
            {
                var password = SecretValue.FromChars("benchmark");
                using var presentation = Presentation.Load(ppt.Bytes);
                presentation.Security.SetPassword(password);
                return Tuple.Create(CorpusGenerator.Save(presentation, DocumentFormat.Ppt), password);
            },
            static state =>
            {
                using var presentation = Presentation.Load(state.Item1, new LoadOptions { Format = DocumentFormat.Ppt, Password = state.Item2 });
            });

        var pptx = Input.Deck(SizeClass.M);
        yield return new Case<MemoryStream>(
            () => pptx.Describe("detect.pptx.M", "load", "NFR-NFR-073"),
            () => new MemoryStream(pptx.Bytes, writable: false),
            static stream => _ = FormatDetector.Detect(stream),
            before: static stream => stream.Position = 0);
    }
}
