// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agent.Scenarios;

/// <summary>Runs a scenario once before the tests, so that no test pays for the compilation of all that code out of its ten seconds.</summary>
[TestClass]
public static class WarmUp
{
    [AssemblyInitialize]
    public static void Run(TestContext context)
    {
        Assert.IsTrue(ScenarioRunner.Run(ScenarioTests.Read("create-edit-undo/dry-run-first")).Succeeded);
        context.CancellationToken.ThrowIfCancellationRequested();
    }
}
