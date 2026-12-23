// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.DocumentModel;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Fuzz;

/// <summary>Replays the seed corpus of the operation-sequence fuzzer of the document model (T07.24.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DOM-015")]
public sealed class DocumentModelFuzzReplayTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void Seed_KeepsTheInvariantsAfterEveryStep(int seed)
    {
        Assert.HasCount(5, DocumentModelSequences.Seeds);
        Assert.IsGreaterThan(5, DocumentModelSequences.Run(DocumentModelSequences.Seeds[seed]));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void PseudoRandomInputs_KeepTheInvariants()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            byte[] input = new byte[2 * DocumentModelSequences.MaxSteps];
            uint state = 2463534242u + (uint)seed;
            for (int i = 0; i < input.Length; i++)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                input[i] = (byte)state;
            }

            _ = DocumentModelSequences.Run(input);
        }
    }
}
