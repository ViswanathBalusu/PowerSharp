// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Security;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Benchmarks;

/// <summary>
/// Runs the benchmarks of encryption and signatures on small sizes, so that they keep working (T32.15.04). With the environment variable <c>POWERSHARP_BENCHMARK</c> set, as in
/// the performance job, it runs them at the sizes of the budgets, writes each result and fails when a budget is exceeded.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-SEC-001")]
[Requirement("NFR-SEC-002")]
[Requirement("NFR-SEC-004")]
public sealed class SecurityBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000)]
    public void EncryptionAndSignatures_AreMeasured()
    {
        bool full = s_output is not null;
        BudgetResult[] results =
        [
            full ? SecurityBenchmarks.DeriveKey() : SecurityBenchmarks.DeriveKey(1, 10_000),
            full ? SecurityBenchmarks.Decrypt() : SecurityBenchmarks.Decrypt(1, 1),
            full ? SecurityBenchmarks.Encrypt() : SecurityBenchmarks.Encrypt(1, 1),
            full ? SecurityBenchmarks.VerifySignature() : SecurityBenchmarks.VerifySignature(5, 1),
        ];
        foreach (BudgetResult result in results)
        {
            TestContext.WriteLine(result.ToString());
            if (s_output is not null)
            {
                File.AppendAllText(s_output, result + "\n");
            }
        }

        // Times are asserted in the performance job only: the load of another test machine is unknown.
        if (full)
        {
            Assert.IsTrue(results.All(static result => result.WithinBudget), string.Join("; ", results.Select(static result => result.ToString())));
        }
    }
}
