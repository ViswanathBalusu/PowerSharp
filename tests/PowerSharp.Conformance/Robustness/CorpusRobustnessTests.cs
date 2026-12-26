// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Conversion;
using PowerSharp.Fuzz;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Robustness;

/// <summary>
/// The robustness of the readers over everything that the corpus has (T35.10.04): valid files load, damaged files end in a documented exception, and a limit that was hit leaves the caches of the
/// process usable. The job reliability of the night (<c>POWERSHARP_RELIABILITY=1</c>) runs every format for every deck and many more damaged decks.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Slow)]
public sealed class CorpusRobustnessTests
{
    /// <summary>The number of parts of the valid decks, so that no part comes near the timeout of a slow test.</summary>
    private static int Parts => IsNightly ? 32 : 8;

    private const int DamagedPerSeed = 40;
    private const int DamagedPerSeedAtNight = 1500;

    private static bool IsNightly => string.Equals(Environment.GetEnvironmentVariable("POWERSHARP_RELIABILITY"), "1", StringComparison.Ordinal);

    public static IEnumerable<object[]> PartNumbers => Enumerable.Range(0, Parts).Select(static part => new object[] { part });

    public static IEnumerable<object[]> SeedNames => RobustnessDecks.Seeds.Select(static seed => new object[] { seed.Name });

    [TestMethod]
    [Requirement("NFR-NFR-153")]
    [Timeout(TestTimeouts.Slow)]
    public void ValidFiles_LoadAtTheRequiredRate()
    {
        IReadOnlyList<CorpusFile> files = RequireCorpus();
        var failures = new ConcurrentBag<string>();
        _ = Parallel.ForEach(files, file =>
        {
            foreach (string finding in DeckExercise.Run(file.ReadAllBytes(), RobustnessDecks.LoadOptionsOf(file), [], mayFail: false, out bool loaded))
            {
                if (!loaded)
                {
                    failures.Add(file.Id + ": " + finding);
                }
            }
        });

        double rate = 1 - ((double)failures.Count / files.Count);
        Assert.IsGreaterThanOrEqualTo(0.995, rate, string.Create(CultureInfo.InvariantCulture, $"{files.Count} files, rate {rate:P2}. ") + DeckExercise.Join(failures));
    }

    [TestMethod]
    [Requirement("NFR-NFR-153")]
    [DynamicData(nameof(PartNumbers))]
    [Timeout(TestTimeouts.Slow)]
    public void ValidFiles_AreDescribedAndSavedWithoutAnException(int part)
    {
        CorpusFile[] files = [.. RequireCorpus().Where((_, index) => index % Parts == part)];
        ExportFormat[] formats = IsNightly ? DeckExercise.EveryFormat : DeckExercise.ShortFormats;
        var findings = new ConcurrentBag<string>();
        _ = Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 4 }, file =>
        {
            long started = Stopwatch.GetTimestamp();
            foreach (string finding in DeckExercise.Run(file.ReadAllBytes(), RobustnessDecks.LoadOptionsOf(file), formats, mayFail: false, out _))
            {
                findings.Add(file.Id + ": " + finding);
            }

            double seconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
            if (seconds > 5)
            {
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{file.Id}: {seconds:F1} s"));
            }
        });

        Assert.IsTrue(findings.IsEmpty, DeckExercise.Join(findings));
    }

    /// <summary>The damaged archives and the bombs, through the public door: the matrix of the bombs reads them with the readers of the packaging layer.</summary>
    [TestMethod]
    [Requirement("NFR-NFR-153")]
    [Timeout(TestTimeouts.Slow)]
    public void DamagedAndHostileFiles_EndOnlyInDocumentedExceptions()
    {
        var findings = new ConcurrentBag<string>();
        int count = 0;
        var options = new LoadOptions { Limits = ResourceLimits.Untrusted, Fonts = DeterminismFonts.Options };
        foreach ((string name, Func<byte[]> data) in RobustnessDecks.Damaged())
        {
            count++;
            foreach (string finding in DeckExercise.Run(data(), options, [ExportFormat.Pptx], mayFail: true, out _))
            {
                findings.Add(name + ": " + finding);
            }
        }

        Assert.IsGreaterThan(20, count);
        Assert.IsTrue(findings.IsEmpty, DeckExercise.Join(findings));
    }

    /// <summary>Decks that are damaged here: what still loads is described and saved, and nothing but a documented exception comes out of any step.</summary>
    [TestMethod]
    [Requirement("NFR-NFR-153")]
    [DynamicData(nameof(SeedNames))]
    [Timeout(TestTimeouts.Slow)]
    public void DamagedDecks_EndOnlyInDocumentedExceptions(string seed)
    {
        (_, byte[] deck, FuzzInputFormat format) = RobustnessDecks.Seeds.Single(item => item.Name == seed);
        var findings = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
        int loaded = 0;
        int count = IsNightly ? DamagedPerSeedAtNight : DamagedPerSeed;
        var budget = TimeSpan.FromSeconds(150);
        long started = Stopwatch.GetTimestamp();
        _ = Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, number =>
        {
            if (Stopwatch.GetElapsedTime(started) > budget)
            {
                return;
            }

            byte[] damaged = RobustnessDecks.Damage(deck, format, number);
            IReadOnlyList<string> found = DeckExercise.Run(damaged, new LoadOptions { Limits = ResourceLimits.Untrusted, Fonts = DeterminismFonts.Options }, DeckExercise.ShortFormats, mayFail: true, out bool isLoaded);
            foreach (string finding in found)
            {
                _ = findings.TryAdd(finding, number);
            }

            if (isLoaded)
            {
                _ = Interlocked.Increment(ref loaded);
            }
        });

        Assert.IsTrue(findings.IsEmpty, DeckExercise.Join([.. findings.Select(static finding => string.Create(CultureInfo.InvariantCulture, $"seed {finding.Value}: {finding.Key}"))]));
        Assert.IsGreaterThan(0, loaded, "No damaged deck was loaded, so no later step was tried.");
    }

    /// <summary>Damaged decks that ended in other exceptions once, by the number of their damage.</summary>
    [TestMethod]
    [Requirement("NFR-NFR-153")]
    [DataRow("multilingual.pptx", 1025, DisplayName = "The name of the view properties is taken")]
    [DataRow("minimal.pptx", 540, DisplayName = "The name of the presentation properties is taken")]
    [DataRow("drawing.pptx", 503)]
    [DataRow("drawing.pptx", 1019)]
    [DataRow("drawing.pptx", 67)]
    [DataRow("minimal.pptx", 67)]
    [DataRow("minimal.pptx", 1272)]
    [DataRow("minimal.pptx", 1396)]
    [DataRow("minimal.pptx", 1366)]
    [DataRow("minimal.pptx", 570)]
    [DataRow("minimal.pptx", 1172)]
    [Timeout(TestTimeouts.Slow)]
    public void DamagedDecks_ThatFailedBefore_EndOnlyInDocumentedExceptions(string seed, int number)
    {
        (_, byte[] deck, FuzzInputFormat format) = RobustnessDecks.Seeds.Single(item => item.Name == seed);
        var load = new LoadOptions { Limits = ResourceLimits.Untrusted, Fonts = DeterminismFonts.Options };

        List<string> findings = DeckExercise.Run(RobustnessDecks.Damage(deck, format, number), load, DeckExercise.ShortFormats, mayFail: true, out _);

        Assert.IsEmpty(findings, DeckExercise.Join(findings));
    }

    /// <summary>
    /// Every limit is set to its smallest value once, while the same decks are drawn: whatever the limit stops, a deck that is loaded and drawn afterwards gives the same bytes as before.
    /// </summary>
    [TestMethod]
    [Requirement("NFR-NFR-157")]
    [Timeout(TestTimeouts.Slow)]
    public void LimitHits_LeaveTheCachesOfTheProcessUsable()
    {
        (string Name, byte[] Data)[] decks = DeterminismDecks.Built();
        string[] expected = [.. decks.Select(static deck => Hash(deck.Data))];
        int hits = 0;
        List<string> findings = [];
        foreach ((string limit, ResourceLimits limits) in SmallestLimits())
        {
            foreach ((_, byte[] data) in decks)
            {
                try
                {
                    using var presentation = Presentation.Load(data, new LoadOptions { Limits = limits, Fonts = DeterminismFonts.Options });
                    ConvertOptions options = DeckExercise.Options();
                    foreach (ExportFormat format in (ExportFormat[])[ExportFormat.Pptx, ExportFormat.Pdf])
                    {
                        _ = Converter.Convert(presentation, Stream.Null, format, options);
                    }
                }
                catch (PowerSharpException)
                {
                    hits++;
                }
#pragma warning disable CA1031 // The audit looks for exceptions of every type.
                catch (Exception exception)
#pragma warning restore CA1031
                {
                    findings.Add(limit + ": " + DeckExercise.Summary(exception, withMessage: true));
                }
            }

            for (int index = 0; index < decks.Length; index++)
            {
                if (Hash(decks[index].Data) != expected[index])
                {
                    findings.Add(limit + ": " + decks[index].Name + " has other pages afterwards.");
                }
            }
        }

        Assert.IsEmpty(findings, DeckExercise.Join(findings));
        Assert.IsGreaterThan(20, hits, "The limits stopped almost nothing.");
    }

    private static IReadOnlyList<CorpusFile> RequireCorpus()
    {
        if (RobustnessDecks.Valid.Count == 0)
        {
            Assert.Inconclusive("The corpus is not in the cache. Run " + Corpus.FetchCommand + ".");
        }

        return RobustnessDecks.Valid;
    }

    // One limit at a time at its smallest valid value, the others as they are.
    private static IEnumerable<(string Name, ResourceLimits Limits)> SmallestLimits()
    {
        foreach (System.Reflection.PropertyInfo property in typeof(ResourceLimits).GetProperties().Where(static property => property.CanWrite && property.Name.StartsWith("Max", StringComparison.Ordinal)))
        {
            Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            object? smallest = type == typeof(long) ? 1L : type == typeof(int) ? 1 : type == typeof(double) ? 1D : null;
            if (type == typeof(TimeSpan))
            {
                smallest = TimeSpan.FromTicks(1);
            }

            if (smallest is null)
            {
                continue;
            }

            // A part is not larger than an entry, and an entry not larger than the package, or the limits are not valid.
            ResourceLimits limits = property.Name switch
            {
                nameof(ResourceLimits.MaxTotalUncompressedBytes) => ResourceLimits.Server with { MaxEntryUncompressedBytes = 1, MaxXmlPartBytes = 1 },
                nameof(ResourceLimits.MaxEntryUncompressedBytes) => ResourceLimits.Server with { MaxXmlPartBytes = 1 },
                _ => ResourceLimits.Server with { },
            };
            property.SetValue(limits, smallest);
            yield return (property.Name, limits);
        }
    }

    private static string Hash(byte[] deck)
    {
        using var presentation = Presentation.Load(deck, new LoadOptions { Fonts = DeterminismFonts.Options });
        using var output = new MemoryStream();
        presentation.SaveAsTiff(output, new TiffOptions { Compression = TiffOutputCompression.None, PixelFormat = RasterPixelFormat.Rgba32, Raster = new RasterOptions { Format = RasterFormat.Tiff, Dpi = 48f }, Render = DeckExercise.Options().Rendering! });
        return Convert.ToHexString(SHA256.HashData(output.ToArray()));
    }
}
