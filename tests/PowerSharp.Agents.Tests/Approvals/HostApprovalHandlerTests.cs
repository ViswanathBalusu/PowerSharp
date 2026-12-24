// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Approvals;

/// <summary>What a run may change without a person. Until a run can ask one (S41.04), the rest is refused.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-134")]
public sealed class HostApprovalHandlerTests
{
    private const string DeleteSlide = """{"op":"deleteSlide","slides":["slide:256"]}""";
    private const string DeleteShape = """{"op":"deleteElement","targets":["slide:256/shape:2"]}""";
    private const string AddSlide = """{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"Three"}}""";
    private const string Resize = """{"op":"setSlideSize","preset":"screen4x3"}""";

    [TestMethod]
    [DataRow(ApprovalMode.None, DeleteSlide, true)]
    [DataRow(ApprovalMode.Impact, DeleteSlide, false)]
    [DataRow(ApprovalMode.Impact, DeleteShape, true)]
    [DataRow(ApprovalMode.Impact, AddSlide, true)]
    [DataRow(ApprovalMode.Impact, Resize, false)]
    [DataRow(ApprovalMode.None, Resize, true)]
    [DataRow(ApprovalMode.Always, AddSlide, false)]
    [DataRow(ApprovalMode.Always, DeleteShape, false)]
    public async Task Change_ByModeAndImpact_IsMadeOrRefused(ApprovalMode mode, string operation, bool isAllowed)
    {
        await RunAsync(new ApprovalPolicy { Mode = mode }, isAllowed, operation);
    }

    [TestMethod]
    [DataRow(1, 5, false)]
    [DataRow(2, 5, true)]
    [DataRow(2, 1, false)]
    public async Task Change_AtTheThresholds_IsRefusedAbove(int elements, int slides, bool isAllowed)
    {
        await RunAsync(
            new ApprovalPolicy { MaxDeletedElements = elements, MaxChangedSlides = slides }, isAllowed, DeleteShape, DeleteShape.Replace("256", "257", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Change_StricterChannel_Holds()
    {
        await RunAsync(
            new ApprovalPolicy { ChannelModes = new Dictionary<ChangeChannel, ApprovalMode> { [ChangeChannel.A2A] = ApprovalMode.Always } }, false, ChangeChannel.A2A, AddSlide);
    }

    [TestMethod]
    public async Task Undo_UnderAlways_IsRefused()
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("a", "undo"))).Respond("Done."),
            options => options with { Approval = new ApprovalPolicy { Mode = ApprovalMode.Always } }));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        Assert.IsFalse((await test.StateAsync()).Workspace.CanRedo);
    }

    private static Task RunAsync(ApprovalPolicy policy, bool isAllowed, params string[] operations)
    {
        return RunAsync(policy, isAllowed, ChangeChannel.Api, operations);
    }

    private static async Task RunAsync(ApprovalPolicy policy, bool isAllowed, ChangeChannel channel, params string[] operations)
    {
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", operations))).Respond("Done."), options => options with { Approval = policy }));
        long before = (await test.StateAsync()).Workspace.Version;
        List<AgentEvent> events = await test.RunAsync(channel: channel);
        RunTest.AssertCompleted(events);
        ToolCallResult result = events.OfType<ToolCallResult>().Single();
        Assert.AreEqual(!isAllowed, result.IsError, result.Result);
        Assert.AreEqual(isAllowed, (await test.StateAsync()).Workspace.Version > before);
        if (!isAllowed)
        {
            Assert.Contains("PSA3901", result.Result);
        }
    }
}
