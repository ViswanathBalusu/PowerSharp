# Chat recording format

A recording is a JSON file that holds a conversation with a model, one entry per request that the code under test sends. `RecordingReader` (T39.16.04, TR-AIS-005) loads it into a `ChatScript`, which a `ScriptedChatClient` replays; so a test or an evaluation run can use answers that a real model gave without calling a model (TR-AIS-001, TR-AIS-004). Loading reads the file and nothing else.

The reader accepts JSON with comments and trailing commas, rejects unknown properties and reports every problem as a `FormatException` that names the file and the place in the document (`turns[1].response.messages[0].contents[2].type`).

## Document

```json
{
  "format": "powersharp.chat-recording",
  "version": 1,
  "name": "add-title-slide",
  "description": "The agent adds a slide and confirms it.",
  "model": { "provider": "local", "id": "small-model-7b", "recordedAt": "2026-12-01T10:00:00Z" },
  "turns": [ ]
}
```

| Property | Required | Meaning |
|---|---|---|
| `format` | yes | Always `"powersharp.chat-recording"`. |
| `version` | yes | `1`. A reader rejects other versions; a change that old files cannot satisfy raises it. |
| `name`, `description` | no | Free text for people and reports. |
| `model` | no | Where the responses came from: `provider` (for example `hosted` or `local`), `id`, `recordedAt` (text, kept as it is). `ChatRecording.CreateClient()` reports `id` as the default model ID. |
| `turns` | yes | At least one turn. The N-th request that arrives is served by the N-th turn. |

## Turn

```json
{
  "name": "plan the deck",
  "request": { "streaming": false, "lastMessage": { "role": "user", "text": "Add a title slide" }, "toolsInclude": ["add_slide"] },
  "response": { "messages": [ { "contents": [ { "type": "functionCall", "callId": "call_1", "name": "add_slide", "arguments": { "title": "Intro" } } ] } ] }
}
```

| Property | Meaning |
|---|---|
| `name` | Shown in failure messages next to the turn number. |
| `request` | Optional assertions on the request. Every property that is present is checked; absent ones are not. |
| `response` | What the model answered. |
| `failure` | A failure instead of an answer (or after some chunks of it). |

A turn has `response` or `failure`. Both are allowed only for a failure with `afterChunks`.

### request

| Property | Type | Asserts |
|---|---|---|
| `streaming` | bool | The call was `GetStreamingResponseAsync` (`true`) or `GetResponseAsync` (`false`). |
| `messageCount` | int | The request has exactly this many messages. |
| `roles` | string[] | The roles of the messages, in order (`system`, `user`, `assistant`, `tool`). |
| `lastMessage` | `{ role, text }` | The last message has this role and exactly this text. |
| `lastMessageContains` | string | The text of the last message contains this text. |
| `tools` | string[] | The request offers exactly these tools, in any order. |
| `toolsInclude` | string[] | The request offers at least these tools. |
| `noTools` | bool | `true`: the request offers no tools. |
| `responseFormat` | string | `none`, `text`, `json` or `jsonSchema`. |
| `schemaName` | string | With `jsonSchema`: the schema name. |
| `modelId` | string | The options name this model. |

### response

Give `text`, `messages` or `chunks`; `text` and `messages` exclude each other.

| Property | Meaning |
|---|---|
| `text` | Shorthand for one assistant message of this text. |
| `messages` | The response messages (below). |
| `chunks` | Text pieces that a streaming request receives one by one. Without `text` and `messages`, a non-streaming request gets their concatenation. With them, a streaming request still gets the chunks. |
| `finishReason` | `stop`, `length`, `tool_calls`, `content_filter` or any other text. Default: `tool_calls` when a message holds a function call, otherwise `stop`. |
| `usage` | `inputTokens`, `outputTokens`, `totalTokens` (integers). |

A **message** has an optional `role` (default `assistant`) and either `text` or `contents`. A **content** has a `type`:

| `type` | Properties |
|---|---|
| `text` | `text` |
| `functionCall` | `callId`, `name`, `arguments` (a JSON object; the values arrive as `JsonElement`, as they do from a provider) |

### failure

| Property | Meaning |
|---|---|
| `kind` | `throw`: the call throws an `InvalidOperationException` with `message`. `cancel`: it throws an `OperationCanceledException` that carries the caller's token. |
| `message` | The exception message of `throw`; default `The recorded model call failed.` |
| `afterChunks` | Only with `throw` and a `response`: a streaming request receives this many chunks of the response and then the exception; a non-streaming request fails at once. |

## Example

```json
{
  "format": "powersharp.chat-recording",
  "version": 1,
  "name": "add-slide-and-confirm",
  "model": { "provider": "hosted", "id": "model-a" },
  "turns": [
    {
      "request": { "roles": ["system", "user"], "lastMessageContains": "title slide", "toolsInclude": ["add_slide"] },
      "response": {
        "messages": [
          { "contents": [ { "type": "functionCall", "callId": "call_1", "name": "add_slide", "arguments": { "title": "Intro" } } ] }
        ],
        "usage": { "inputTokens": 120, "outputTokens": 18 }
      }
    },
    {
      "request": { "lastMessage": { "role": "tool", "text": "" } },
      "response": { "text": "I added the title slide.", "chunks": ["I added ", "the title ", "slide."] }
    },
    {
      "failure": { "kind": "throw", "message": "429 rate limited" }
    }
  ]
}
```

(In the second turn the `tool` message holds a function result, whose `Text` is empty; assert on results with a `FunctionCallScript` when the content matters.)

## Rules for recordings in the repository

- A recording holds no secrets, personal data or content that the repository cannot redistribute; recordings of the offline evaluation set (TR-AIS-004) also carry the license of their inputs in the dataset manifest.
- Record with the temperature and seed that the dataset states, and keep `model` accurate: it is what a report shows.
- A test project may load recordings and use the scripted clients. It must not reference an SDK or client for a hosted or local model service: `tests/PowerSharp.Architecture.Tests/NoLiveModelTests.cs` fails the build when one does (TR-AIS-001).
