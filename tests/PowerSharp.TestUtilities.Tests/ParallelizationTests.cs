// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Testing.Tests;

/// <summary>Shared by the two rendezvous classes: each signals itself, then waits for the other.</summary>
internal static class Rendezvous
{
    public static readonly ManualResetEventSlim A = new(false);

    public static readonly ManualResetEventSlim B = new(false);

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);
}

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-009")]
public sealed class ParallelizationConfigTests
{
    [TestMethod]
    public void TestConfig_CopiedNextToTheAssembly_RequestsClassLevelParallelism()
    {
        string file = System.IO.Path.Combine(AppContext.BaseDirectory, typeof(ParallelizationConfigTests).Assembly.GetName().Name + ".testconfig.json");

        Assert.IsTrue(File.Exists(file), file);
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        JsonElement parallelism = document.RootElement.GetProperty("mstest").GetProperty("parallelism");
        Assert.IsTrue(parallelism.GetProperty("enabled").GetBoolean());
        Assert.AreEqual("class", parallelism.GetProperty("scope").GetString());
    }

    [TestMethod]
    public void InvariantGlobalization_TestProject_IsOn()
    {
        Assert.IsTrue(AppContext.TryGetSwitch("System.Globalization.Invariant", out bool invariant) && invariant);
    }
}

/// <summary>
/// Two classes that each wait for the other: they finish only when MSTest runs classes in parallel
/// (FR-TST-009). A serial run makes the first one time out.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-009")]
public sealed class ParallelClassOneTests
{
    [TestMethod]
    public void Methods_RunWhileAnotherClassRuns_ClassesAreParallel()
    {
        if (Environment.ProcessorCount < 2)
        {
            Assert.Inconclusive("Needs at least two processors.");
        }

        Rendezvous.A.Set();
        Assert.IsTrue(Rendezvous.B.Wait(Rendezvous.Timeout), "the other class did not run at the same time");
    }
}

/// <inheritdoc cref="ParallelClassOneTests"/>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-009")]
public sealed class ParallelClassTwoTests
{
    [TestMethod]
    public void Methods_RunWhileAnotherClassRuns_ClassesAreParallel()
    {
        if (Environment.ProcessorCount < 2)
        {
            Assert.Inconclusive("Needs at least two processors.");
        }

        Rendezvous.B.Set();
        Assert.IsTrue(Rendezvous.A.Wait(Rendezvous.Timeout), "the other class did not run at the same time");
    }
}

/// <summary>The methods of one class never overlap at class-level scope.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-009")]
public sealed class SerialWithinClassTests
{
    private static int s_active;

    private static int s_maxActive;

    private static void Work()
    {
        int now = Interlocked.Increment(ref s_active);
        InterlockedMax(ref s_maxActive, now);
        Thread.Sleep(150);
        Interlocked.Decrement(ref s_active);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        do
        {
            seen = Volatile.Read(ref target);
        }
        while (value > seen && Interlocked.CompareExchange(ref target, value, seen) != seen);
    }

    [TestMethod]
    public void First_Always_DoesNotOverlapTheOtherMethods()
    {
        Work();
        Assert.AreEqual(1, Volatile.Read(ref s_maxActive));
    }

    [TestMethod]
    public void Second_Always_DoesNotOverlapTheOtherMethods()
    {
        Work();
        Assert.AreEqual(1, Volatile.Read(ref s_maxActive));
    }

    [TestMethod]
    public void Third_Always_DoesNotOverlapTheOtherMethods()
    {
        Work();
        Assert.AreEqual(1, Volatile.Read(ref s_maxActive));
    }
}
