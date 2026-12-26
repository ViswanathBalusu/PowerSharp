// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using PowerSharp.Export.Pdf;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Soak;

/// <summary>What a run does.</summary>
/// <param name="Duration">How long it runs.</param>
/// <param name="WarmUp">The time at the start whose samples are not judged.</param>
/// <param name="Interval">The time between two samples.</param>
/// <param name="Workers">How many decks are in work at the same time.</param>
internal sealed record SoakSettings(TimeSpan Duration, TimeSpan WarmUp, TimeSpan Interval, int Workers)
{
    /// <summary>Gets the settings of spec 35 section 6.3 for a duration: a sample each minute, and the first hour is the warm-up. A shorter run has a third as warm-up, and more samples.</summary>
    public static SoakSettings For(TimeSpan duration)
    {
        const int FewestSamples = 60;
        TimeSpan warmUp = duration / 3 < TimeSpan.FromHours(1) ? duration / 3 : TimeSpan.FromHours(1);
        TimeSpan interval = duration / FewestSamples < TimeSpan.FromMinutes(1) ? duration / FewestSamples : TimeSpan.FromMinutes(1);
        return new SoakSettings(duration, warmUp, interval, 2);
    }
}

/// <summary>What a run found.</summary>
/// <param name="Samples">The samples.</param>
/// <param name="Verdict">The judgement of the trends.</param>
/// <param name="Failures">The exceptions, and the decks whose output changed.</param>
internal sealed record SoakResult(IReadOnlyList<SoakSample> Samples, SoakVerdict Verdict, IReadOnlyList<string> Failures)
{
    public bool Passed => Verdict.Passed && Failures.Count == 0;
}

/// <summary>The procedure of spec 35 section 6.3: decks are loaded, drawn, exported to PDF and disposed for hours in one process.</summary>
internal static class Soak
{
    private const int MaxFailures = 20;

    /// <summary>Runs the work until the time is over.</summary>
    /// <param name="decks">The names of the decks.</param>
    /// <param name="work">Works on a deck and gives a hash of what came out; the same deck has to give the same hash each time.</param>
    /// <param name="settings">What the run does.</param>
    /// <param name="sampled">Is told each sample.</param>
    /// <param name="measure">Measures the process; a test gives its own.</param>
    /// <returns>The samples and the judgement.</returns>
    public static SoakResult Run(IReadOnlyList<string> decks, Func<string, string> work, SoakSettings settings, Action<SoakSample>? sampled = null, Func<TimeSpan, long, SoakSample>? measure = null)
    {
        ArgumentOutOfRangeException.ThrowIfZero(decks.Count);
        measure ??= Measure;
        var failures = new ConcurrentQueue<string>();
        var hashes = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        var samples = new List<SoakSample>();
        long rounds = 0;
        long next = -1;
        using var stop = new CancellationTokenSource();

        // Every deck once before the clock starts, so that what is loaded on first use is there.
        foreach (string deck in decks)
        {
            WorkOn(deck);
        }

        long started = Stopwatch.GetTimestamp();
        Thread[] workers = [.. Enumerable.Range(0, settings.Workers).Select(_ => new Thread(Work) { IsBackground = true })];
        Array.ForEach(workers, static worker => worker.Start());
        while (Stopwatch.GetElapsedTime(started) is var elapsed && elapsed < settings.Duration && failures.Count < MaxFailures)
        {
            TimeSpan rest = settings.Duration - elapsed;
            Thread.Sleep(rest < settings.Interval ? rest : settings.Interval);
            SoakSample sample = measure(Stopwatch.GetElapsedTime(started), Interlocked.Read(ref rounds));
            samples.Add(sample);
            sampled?.Invoke(sample);
        }

        stop.Cancel();
        Array.ForEach(workers, static worker => worker.Join());
        return new SoakResult(samples, SoakVerdict.Of(samples, settings.WarmUp), [.. failures]);

        void Work()
        {
            while (!stop.IsCancellationRequested && failures.Count < MaxFailures)
            {
                WorkOn(decks[(int)(Interlocked.Increment(ref next) % decks.Count)]);
            }
        }

        void WorkOn(string deck)
        {
            try
            {
                string hash = work(deck);
                if (hashes.GetOrAdd(deck, hash) != hash)
                {
                    failures.Enqueue(deck + ": other output than the first time.");
                }
            }
#pragma warning disable CA1031 // The run reports every exception; none may end the process.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                failures.Enqueue(deck + ": " + exception);
            }

            _ = Interlocked.Increment(ref rounds);
        }
    }

    /// <summary>Loads a deck, draws every slide as PNG, exports it to PDF and disposes it.</summary>
    /// <param name="path">The file.</param>
    /// <returns>A hash of everything that was written.</returns>
    public static string Process(string path)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var presentation = Presentation.Load(path);
        var render = new RenderOptions { Time = FixedTime.Instance };
        foreach (Slide slide in presentation.Slides)
        {
            using RenderedImage image = slide.RenderToImage(render: render);
            using var png = new MemoryStream();
            image.Save(png, RasterFormat.Png);
            hash.AppendData(png.GetBuffer(), 0, (int)png.Length);
        }

        using var pdf = new MemoryStream();
        _ = presentation.SaveAsPdf(pdf, new PdfExportOptions { Rendering = render });
        hash.AppendData(pdf.GetBuffer(), 0, (int)pdf.Length);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>Measures this process.</summary>
    public static SoakSample Measure(TimeSpan elapsed, long rounds)
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        string descriptors = OperatingSystem.IsLinux() ? "/proc/self/fd" : "/dev/fd";
        int handles = OperatingSystem.IsWindows() ? process.HandleCount : Directory.EnumerateFileSystemEntries(descriptors).Count();
        return new SoakSample(elapsed, process.WorkingSet64, GC.GetTotalMemory(forceFullCollection: false), handles, process.Threads.Count, rounds);
    }

    // A deck with a date field looks the same all day and night.
    private sealed class FixedTime : TimeProvider
    {
        public static readonly FixedTime Instance = new();

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        }
    }
}
