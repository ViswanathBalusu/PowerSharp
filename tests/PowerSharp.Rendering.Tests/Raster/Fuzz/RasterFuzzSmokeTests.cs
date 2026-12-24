// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Fuzz.Raster;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Fuzz;

/// <summary>Runs the work of the raster fuzz target in the unit tests (T25.15.03), with inputs that are the same in every run.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-RAS-012")]
[Requirement("FR-RAS-381")]
[Requirement("FR-RAS-382")]
public sealed class RasterFuzzSmokeTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AThousandInputs_EndInAPictureOrALimit()
    {
        var random = new Random(25);
        var labels = new HashSet<string>();
        for (int i = 0; i < 1000; i++)
        {
            byte[] input = new byte[RasterFuzzCase.Length];
            random.NextBytes(input);

            // Small pictures, but for one in fifty.
            if (i % 50 != 0)
            {
                input[6] = input[8] = 0;
            }

            labels.Add(Run(input, i)?.Label ?? "limit");
        }

        foreach (string label in (string[])["generated", "scene", "limit", "invalid-DanglingId", "invalid-SubListCycle"])
        {
            Assert.Contains(label, labels);
        }
    }

    [TestMethod]
    public void EveryScene_IsDrawn_AndTheSameAgain()
    {
        Assert.HasCount(Graphics.Testing.ConformanceScenes.All.Count, RasterFuzzCase.Scenes);
        for (int i = 0; i < RasterFuzzCase.Scenes.Count; i++)
        {
            byte[] input = RasterFuzzCase.Input(kind: 2, i, 159, 89);
            RasterFuzzOutcome? first = Run(input, i);
            Assert.IsNotNull(first, RasterFuzzCase.Scenes[i]);
            CollectionAssert.AreEqual(SHA256.HashData(first.Pixels), SHA256.HashData(Run(input, i)!.Pixels), RasterFuzzCase.Scenes[i]);
        }
    }

    [TestMethod]
    public void ShortInputs_AreFilledWithZeros()
    {
        Assert.AreEqual(4, Run([], 0)!.Pixels.Length);
        Assert.AreEqual("invalid-UnmatchedPop", Run([1], 0)!.Label);
    }

    // Null for a picture that is over a limit.
    private static RasterFuzzOutcome? Run(byte[] input, int number)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        try
        {
            return RasterFuzzCase.Run(input, scope);
        }
        catch (ResourceLimitExceededException)
        {
            return null;
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException($"Input {number}, {Convert.ToHexString(input)}: {exception.Message}", exception);
        }
    }
}
