// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using PowerSharp.CorpusGen;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Native;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.Reliability;

/// <summary>
/// A native library that is missing, damaged, not ours or of another interface version costs at most 50 ms: the page is drawn by the managed backend, with the same bytes, and a diagnostic says why
/// (T35.10.06). The library is loaded once for a process, so each case has a process of its own: this assembly, started again with a filter for <see cref="Child_DrawsWithTheLibraryOfTheCase"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[TestCategory(TestCategories.Slow)]
[DoNotParallelize] // It measures time.
[Requirement("NFR-NFR-156")]
public sealed class NativeFallbackTests
{
    private const string EnvLibrary = "POWERSHARP_FALLBACK_LIBRARY";
    private const string EnvReport = "POWERSHARP_FALLBACK_REPORT";
    private const double BudgetMilliseconds = 50;
    private const int Runs = 3;

    private static string FileName => OperatingSystem.IsWindows() ? "powersharp_render.dll" : OperatingSystem.IsMacOS() ? "libpowersharp_render.dylib" : "libpowersharp_render.so";

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void MissingLibrary_FallsBack()
    {
        using var directory = new TestTempDirectory();

        AssertFallsBack(directory.GetPath(FileName), "PS2601");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void CorruptLibrary_FallsBack()
    {
        using var directory = new TestTempDirectory();
        string path = directory.GetPath(FileName);
        byte[] noise = new byte[200_000];
        new Random(1).NextBytes(noise);
        File.WriteAllBytes(path, noise);

        AssertFallsBack(path, "PS2601");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EmptyLibrary_FallsBack()
    {
        using var directory = new TestTempDirectory();
        string path = directory.GetPath(FileName);
        File.WriteAllBytes(path, []);

        AssertFallsBack(path, "PS2601");
    }

    // Half of a download. The start of the file is a valid header.
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void TruncatedLibrary_FallsBack()
    {
        byte[] library = File.ReadAllBytes(BuiltOrInconclusive("release"));
        using var directory = new TestTempDirectory();
        string path = directory.GetPath(FileName);
        File.WriteAllBytes(path, library[..(library.Length / 2)]);

        AssertFallsBack(path, "PS2601");
    }

    // A library of the runtime: it loads, and has none of our functions.
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void LibraryOfSomethingElse_FallsBack()
    {
        string name = OperatingSystem.IsWindows() ? "System.IO.Compression.Native.dll" : OperatingSystem.IsMacOS() ? "libSystem.Native.dylib" : "libSystem.Native.so";
        string path = Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), name);
        Assert.IsTrue(File.Exists(path), path);

        AssertFallsBack(path, "PS2601");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void LibraryOfAnotherInterface_FallsBack()
    {
        AssertFallsBack(BuiltOrInconclusive(Path.Combine("abi2", "release")), "PS2602");
    }

    /// <summary>The counterpart: the library that fits is used, so the cases above do not pass because nothing native is ever tried.</summary>
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void FittingLibrary_IsUsed()
    {
        Report report = RunChild(BuiltOrInconclusive("release"));

        Assert.AreEqual(nameof(RasterBackendKind.Native), report.Backend);
    }

    /// <summary>The child of the cases: a test that does its work only when a case started the process.</summary>
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Child_DrawsWithTheLibraryOfTheCase()
    {
        if (Environment.GetEnvironmentVariable(EnvLibrary) is not { Length: > 0 } library)
        {
            Assert.Inconclusive("This test is the child process of the other ones; it runs only when they start it.");
            return;
        }

        using Presentation deck = ReliabilityDecks.Load(SizeClass.XS);

        // The managed backend first: the time of the fallback is not the one of the first page.
        using RenderedImage managed = deck.Slides[0].RenderToImage(new RasterOptions { Backend = RasterBackendKind.Managed }, ReliabilityDecks.Render());
        long started = Stopwatch.GetTimestamp();
        IRasterBackendFactory factory = NativeRenderCore.CreateFactory(new NativeBackendOptions(NativeMode.Prefer, library));
        bool isAvailable = factory.IsAvailable;
        double milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

        var sink = new CollectingDiagnosticsSink();
        var options = new RasterOptions { Backend = RasterBackendKind.Native, BackendOptions = new RasterBackendOptions { Diagnostics = sink, Backends = RasterBackendRegistry.ManagedOnly.WithNative(factory) } };
        using RenderedImage image = deck.Slides[0].RenderToImage(options, ReliabilityDecks.Render() with { Diagnostics = sink });
        string codes = string.Join(',', sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()).Where(static code => code.StartsWith("PS26", StringComparison.Ordinal)).Distinct());
        string status = string.Join(',', NativeRenderCore.Status.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()));
        File.WriteAllLines(
            Environment.GetEnvironmentVariable(EnvReport)!,
            [isAvailable.ToString(), milliseconds.ToString("R", CultureInfo.InvariantCulture), image.Backend.ToString(), (Hash(managed) == Hash(image)).ToString(), codes, status]);
    }

    private static void AssertFallsBack(string library, string code)
    {
        double shortest = double.PositiveInfinity;
        for (int run = 0; run < Runs && shortest >= BudgetMilliseconds; run++)
        {
            Report report = RunChild(library);
            Assert.IsFalse(report.IsAvailable);
            Assert.AreEqual(nameof(RasterBackendKind.Managed), report.Backend);
            Assert.IsTrue(report.IsSameAsManaged, "The page has other pixels than the one of the managed backend.");
            Assert.AreEqual(code, report.StatusCodes);
            Assert.AreEqual("PS2601", report.Codes, "What the render reports (FR-RAS-353).");

            // Another program can make a run longer, never shorter.
            shortest = Math.Min(shortest, report.Milliseconds);
        }

        Assert.IsLessThan(BudgetMilliseconds, shortest);
    }

    private static string BuiltOrInconclusive(string folder)
    {
        string root = typeof(NativeFallbackTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(static attribute => attribute.Key == "PowerSharp.NativeTargetDir").Value!;
        string path = Path.Combine(root, folder, FileName);
        if (!File.Exists(path))
        {
            Assert.Inconclusive("The native library is not built: " + folder);
        }

        return path;
    }

    private static Report RunChild(string library)
    {
        using var directory = new TestTempDirectory();
        string reportPath = directory.GetPath("report.txt");
        string assembly = typeof(NativeFallbackTests).Assembly.Location;
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(assembly)! };
        if (Environment.ProcessPath is { } host && string.Equals(Path.GetFileNameWithoutExtension(host), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.FileName = host;
        }

        foreach (string argument in (string[])[assembly, "--filter", "FullyQualifiedName=" + typeof(NativeFallbackTests).FullName + "." + nameof(Child_DrawsWithTheLibraryOfTheCase), "--progress", "off", "--no-ansi"])
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment[EnvLibrary] = library;
        start.Environment[EnvReport] = reportPath;
        using Process process = Process.Start(start) ?? throw new InvalidOperationException("The child process did not start.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromSeconds(120)))
        {
            process.Kill(entireProcessTree: true);
        }

        process.WaitForExit();
        Assert.IsTrue(File.Exists(reportPath), "The child wrote no report.\n" + output.Result + error.Result);
        string[] lines = File.ReadAllLines(reportPath);
        return new Report(bool.Parse(lines[0]), double.Parse(lines[1], CultureInfo.InvariantCulture), lines[2], bool.Parse(lines[3]), lines[4], lines[5]);
    }

    private static string Hash(RenderedImage image)
    {
        using var output = new MemoryStream();
        image.Save(output, RasterFormat.Png);
        return Convert.ToHexString(SHA256.HashData(output.ToArray()));
    }

    private sealed record Report(bool IsAvailable, double Milliseconds, string Backend, bool IsSameAsManaged, string Codes, string StatusCodes);
}
