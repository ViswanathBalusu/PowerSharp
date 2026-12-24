// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using PowerSharp.Agents.A2A;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.AgentDoors;

/// <summary>
/// The requests of A2A in both bindings (FR-AGT-253, FR-AGT-509). A JSON object with <c>jsonrpc</c> is a call, whose method says how its parameters are read; another one is the body of
/// <c>message:send</c>; and an input that begins with <c>?</c> is the query of <c>GET /tasks</c> and <c>GET /tasks/{id}</c>.
/// </summary>
internal sealed class A2ARequestTarget : IFuzzTarget
{
    public string Name => "door-a2a-request";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        """{"jsonrpc":"2.0","id":"1","method":"SendMessage","params":{"message":{"messageId":"m1","role":"ROLE_USER","parts":[{"text":"Make a title."}],"metadata":{"powersharp":{"workspaceId":"w_1"}}},"configuration":{"acceptedOutputModes":["text/plain"],"historyLength":3,"returnImmediately":true}}}""",
        """{"message":{"messageId":"m2","role":"ROLE_USER","taskId":"task-1","contextId":"ctx-1","parts":[{"data":{"interactionId":"int-1","status":"resolved","payload":{"approved":true}},"mediaType":"application/vnd.powersharp.interaction-response+json"}]}}""",
        """{"message":{"messageId":"m3","role":"ROLE_USER","referenceTaskIds":["task-0"],"extensions":["https://a2ui.org/"],"parts":[{"raw":"QQ==","mediaType":"image/png","filename":"a.png"},{"url":"https://example.com/a.pptx"}]}}""",
        """{"jsonrpc":"2.0","id":2,"method":"GetTask","params":{"id":"task-1","historyLength":0}}""",
        """{"jsonrpc":"2.0","id":3,"method":"ListTasks","params":{"contextId":"ctx-1","status":"TASK_STATE_COMPLETED","pageSize":10,"pageToken":"QQ","statusTimestampAfter":"2026-12-24T08:00:00Z","includeArtifacts":true}}""",
        """{"jsonrpc":"2.0","id":4,"method":"CancelTask","params":{"id":"task-1","tenant":"other"}}""",
        "?contextId=ctx-1&status=TASK_STATE_WORKING&pageSize=5&historyLength=2&includeArtifacts=true&statusTimestampAfter=2026-12-24T08%3A00%3A00Z",
        "?pageSize=-1&pageSize=2&tenant=x");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "\"jsonrpc\":\"2.0\"", "\"id\":", "\"method\":", "\"params\":", "\"SendMessage\"", "\"GetTask\"", "\"ListTasks\"", "\"CancelTask\"", "\"message\":", "\"messageId\":", "\"role\":", "\"ROLE_USER\"",
        "\"ROLE_AGENT\"", "\"parts\":", "\"text\":", "\"data\":", "\"raw\":", "\"url\":", "\"mediaType\":", "\"filename\":", "\"metadata\":", "\"powersharp\":", "\"workspaceId\":", "\"contextId\":", "\"taskId\":",
        "\"tenant\":", "\"configuration\":", "\"historyLength\":", "\"taskPushNotificationConfig\":", "\"pageSize\":", "\"interactionId\":", "\"status\":", "\"payload\":", "\"application/vnd.powersharp.interaction-response+json\"",
        "&pageSize=", "&status=", "%00", "%ff", "null", "true", "{}", "[]", "1e400", "\\ud800",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        return input.Length > 0 && input[0] == (byte)'?' ? RunQuery(input) : DoorInput.Run(input, static root => Guard(() => ReadBody(root)));
    }

    private static FuzzRunResult RunQuery(ReadOnlySpan<byte> input)
    {
        string text = Encoding.UTF8.GetString(input);
        long before = GC.GetAllocatedBytesForCurrentThread();

        // The server reads the query before the door does and refuses one with too many members; that is no matter of the door.
        IQueryCollection query;
        try
        {
            query = new QueryCollection(QueryHelpers.ParseQuery(text));
        }
        catch (InvalidDataException)
        {
            return DoorInput.Refuse("query");
        }

        FuzzRunResult result = Guard(() =>
        {
            ListTasksRequest list = RequestReader.ReadList(query);
            CheckList(list);
            TaskRequest task = RequestReader.ReadTask("task-1", query);
            DoorInput.Require(task.HistoryLength is null or >= 0, "A task was asked for with a negative history.");
            return new FuzzRunResult(1, "read list", list.ToString());
        });
        DoorInput.CheckAllocation(text.Length, GC.GetAllocatedBytesForCurrentThread() - before);
        return result;
    }

    private static FuzzRunResult ReadBody(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("jsonrpc", out _))
        {
            return Send(root);
        }

        JsonElement parameters = root.TryGetProperty("params", out JsonElement given) ? given : JsonElement.Parse("{}");
        string? method = root.TryGetProperty("method", out JsonElement name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null;
        switch (method)
        {
            case "GetTask" or "CancelTask":
                TaskRequest task = RequestReader.ReadTask(parameters);
                DoorInput.Require(task.Id.Length is > 0 and <= 128 && task.HistoryLength is null or >= 0, "A request for a task was read with a wrong ID or history.");
                return new FuzzRunResult(1, "read task", task.ToString());
            case "ListTasks":
                ListTasksRequest list = RequestReader.ReadList(parameters);
                CheckList(list);
                return new FuzzRunResult(1, "read list", list.ToString());
            default:
                return Send(parameters);
        }
    }

    private static FuzzRunResult Send(JsonElement root)
    {
        SendMessageRequest request = RequestReader.ReadSend(root);
        InputMessage message = request.Message;
        DoorInput.Require(message.MessageId.Length > 0 && message.Parts.Count > 0, "A message was read without an ID or parts.");
        DoorInput.Require(request.HistoryLength is null or >= 0, "A message was read with a negative history.");
        foreach (InputPart part in message.Parts.Where(static part => part.Kind == PartKind.Data && part.MediaType == InteractionParts.ResponseType))
        {
            _ = RequestReader.ReadResponse(part);
        }

        string outcome = "read message" + (message.TaskId is null ? string.Empty : " task") + (message.ContextId is null ? string.Empty : " context") + (message.WorkspaceId is null ? string.Empty : " workspace")
            + (message.Parts.Any(static part => part.Kind == PartKind.Data) ? " data" : string.Empty);
        return new FuzzRunResult(message.Parts.Count, outcome, message.MessageId + " " + message.ContextId + " " + message.TaskId + " " + message.WorkspaceId);
    }

    private static void CheckList(ListTasksRequest list)
    {
        DoorInput.Require(list.PageSize is > 0 and <= ListTasksRequest.MaxPageSize && list.HistoryLength is null or >= 0, "A list was asked for with a wrong page size or history.");
    }

    private static FuzzRunResult Guard(Func<FuzzRunResult> read)
    {
        try
        {
            return read();
        }
        catch (A2AException exception)
        {
            return DoorInput.Refuse(exception.Error.RpcCode.ToString(CultureInfo.InvariantCulture));
        }
    }
}
