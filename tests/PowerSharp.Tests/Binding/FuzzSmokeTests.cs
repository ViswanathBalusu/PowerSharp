// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Binding;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Binding;

/// <summary>The smoke run of the fuzz target of template binding (T40.37.03): 10,000 mutations of its seeds break no rule.</summary>
[TestClass]
[TestCategory(TestCategories.Fuzz)]
[Requirement("FR-ENH-047")]
[Requirement("FR-ENH-400")]
public sealed class FuzzSmokeTests
{
    private const int Mutations = 10_000;
    private const int MaxInputLength = 8 * 1024;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Run_TenThousandMutations_FindNothing()
    {
        var random = new Random(40_37_03);
        var pool = new List<string>(BindingFuzzCase.Seeds);
        var outcomes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < Mutations; i++)
        {
            string input = Mutate(pool[random.Next(pool.Count)], random);
            try
            {
                string outcome = BindingFuzzCase.Run(input).Outcome;
                outcomes[outcome] = outcomes.GetValueOrDefault(outcome) + 1;
                if (random.Next(outcome == "bound" ? 2 : 200) == 0)
                {
                    // Later mutations go on from inputs that were bound, so that they get far from the seeds and still reach the binder. An error mostly hides what comes after it.
                    pool.Add(input);
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Assert.Fail("Mutation " + i + " ended with " + exception + "\nfor the input\n" + input);
            }
        }

        // The run is of use only when the mutations reach the binder and its limits.
        Assert.IsGreaterThan(1_000, outcomes.GetValueOrDefault("bound"));
        Assert.IsGreaterThan(100, outcomes.GetValueOrDefault("PSA4003"));
        Assert.IsGreaterThan(0, outcomes.GetValueOrDefault("PSA4002"));
    }

    [TestMethod]
    public void TheSeeds_AreBound()
    {
        Assert.IsTrue(BindingFuzzCase.Seeds.All(static seed => BindingFuzzCase.Run(seed).Outcome == "bound"));
    }

    private static string Mutate(string input, Random random)
    {
        var text = new StringBuilder(input);
        for (int n = random.Next(1, 5); n > 0; n--)
        {
            int at = random.Next(text.Length + 1);
            int length = Math.Min(random.Next(1, 40), text.Length - at);
            switch (random.Next(5))
            {
                case 0:
                    _ = text.Insert(at, BindingFuzzCase.Dictionary[random.Next(BindingFuzzCase.Dictionary.Count)]);
                    break;
                case 1:
                    _ = text.Remove(at, length);
                    break;
                case 2:
                    string piece = text.ToString(at, length);
                    _ = text.Insert(random.Next(text.Length + 1), piece, random.Next(1, 9));
                    break;
                case 3 when at < text.Length:
                    text[at] = (char)random.Next(0x20, 0x7F);
                    break;
                default:
                    _ = text.Insert(at, (char)random.Next(0x10000));
                    break;
            }
        }

        return text.Length > MaxInputLength ? text.ToString(0, MaxInputLength) : text.ToString();
    }
}
