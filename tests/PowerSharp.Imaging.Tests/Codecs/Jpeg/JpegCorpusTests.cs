// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// Runs the marker parser over the JPEG files of the test corpus (T14.03.01, FR-IMG-250, TR-IMG-003). The corpus files are not in git:
/// <c>tools/corpus fetch</c> puts them into <c>corpus/.cache/</c>. The manifests list no JPEG file yet; a test that finds none (or whose file
/// is not fetched) ends as inconclusive instead of passing without having looked at anything.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMG-003")]
public sealed class JpegCorpusTests
{
    private static IReadOnlyList<CorpusFile> JpegFiles()
    {
        return
        [
            .. CorpusApi.Default.Files.Where(static file =>
                (file.Id.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                    || file.Id.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
                    || file.Id.EndsWith(".jpe", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(file.Format, "jpeg", StringComparison.OrdinalIgnoreCase))
                && !file.Tags.Any(static tag => tag.Contains("malformed", StringComparison.OrdinalIgnoreCase) || tag.Contains("hostile", StringComparison.OrdinalIgnoreCase))),
        ];
    }

    [TestMethod]
    [Requirement("FR-IMG-250")]
    public void CorpusJpegFiles_ParseToTheEndWithValidFramesAndScans()
    {
        IReadOnlyList<CorpusFile> files = JpegFiles();
        if (files.Count == 0)
        {
            Assert.Inconclusive("The corpus manifests list no JPEG file; add one (baseline, progressive, restart intervals, CMYK, Adobe, Exif, ICC) for TR-IMG-003.");
        }

        foreach (CorpusFile file in files)
        {
            byte[] data = file.ReadAllBytes();
            var sink = new CollectingDiagnosticsSink();
            using var request = DecodeRequest.Create(new DecodeOptions { Diagnostics = sink }, CancellationToken.None);
            var reader = new JpegMarkerReader(data, request);
            int scans = 0;
            int previousEnd = 0;
            while (reader.TryReadScan(out JpegScan? scan))
            {
                Assert.IsGreaterThanOrEqualTo(previousEnd, scan!.EntropyOffset, file.Id);
                Assert.IsGreaterThan(0, scan.EntropyLength, file.Id);
                previousEnd = scan.EntropyOffset + scan.EntropyLength;
                scans++;
            }

            Assert.IsGreaterThan(0, scans, file.Id);
            Assert.AreEqual(JpegReadEnd.Complete, reader.End, file.Id + ": " + reader.EndReason);
            Assert.IsNull(reader.DamageReason, file.Id);
            Assert.IsGreaterThan(0, reader.Frame.Width, file.Id);
            Assert.IsGreaterThan(0, reader.Frame.Height, file.Id);
            Assert.IsEmpty(sink.Diagnostics.Where(static d => d.Code.Value == "PS1402").ToArray(), file.Id);
        }
    }
}
