// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Agents.AgUi;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.AgentDoors;

/// <summary>The input of the AG-UI endpoint (FR-AGT-201, FR-AGT-509). The seeds have the forms of the rejected inputs of <c>tests/PowerSharp.Agents.AgUi.Tests/Fixtures</c> next to good ones.</summary>
internal sealed class AgUiInputTarget : IFuzzTarget
{
    public string Name => "door-agui-input";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        """{"threadId":"thread-1","runId":"run-1","state":{},"messages":[{"id":"m1","role":"user","content":"Make a title."}],"tools":[],"context":[],"forwardedProps":{}}""",
        """{"protocolVersion":"1.0","threadId":"thread-1","runId":"run-1","parentRunId":"run-0","state":{"client":{"currentSlide":"slide:256","selection":["slide:256/shape:2"],"view":{"zoom":1.5}}},"messages":[{"id":"m1","role":"user","content":[{"type":"text","text":"Look."},{"type":"image","source":{"type":"data","value":"QQ==","mimeType":"image/png"}}]}],"context":[{"description":"Page","value":"Plans"}],"forwardedProps":{"powersharp":{"workspaceId":"w_1"}}}""",
        """{"threadId":"t","runId":"r","messages":[{"id":"a","role":"assistant","content":"","toolCalls":[{"id":"c","type":"function","function":{"name":"describe_slide","arguments":"{}"}}]},{"id":"b","role":"tool","toolCallId":"c","content":"{}"}],"resume":[{"interruptId":"int-1","status":"resolved","payload":{"approved":true}},{"interruptId":"int-2","status":"cancelled"}]}""",
        """{"threadId":"t","runId":"r","messages":[],"tools":[{"name":"show","description":"Shows.","parameters":{"type":"object"}}]}""",
        """{"protocolVersion":"2.0","threadId":"t","runId":"r","messages":[]}""",
        """{"threadId":"t","runId":"r","messages":{}}""",
        """{"threadId":1,"runId":null}""",
        """[]""");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "\"threadId\":", "\"runId\":", "\"parentRunId\":", "\"protocolVersion\":", "\"messages\":", "\"state\":", "\"client\":", "\"currentSlide\":", "\"selection\":", "\"view\":", "\"zoom\":", "\"tools\":",
        "\"context\":", "\"description\":", "\"value\":", "\"forwardedProps\":", "\"powersharp\":", "\"workspaceId\":", "\"resume\":", "\"interruptId\":", "\"status\":", "\"payload\":", "\"id\":", "\"role\":",
        "\"content\":", "\"type\":", "\"source\":", "\"mimeType\":", "\"toolCalls\":", "\"toolCallId\":", "\"user\"", "\"assistant\"", "\"tool\"", "\"system\"", "\"text\"", "\"image\"", "\"document\"", "\"data\"",
        "\"url\"", "\"1.0\"", "\"2.0\"", "\"slide:256\"", "null", "true", "{}", "[]", "1e400", "\\ud800",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        return DoorInput.Run(input, static root =>
        {
            RunAgentInput read = RunAgentInputReader.Read(root, DoorInput.Limits);
            DoorInput.Require(read.ThreadId.Length > 0 && read.RunId.Length > 0, "An input was read without a thread or a run.");
            DoorInput.Require(read.Messages.Count <= DoorInput.Limits.MaxRequestMessages, "An input was read with too many messages.");
            DoorInput.Require(read.Context.Sum(static entry => entry.Description.Length + entry.Value.Length) <= DoorInput.Limits.MaxClientContextBytes, "An input was read with too much context.");
            DoorInput.Require(read.Client is null || read.Client.Selection.Count <= Agents.ClientState.MaxSelection, "An input was read with too large a selection.");
            string outcome = "read" + (read.Messages.Count > 0 ? " messages" : string.Empty) + (read.Context.Count > 0 ? " context" : string.Empty)
                + (read.Resume.Count > 0 ? " resume" : string.Empty) + (read.Tools.Count > 0 ? " tools" : string.Empty) + (read.Client is null ? string.Empty : " client") + (read.WorkspaceId is null ? string.Empty : " workspace");
            return new FuzzRunResult(read.Messages.Count + read.Context.Count + read.Resume.Count, outcome, read.ThreadId + " " + read.RunId + " " + read.WorkspaceId + " " + read.Client?.CurrentSlide);
        });
    }
}
