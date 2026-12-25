// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Security.Cryptography;
using PowerSharp.Fuzz.Raster;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Rendering.Tests.Raster.Fuzz;

/// <summary>
/// The inputs of fixed findings of the target <c>raster</c>, <c>fuzz/regressions/raster</c>, drawn with the rules of the target (T25.15.04, TR-RAS-012): only a limit may refuse a picture, the memory is given
/// back, a render takes less than the time budget of the fuzzer and a second one has the same pixels. How a finding gets there is in <c>docs/testing/raster-fuzzing.md</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Fuzz)]
[Requirement("TR-RAS-012")]
public sealed class FuzzRegressionTests
{
    // The time budget of the oracle for an input.
    private static readonly TimeSpan s_mostTime = TimeSpan.FromSeconds(10);

    private static readonly string s_folder = Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "fuzz", "regressions", "raster");

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void EveryRegressionInput_KeepsTheRulesOfTheTarget()
    {
        string failures = string.Join(Environment.NewLine, Replay(s_folder));

        Assert.AreEqual(string.Empty, failures);
    }

    [TestMethod]
    public void AFolderWithoutInputs_Passes()
    {
        using var temp = new TestTempDirectory();

        Assert.IsEmpty(Replay(temp.Path));
        Assert.IsEmpty(Replay(Path.Combine(temp.Path, "missing")));
    }

    [TestMethod]
    public void AnInputThatFails_IsNamedWithItsBytes()
    {
        using var temp = new TestTempDirectory();
        File.WriteAllBytes(Path.Combine(temp.Path, "broken.bin"), [0x06, 0x3F]);

        string failure = Assert.ContainsSingle(Replay(temp.Path, static (_, _) => throw new InvalidOperationException("planted")));

        Assert.AreEqual("broken.bin (063F): System.InvalidOperationException: planted", failure);
    }

    private static List<string> Replay(string folder, Func<byte[], OperationScope, RasterFuzzOutcome>? draw = null)
    {
        List<string> failures = [];
        string[] files = Directory.Exists(folder) ? [.. Directory.GetFiles(folder, "*.bin").Order(StringComparer.Ordinal)] : [];
        foreach (string file in files)
        {
            byte[] input = File.ReadAllBytes(file);
            string label = $"{Path.GetFileName(file)} ({Convert.ToHexString(input)})";
            try
            {
                if (Draw(input) != Draw(input))
                {
                    failures.Add(label + ": the second render has other pixels");
                }
            }
            catch (Exception exception)
            {
                failures.Add($"{label}: {exception.GetType()}: {exception.Message}");
            }
        }

        return failures;

        string Draw(byte[] input)
        {
            using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
            long start = Stopwatch.GetTimestamp();
            string outcome;
            try
            {
                RasterFuzzOutcome drawn = draw is null ? RasterFuzzCase.Run(input, scope) : draw(input, scope);
                outcome = drawn.Label + " " + Convert.ToHexString(SHA256.HashData(drawn.Pixels));
            }
            catch (ResourceLimitExceededException exception)
            {
                outcome = "limit " + exception.LimitId;
            }

            TimeSpan time = Stopwatch.GetElapsedTime(start);
            return time <= s_mostTime ? outcome : throw new TimeoutException($"a render took {time.TotalSeconds:F1} s");
        }
    }
}
