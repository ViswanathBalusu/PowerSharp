// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Security.Cryptography;
using PowerSharp.Conversion;
using PowerSharp.CorpusGen;
using PowerSharp.Graphics.Building;
using PowerSharp.Integration.Tests.Reliability;
using PowerSharp.Primitives.Threading;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.Platform;

/// <summary>
/// Without threads the calls that can work on several slides or files at once do one after the other, on the thread of the caller, and write the same bytes (T35.08.02). The switch
/// <see cref="ParallelismPolicy.ForceSequentialSwitchName"/> stands for browser-wasm here: <see cref="ParallelismPolicy"/> takes the same path for both. The smoke step <c>sequential</c> does the
/// same in the browser.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[TestCategory(TestCategories.Slow)]
[DoNotParallelize] // The switch is one of the process.
[Requirement("NFR-NFR-124")]
public sealed class SequentialFallbackTests
{
    private const int Degree = 8;

    private static readonly ExportFormat[] s_formats =
    [
        ExportFormat.Pptx, ExportFormat.Odp, ExportFormat.Ppt, ExportFormat.Pdf, ExportFormat.Xps, ExportFormat.Tiff, ExportFormat.Gif, ExportFormat.Html, ExportFormat.Html5, ExportFormat.Markdown,
    ];

    public static IEnumerable<object[]> Formats => s_formats.Select(static format => new object[] { format });

    [TestMethod]
    [DynamicData(nameof(Formats))]
    [Timeout(TestTimeouts.Slow)]
    public void Conversion_WithoutThreads_StaysOnTheThreadOfTheCallerAndWritesTheSame(ExportFormat format)
    {
        byte[] input = ReliabilityDecks.File(SizeClass.S);
        string expected = Hash(Convert(input, format, new ThreadRecorder()));
        var recorder = new ThreadRecorder();

        string actual = WithoutThreads(() => Hash(Convert(input, format, recorder)));

        Assert.AreEqual(expected, actual);
        recorder.AssertOnlyTheCaller();
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Batch_WithoutThreads_ConvertsOneFileAfterTheOther()
    {
        using var directory = new TestTempDirectory();
        string[] inputs = new string[6];
        for (int i = 0; i < inputs.Length; i++)
        {
            inputs[i] = directory.GetPath("deck" + (char)('a' + i) + ".pptx");
            File.WriteAllBytes(inputs[i], ReliabilityDecks.File(SizeClass.XS));
        }

        string[] expected = Batch(inputs, directory.GetPath("threads"), new ThreadRecorder());
        var recorder = new ThreadRecorder();

        string[] actual = WithoutThreads(() => Batch(inputs, directory.GetPath("sequential"), recorder));

        CollectionAssert.AreEqual(expected, actual);
        recorder.AssertOnlyTheCaller();
    }

    private static string[] Batch(string[] inputs, string folder, ThreadRecorder recorder)
    {
        _ = Directory.CreateDirectory(folder);
        ConvertOptions options = Options(recorder) with { Format = ExportFormat.Pdf };
        BatchConversionResult result = Converter.ConvertBatch(inputs, folder, options);
        Assert.IsTrue(result.Items.All(static item => item.Succeeded), string.Join('\n', result.Items.Select(static item => item.ErrorMessage)));
        return [.. Directory.GetFiles(folder).Order(StringComparer.Ordinal).Select(static path => Path.GetFileName(path) + " " + Hash(File.ReadAllBytes(path)))];
    }

    private static byte[] Convert(byte[] input, ExportFormat format, ThreadRecorder recorder)
    {
        using var deck = Presentation.Load(input, new LoadOptions { MaxDegreeOfParallelism = Degree, Fonts = ReliabilityDecks.Fonts });
        return ReliabilityDecks.Convert(deck, format, Options(recorder));
    }

    private static ConvertOptions Options(ThreadRecorder recorder)
    {
        return new ConvertOptions
        {
            MaxDegreeOfParallelism = Degree,
            Load = new LoadOptions { MaxDegreeOfParallelism = Degree, Fonts = ReliabilityDecks.Fonts },
            Rendering = ReliabilityDecks.Render() with { MaxDegreeOfParallelism = Degree, Overlay = recorder },
            Raster = new RasterOptions { MaxLongEdge = 320 },
        };
    }

    // On a thread of its own, which is none of the thread pool: a build there cannot run on the thread of the caller by chance.
    private static T WithoutThreads<T>(Func<T> action)
    {
        T? result = default;
        Exception? failure = null;
        AppContext.SetSwitch(ParallelismPolicy.ForceSequentialSwitchName, true);
        try
        {
            var caller = new Thread(() =>
            {
                try
                {
                    ThreadRecorder.Caller = Environment.CurrentManagedThreadId;
                    result = action();
                }
#pragma warning disable CA1031 // An exception on a thread of the test would end the process.
                catch (Exception exception)
#pragma warning restore CA1031
                {
                    failure = exception;
                }
            });
            caller.Start();
            caller.Join();
        }
        finally
        {
            AppContext.SetSwitch(ParallelismPolicy.ForceSequentialSwitchName, false);
        }

        return failure is null ? result! : throw new AssertFailedException(failure.ToString(), failure);
    }

    private static string Hash(byte[] data)
    {
        return System.Convert.ToHexString(SHA256.HashData(data));
    }

    // Draws nothing, and writes down which thread builds the pages.
    private sealed class ThreadRecorder : ISceneOverlay
    {
        private readonly ConcurrentDictionary<int, bool> _threads = new();

        public static int Caller { get; set; }

        public void Render(DisplayListBuilder builder, SceneMetrics metrics, PageRef page)
        {
            _ = _threads.TryAdd(Environment.CurrentManagedThreadId, true);
        }

        public void AssertOnlyTheCaller()
        {
            // The formats of the model draw no page.
            Assert.IsTrue(_threads.Keys.All(static thread => thread == Caller), "Pages were built on other threads than the one of the caller.");
        }
    }
}
