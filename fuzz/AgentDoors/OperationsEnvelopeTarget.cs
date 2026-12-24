// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.AgentDoors;

/// <summary>
/// The body of <c>POST /workspaces/{id}/operations</c> of the agent server (FR-AGT-509): the guard of the doors and then the envelope with every operation of the library. The target
/// <c>agent-request</c> tests the envelope alone, over a few small operations.
/// </summary>
internal sealed class OperationsEnvelopeTarget : IFuzzTarget
{
    private static readonly RequestLimits s_limits = ToolsetOptions.Default.RequestLimits;

    public string Name => "door-operations";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        """{"ops":[{"op":"setText","target":"slide:256/shape:2","text":"New title"}],"ifMatchVersion":4}""",
        """{"ops":[{"op":"addSlide","layout":{"hint":"bullets"},"placeholders":{"title":"Goals","body":"Grow\nLearn"},"as":"new"},{"op":"addShape","parent":"$new","kind":"autoShape","preset":"rect","bounds":{"x":"1in","y":"1in","width":"2in","height":"1in"},"text":"Box"}],"atomic":true,"returnDiff":true,"lint":false}""",
        """{"ops":[{"op":"deleteSlide","slides":["slide:257"]},{"op":"setCells","target":"slide:256/shape:4","values":[["4"]]}],"dryRun":true}""",
        """{"ops":[{"op":"setHyperlink","target":"slide:256/shape:2","event":"click","link":{"url":"https://example.com"}}],"options":{}}""",
        """{"ops":[{"op":"setText","target":"slide:256/shape:2","paragraphs":[{"runs":[{"text":"a","bold":true}],"level":1}]}]}""",
        """{"approved":true,"ops":[]}""",
        """[{"op":"undo"}]""");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "\"ops\":", "\"op\":", "\"target\":", "\"targets\":", "\"slides\":", "\"text\":", "\"bounds\":", "\"as\":", "\"event\":", "\"id\":", "\"ifMatchVersion\":", "\"atomic\":", "\"dryRun\":", "\"returnDiff\":", "\"lint\":",
        "\"deleteSlide\"", "\"setText\"", "\"addSlide\"", "\"addChart\"", "\"applyTheme\"", "\"slide:256\"", "\"slide:256/shape:2\"", "\"$new\"", "\"1in\"", "\"-1e9pt\"", "null", "true", "{}", "[]", "1e400", "\\ud800",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        return DoorInput.Run(input, static root =>
        {
            RequestReadResult read = RequestReader.Read(JsonMarshal.GetRawUtf8Value(root).ToArray(), OperationRegistry.Core, s_limits);
            if (read.Succeeded)
            {
                DoorInput.Require(read.Errors.Count == 0, "A request was read that has errors.");
                return new FuzzRunResult(read.Request!.Operations.Count, "read", string.Join(',', read.Request.Operations.Select(static operation => operation.GetType().Name)));
            }

            DoorInput.Require(read.Errors.Count > 0, "A request was refused without a reason.");
            foreach (RequestError error in read.Errors)
            {
                DoorInput.Require(error.Code.Length > 0 && (error.JsonPointer.Length == 0 || error.JsonPointer[0] == '/'), "An error has no code or a wrong pointer.");
            }

            return DoorInput.Refuse(read.Errors[0].Code);
        });
    }
}
