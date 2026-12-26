// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// The hostile SVG files of <c>tests/fixtures/imaging/svg/security.json</c> (T14.26.03, TR-IMG-013): entity and <c>use</c> bombs, external references, deep nesting,
/// huge data and cycles. Each one is loaded and drawn into a display list within its time and memory, and ends with a picture or with the exception of a limit.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMG-013")]
public sealed class SvgSecurityTests
{
    // Generous for a computer that does other work; a file that is not stopped needs hours.
    private const long MostBytes = 2L * 1024 * 1024 * 1024;

    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    private static readonly Lazy<Manifest> s_manifest = new(Load);

    public static IEnumerable<object[]> Files => s_manifest.Value.Files.Select(static file => new object[] { file.Name });

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Files))]
    public void AHostileFile_StopsWithinTheLimits(string name)
    {
        FileEntry file = s_manifest.Value.Files.Single(entry => entry.Name == name);
        byte[] data = file.ToBytes();
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();

        string[] codes = Draw(data, LimitAction.Clamp, out bool refused);

        TestContext.WriteLine(FormattableString.Invariant(
            $"{name}: {data.Length} bytes, {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms, {(GC.GetAllocatedBytesForCurrentThread() - before) >> 20} MiB, {string.Join(' ', codes)}{(refused ? ", refused" : string.Empty)}"));
        Assert.IsLessThan(MostBytes, GC.GetAllocatedBytesForCurrentThread() - before);
        foreach (string code in file.Diagnostics)
        {
            CollectionAssert.Contains(codes, code);
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Files))]
    public void AHostileFile_WithStrictLimits_IsRefusedWhereALimitIsReached(string name)
    {
        FileEntry file = s_manifest.Value.Files.Single(entry => entry.Name == name);

        string[] codes = Draw(file.ToBytes(), LimitAction.Fail, out bool refused);

        Assert.AreEqual(codes.Contains("PS1416"), refused, string.Join(' ', codes));
        Assert.IsTrue(refused || !file.Diagnostics.Contains("PS1416"), string.Join(' ', codes));
    }

    [TestMethod]
    public void TheFixtures_HaveEveryKindOfAttack()
    {
        string[] names = [.. s_manifest.Value.Files.Select(static file => file.Name)];
        foreach (string name in new[] { "entities-exponential", "use-exponential", "entity-external", "external-references", "nesting-deep", "path-huge", "gradient-cycle", "use-cycle" })
        {
            CollectionAssert.Contains(names, name);
        }
    }

    // Any other exception than that of a limit or of a file that cannot be read fails the test.
    private static string[] Draw(byte[] data, LimitAction action, out bool refused)
    {
        var sink = new CollectingDiagnosticsSink();
        var limits = new ImageLimits { Action = action };
        refused = false;
        try
        {
            var document = SvgDocument.Load(data, new SvgLoadOptions { Limits = limits, Diagnostics = sink });
            _ = document.Interpret(new SvgInterpretOptions { Limits = limits, Diagnostics = sink });
        }
        catch (ResourceLimitExceededException)
        {
            refused = true;
        }
        catch (ImageDecodeException exception)
        {
            Assert.AreEqual("PS1402", exception.Code.ToString());
        }

        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()).Distinct()];
    }

    private static Manifest Load()
    {
        string path = Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "tests", "fixtures", "imaging", "svg", "security.json");
        return JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(path), s_json)!;
    }

    private sealed record Manifest(FileEntry[] Files);

    private sealed record FileEntry(string Name, string[] Diagnostics, Part[] Parts)
    {
        public byte[] ToBytes()
        {
            var text = new StringBuilder();
            foreach (Part part in Parts)
            {
                _ = text.Insert(text.Length, part.Text, part.Repeat);
            }

            return Encoding.UTF8.GetBytes(text.ToString());
        }
    }

    private sealed record Part(string Text, int Repeat = 1);
}
