// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using Microsoft.Extensions.AI;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-100")]
public sealed class RepeatedFailureTests
{
    private const string Bad = """{"op":"setText","target":"slide:999/shape:2","text":"x"}""";

    [TestMethod]
    [DataRow(3)]
    [DataRow(1)]
    public async Task SameFailingCall_RepeatedTooOften_EndsTheRun(int allowed)
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            Repeat(10, i => RunTest.Apply(Id(i), Bad)), options => options with { Budget = options.Budget with { MaxRepeatedFailures = allowed } }));
        List<AgentEvent> events = await test.RunAsync();
        _ = RunTest.AssertFailed(events, "PSA4108");
        Assert.AreEqual(allowed + 2, events.OfType<ToolCallResult>().Count(), "The first call, the repetitions that are allowed, and one more.");
        await test.AssertFreeAsync();
    }

    [TestMethod]
    public async Task Error_GoesBackToTheModel_WithItsCodeAndPlace()
    {
        await using RunTest test = await RunTest.CreateAsync(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", Bad), RunTest.Call("b", "describe_slide", """{"slide":"slide:999"}""")))
                .Turn(turn => turn.Expect(request =>
                {
                    Assert.Contains("\"jsonPointer\":\"/ops/0/target\"", RunTest.ResultOf(request, "a"));
                    Assert.Contains("\"error\":{\"code\":\"PSA", RunTest.ResultOf(request, "b"));
                }).RespondWithFunctionCalls(RunTest.Apply("c", RunTest.SetTitle("slide:256", "Repaired"))))
                .Respond("Done."));
        RunTest.AssertCompleted(await test.RunAsync());
        test.Model.VerifyAllConsumed();
        Assert.AreEqual("Repaired", (await test.TitlesAsync())[0]);
    }

    [TestMethod]
    public async Task DifferentCalls_ThatFail_DoNotAddUp()
    {
        await using RunTest test = await RunTest.CreateAsync(
            Repeat(8, i => RunTest.Apply(Id(i), Bad.Replace("999", (900 + i).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))).Respond("I give up."));
        RunTest.AssertCompleted(await test.RunAsync());
    }

    [TestMethod]
    public async Task SameCalls_ThatWork_AreNoFailure()
    {
        await using RunTest test = await RunTest.CreateAsync(Repeat(8, i => RunTest.Call(Id(i), "describe_presentation")).Respond("Done."));
        RunTest.AssertCompleted(await test.RunAsync());
    }

    private static string Id(int number)
    {
        return "c" + number.ToString(CultureInfo.InvariantCulture);
    }

    private static ChatScript Repeat(int count, Func<int, FunctionCallContent> call)
    {
        var script = new ChatScript();
        for (int i = 0; i < count; i++)
        {
            FunctionCallContent next = call(i);
            _ = script.Turn(turn => turn.RespondWithFunctionCalls(next));
        }

        return script;
    }
}
