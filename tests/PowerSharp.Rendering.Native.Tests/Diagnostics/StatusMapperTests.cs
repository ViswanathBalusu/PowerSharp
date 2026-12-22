// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Native.Diagnostics;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Diagnostics;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StatusMapperTests
{
    [TestMethod]
    [Requirement("FR-NAT-094")]
    [DataRow(-1, nameof(NativeStatusAction.RenderManaged), "PS2604", DiagnosticSeverity.Warning, "PS_ERR_INVALID_ARGUMENT")]
    [DataRow(-2, nameof(NativeStatusAction.DisableCore), "PS2602", DiagnosticSeverity.Warning, "PS_ERR_ABI_MISMATCH")]
    [DataRow(-3, nameof(NativeStatusAction.RenderManaged), "PS2604", DiagnosticSeverity.Warning, "PS_ERR_DECODE")]
    [DataRow(-4, nameof(NativeStatusAction.DisableCore), "PS2602", DiagnosticSeverity.Warning, "PS_ERR_UNSUPPORTED_VERSION")]
    [DataRow(-6, nameof(NativeStatusAction.RenderManaged), "PS2604", DiagnosticSeverity.Warning, "PS_ERR_OUT_OF_MEMORY")]
    [DataRow(-8, nameof(NativeStatusAction.RenderManaged), "PS2604", DiagnosticSeverity.Warning, "PS_ERR_CALLBACK")]
    [DataRow(-9, nameof(NativeStatusAction.RenderManaged), "PS2604", DiagnosticSeverity.Info, "PS_ERR_UNSUPPORTED")]
    [DataRow(-10, nameof(NativeStatusAction.RenderManaged), "PS2604", DiagnosticSeverity.Warning, "PS_ERR_INTERNAL")]
    [DataRow(-99, nameof(NativeStatusAction.RenderManaged), "PS2604", DiagnosticSeverity.Warning, "PS_ERR_INTERNAL")]
    public void Decide_Status_GivesActionCodeSeverityAndMessage(int status, string action, string code, DiagnosticSeverity severity, string name)
    {
        StatusDecision decision = StatusMapper.Decide(new NativeCallResult((PsStatus)status, "why it failed", LibraryVersion: "0.1.0+abi.2.0"));

        Assert.AreEqual(Enum.Parse<NativeStatusAction>(action), decision.Action);
        Assert.AreEqual(DiagnosticCode.Parse(code), decision.Diagnostic!.Code);
        Assert.AreEqual(severity, decision.Diagnostic.Severity);
        StringAssert.Contains(decision.Diagnostic.Message, name + ": why it failed", StringComparison.Ordinal);
        if (code == "PS2602")
        {
            StringAssert.Contains(decision.Diagnostic.Message, "binding ABI 1.0", StringComparison.Ordinal);
            StringAssert.Contains(decision.Diagnostic.Message, "native library 0.1.0+abi.2.0", StringComparison.Ordinal);
        }
    }

    [TestMethod]
    [Requirement("FR-NAT-093")]
    public void Decide_ContextCreationFailure_IsPs2603AndOkIsSilent()
    {
        StatusDecision failed = StatusMapper.Decide(new NativeCallResult(PsStatus.OutOfMemory, IsContextCreation: true));
        StatusDecision ok = StatusMapper.Decide(new NativeCallResult(PsStatus.Ok, IsContextCreation: true));

        Assert.AreEqual(NativeStatusAction.ManagedOnThread, failed.Action);
        Assert.AreEqual(DiagnosticCode.Parse("PS2603"), failed.Diagnostic!.Code);
        Assert.AreEqual(DiagnosticSeverity.Warning, failed.Diagnostic.Severity);
        Assert.AreEqual(new StatusDecision(NativeStatusAction.Succeed, null), ok);
    }

    [TestMethod]
    [Requirement("FR-NAT-094")]
    [DataRow("max_pixels: requested 500, allowed 100 (page target)", "MaxRenderPixels", 100L, 500L)]
    [DataRow("max_island_pixels: requested 9, allowed 8 (island target)", "MaxRasterIslandPixels", 8L, 9L)]
    [DataRow("memory_budget_bytes: requested 20, allowed 10 (surface)", "MemoryBudgetBytes", 10L, 20L)]
    [DataRow("max_layer_depth: requested 65, allowed 64 (layers)", "MaxRasterLayerDepth", 64L, 65L)]
    [DataRow("max_display_list_commands: requested 9, allowed 8 (section COMMANDS)", "MaxDisplayListCommands", 8L, 9L)]
    [DataRow("max_display_list_path_points: requested 9, allowed 8 (section PATHS)", "MaxDisplayListPathPoints", 8L, 9L)]
    [DataRow("max_display_list_resources_per_kind: requested 9, allowed 8 (section PAINTS)", "MaxDisplayListResourcesPerKind", 8L, 9L)]
    [DataRow("max_sub_list_depth: requested 33, allowed 32 (section SUBLISTS)", "MaxSubListDepth", 32L, 33L)]
    [DataRow("max_layer_pixels: requested 18446744073709551615, allowed 2 (layer)", "MaxRasterLayerPixels", 2L, long.MaxValue)]
    [DataRow("surface: the extent overflows", "MaxRenderPixels", 0L, 0L)]
    public void Apply_Limit_ThrowsWithTheChapter05Limit(string message, string limit, long configured, long observed)
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = new DiagnosticsOptions { Sink = sink }.CreateReporter();

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => StatusMapper.Apply(new NativeCallResult(PsStatus.Limit, message), reporter, CancellationToken.None));

        Assert.AreEqual(new LimitId(limit), thrown.LimitId);
        Assert.AreEqual(configured, thrown.ConfiguredValue);
        Assert.AreEqual(observed, thrown.ObservedValue);
    }

    [TestMethod]
    [Requirement("FR-NAT-094")]
    public void Apply_CancelledAndCallback_ThrowTheCallersTokenAndTheCapturedException()
    {
        DiagnosticsReporter reporter = new DiagnosticsOptions().CreateReporter();
        using var source = new CancellationTokenSource();
        source.Cancel();
        var failure = new InvalidOperationException("materializer");
        var cancelled = new OperationCanceledException("inside");

        OperationCanceledException thrown = Assert.ThrowsExactly<OperationCanceledException>(
            () => StatusMapper.Apply(new NativeCallResult(PsStatus.Cancelled), reporter, source.Token));
        InvalidOperationException rethrown = Assert.ThrowsExactly<InvalidOperationException>(
            () => StatusMapper.Apply(new NativeCallResult(PsStatus.Callback, Captured: failure), reporter, CancellationToken.None));
        OperationCanceledException rethrownCancellation = Assert.ThrowsExactly<OperationCanceledException>(
            () => StatusMapper.Apply(new NativeCallResult(PsStatus.Callback, Captured: cancelled), reporter, CancellationToken.None));

        Assert.AreEqual(source.Token, thrown.CancellationToken);
        Assert.AreSame(failure, rethrown);
        Assert.AreSame(cancelled, rethrownCancellation);
    }
}
