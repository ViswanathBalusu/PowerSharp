// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-AGT-030")]
public sealed class ErrorMappingTests
{
    /// <summary>The AG-UI column of the table in spec 41 section 5.5; 0 is RUN_ERROR.</summary>
    [TestMethod]
    [DataRow("PSA4101", 404)]
    [DataRow("PSA4102", 409)]
    [DataRow("PSA4103", 0)]
    [DataRow("PSA4104", 0)]
    [DataRow("PSA4105", 0)]
    [DataRow("PSA4106", 0)]
    [DataRow("PSA4108", 0)]
    [DataRow("PSA4109", 503)]
    [DataRow("PSA4110", 400)]
    [DataRow("PSA4113", 400)]
    [DataRow("PSA4114", 0)]
    [DataRow("PSA3809", 0)]
    public void Code_BeforeTheStream_HasItsStatus(string code, int status)
    {
        Assert.AreEqual(status == 0 ? null : status, AgUiErrorMapper.StatusOf(new AgentHostException(code)));
    }

    [TestMethod]
    public void Limit_BeforeTheStream_Is413()
    {
        Assert.AreEqual(413, AgUiErrorMapper.StatusOf(AgUiErrors.TooLarge("/messages", "Too many.")));
    }

    [TestMethod]
    [Requirement("FR-AGT-212")]
    public void Defect_SaysNothingOfItsCause()
    {
        RunErrorEvent error = EventMapper.Fail(AgUiErrors.Defect(new InvalidOperationException("key-123456")));
        Assert.AreEqual("PSA3809", error.Code);
        Assert.DoesNotContain("key-123456", error.ToString());
    }

    [TestMethod]
    public async Task Problem_HasTheMembersOfRfc9457()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript());
        JsonElement problem = await test.RefuseAsync(test.Input("Hi").ToJsonString(), HttpStatusCode.NotFound, "PSA4101", AgUiTest.Bob);
        Assert.IsTrue(Uri.TryCreate(problem.GetProperty("type").GetString(), UriKind.Absolute, out _));
        Assert.AreEqual("Not Found", problem.GetProperty("title").GetString());
        Assert.AreNotEqual(string.Empty, problem.GetProperty("detail").GetString());
    }

    [TestMethod]
    public async Task SecondRun_InTheWorkspace_Is409()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()));
        Task<AgUiStream> first = test.StreamAsync(test.Input("Hi"));
        Assert.IsTrue(await Task.Run(() => SpinWait.SpinUntil(() => test.Kit.Client.ConsumedTurnCount == 1, AgUiTest.Patience)));
        JsonObject input = test.Input("Me too", "client-run-2", messageId: "message-2");
        _ = await test.RefuseAsync(input.ToJsonString(), HttpStatusCode.Conflict, "PSA4102");
        Assert.IsFalse((await test.MessagesAsync())[0].IsDetached, "What was refused has not rewound the thread.");
        await test.Host.CancelRunAsync(AgUiTest.Ann, (await test.StateAsync()).Run!.Id);
        Assert.AreEqual("cancelled", (await first).Outcome);
    }

    [TestMethod]
    public async Task Budget_ThatIsUsedUp_IsARunError()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Call("a", "describe_presentation"))),
            options => options with { Budget = RunBudget.Default with { MaxModelCalls = 1 } });
        AgUiStream stream = await test.StreamAsync(test.Input("Hi"));
        stream.AssertError("PSA4108");
        Assert.AreEqual("RUN_STARTED", stream.Types[0]);
    }

    [TestMethod]
    public async Task Answer_ThatComesTooLate_IsAnError()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Call("call-1", "apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide:256"]}]}"""))));
        AgUiStream asked = await test.StreamAsync(test.Input("Delete it."));
        test.Kit.Clock.Advance(test.Host.Options.Limits.InteractionTimeout + TimeSpan.FromSeconds(1));
        JsonObject input = await test.ResumeAsync("r", AgUiTest.Answer(asked.Interrupts[0].GetProperty("id").GetString()!, """{"approved":true}"""));
        (await test.StreamAsync(input)).AssertError("PSA4105");
        Assert.HasCount(2, await test.TitlesAsync());
    }

    [TestMethod]
    public async Task Host_ThatIsShuttingDown_Is503()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript());
        await test.Host.DisposeAsync();
        _ = await test.RefuseAsync(test.Input("Hi").ToJsonString(), HttpStatusCode.ServiceUnavailable);
    }
}
