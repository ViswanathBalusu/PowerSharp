# Agent protocols

The agent of an `AgentHost` can be reached through two protocols. A front end for people speaks [AG-UI](https://docs.ag-ui.com) (`PowerSharp.Agents.AgUi`), and another agent speaks [A2A 1.0](https://a2a-protocol.org) (`PowerSharp.Agents.A2A`). Both lead to the same host: the same decks, the same conversations and the same rules for what a person has to approve. This page is about A2A; the [README of the AG-UI package](../../src/PowerSharp.Agents.AgUi/README.md) has the short version of the other one. The last section is about a third way in, for clients of the Model Context Protocol, which bring their own agent.

<!-- snippet-context
using Microsoft.AspNetCore.Builder;
using PowerSharp.Agents;
using PowerSharp.Agents.A2A;
static WebApplication app = null!;
static AgentHost host = null!;
-->

## Map the A2A door

```csharp
app.MapPowerSharpA2A("/a2a", host, new A2AOptions
{
    ArtifactUrl = (request, workspace, artifact) => new Uri($"https://decks.example.com/files/{workspace}/{artifact}"),
    PublicUrl = new Uri("https://decks.example.com/a2a"),
}).RequireAuthorization();
```

This adds the JSON-RPC binding at `/a2a`, the HTTP+JSON binding below it (`/a2a/message:send`, `/a2a/tasks/{id}` and so on), and the Agent Card at `/.well-known/agent-card.json`. The card is for everybody. Every other request needs a user that the application has authenticated, and `A2AOptions.SecuritySchemes` says in the card how clients sign in.

Every request names the version: the header `A2A-Version` with the value `1.0`. The agent offers no push notifications, no extended card, no tenants and no gRPC.

In the agent server the door is off. The setting `Doors:A2A` with the value `true` turns it on, under `/a2a` and with the tokens of the server.

## What the words mean here

| A2A | PowerSharp |
|---|---|
| Context | A conversation (thread) about one deck |
| Task | One run of the agent, which begins with one message |
| Artifact | A file that the run has exported |
| `INPUT_REQUIRED` | The agent waits for an answer of a person |
| `REJECTED` | The request was not begun: another run goes on in the deck, or a limit is reached |

- **Which deck.** A message without a `contextId` begins a conversation about a new, empty deck. To begin one about a deck that is there, name its workspace in the metadata of the message: `{"powersharp":{"workspaceId":"w_…"}}`. The metadata of each task has the same member. A message with a `contextId` goes on in its conversation. IDs come from the host; one that it does not know is an error.
- **Time.** A task goes on when its client has gone. While it works, a client has to follow it by a stream or wait for the answer to its message: after 10 minutes without either (`AgentHostLimits.SubscriberTimeout`) the task is cancelled. Asking with `GetTask` does not count.
- **Sign-in.** An application whose tokens end says so in `A2AOptions.WorkUntil`, as the agent server does. A task that still works when the token ends that began it, or that answered its last question, fails with `PSA4108`, and its status says why. `SubscribeToTask` with a later token lets it work until that one ends. While a task waits for an answer, the end of a token does nothing to it. `AgUiOptions.WorkUntil` does the same for AG-UI, where the last event of the stream is a `RUN_ERROR`.
- **Memory.** The host remembers the newest tasks (1,000 for each principal) while it runs. After a restart the tasks are gone; the conversations and the decks are not, and a message with the `contextId` goes on.
- **Privacy.** A task, context, workspace or artifact of somebody else is answered in the same way as one that does not exist.
- **Limits.** `A2AOptions.Admission` counts the runs and the streams of a principal, because a run goes on without an open request.

## Parts of a message

| Part | What happens |
|---|---|
| `text` | All texts together are what the person says |
| `raw` | A file for the agent. What it is comes from its content, whatever `mediaType` and `filename` say |
| `url` | Refused. The application can give an `IA2AUrlPartResolver`, which decides which addresses it opens; PowerSharp opens none itself |
| `data` | Only an answer to a question, as below, or the action of an A2UI surface |

An artifact has one part. In the answer to a message it is a `raw` part when the file is smaller than `A2AOptions.MaxInlineArtifactBytes` (1 MiB) and `acceptedOutputModes` is empty or has its type. Otherwise, and in the answers to all other requests, it is a `url` part with the address that `A2AOptions.ArtifactUrl` makes. That address needs the same sign-in as the door.

## A stream

A stream begins with the task and ends when the task has ended or waits for an answer. The text that the agent is writing comes in status updates with the state `TASK_STATE_WORKING`, at most 4 a second. Each has the whole message up to then under the same `messageId`, so a client replaces what it shows. The last status has the final message.

A stream that ends without such a state was lost, for example because the client read too slowly. `SubscribeToTask` goes on with it.

## Questions of the agent

A task that waits has the state `TASK_STATE_INPUT_REQUIRED`. The message of its status has a text part for people and one data part for each question.

### application/vnd.powersharp.interaction+json

```text
{"data":{"id":"i_…","kind":"approval","title":"Delete 1 slide?","responseSchema":{…},"expiresAt":"…","payload":{…}},
 "mediaType":"application/vnd.powersharp.interaction+json"}
```

The `kind` says what is asked, `payload` has what a person needs to decide, and `responseSchema` is the schema of the answer to this one question. The schema `interaction`:

```json
{
  "type": "object",
  "properties": {
    "id": {"type": "string"},
    "kind": {"enum": ["approval", "outlineReview", "input", "choice"]},
    "title": {"type": "string"},
    "message": {"type": ["string", "null"]},
    "responseSchema": true,
    "expiresAt": {"type": "string", "format": "date-time"},
    "payload": {
      "type": "object",
      "required": ["type"],
      "anyOf": [
        {
          "properties": {
            "type": {"const": "approval"},
            "tool": {"type": "string"},
            "summary": {"type": "string"},
            "slides": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "slide": {
                    "type": "string",
                    "description": "The ref of an element, such as slide:256/shape:2."
                  },
                  "change": {
                    "enum": [
                      "created",
                      "changed",
                      "deleted"
                    ]
                  },
                  "index": {"type": ["integer", "null"]},
                  "created": {"type": "integer"},
                  "changed": {"type": "integer"},
                  "deleted": {"type": "integer"}
                },
                "required": ["slide", "change", "created", "changed", "deleted"]
              }
            },
            "deckVersion": {"type": "integer"},
            "digest": {"type": "string"},
            "moreSlides": {"type": "integer"},
            "explanation": {"type": ["string", "null"]},
            "arguments": true,
            "previews": {
              "type": ["array", "null"],
              "items": {
                "type": "object",
                "properties": {
                  "slide": {
                    "type": "string",
                    "description": "The ref of an element, such as slide:256/shape:2."
                  },
                  "before": {"type": ["integer", "null"]},
                  "after": {"type": ["integer", "null"]}
                },
                "required": ["slide"]
              }
            },
            "moreSlidesWithoutPreview": {"type": "integer"}
          },
          "required": ["tool", "summary", "slides", "deckVersion", "digest"]
        },
        {
          "properties": {
            "type": {"const": "outlineReview"},
            "outline": true,
            "replacedSlides": {"type": "integer"},
            "deckVersion": {"type": "integer"},
            "digest": {"type": "string"},
            "explanation": {"type": ["string", "null"]}
          },
          "required": ["outline", "replacedSlides", "deckVersion", "digest"]
        },
        {
          "properties": {
            "type": {"const": "input"},
            "fields": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "name": {"type": "string"},
                  "label": {"type": "string"},
                  "type": {
                    "enum": [
                      "string",
                      "number",
                      "integer",
                      "boolean",
                      "enum"
                    ]
                  },
                  "required": {"type": "boolean"},
                  "values": {
                    "type": ["array", "null"],
                    "items": {"type": "string"}
                  },
                  "format": {"type": ["string", "null"]}
                },
                "required": ["name", "label", "type", "required"]
              }
            }
          },
          "required": ["fields"]
        },
        {
          "properties": {
            "type": {"const": "choice"},
            "options": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "id": {"type": "string"},
                  "label": {"type": "string"}
                },
                "required": ["id", "label"]
              }
            }
          },
          "required": ["options"]
        }
      ]
    },
    "toolCallId": {"type": ["string", "null"]}
  },
  "required": ["id", "kind", "title", "responseSchema", "expiresAt", "payload"]
}
```

### application/vnd.powersharp.interaction-response+json

The answer is a message with the `taskId` of the task and a data part for each question. `status` is `resolved` with the answer as `payload`, or `cancelled` when the person does not want to answer.

```text
{"message":{"messageId":"…","role":"ROLE_USER","taskId":"r_…","parts":[
  {"data":{"interactionId":"i_…","status":"resolved","payload":{"approved":true}},
   "mediaType":"application/vnd.powersharp.interaction-response+json"}]}}
```

The schema `interaction-response`:

```json
{
  "type": "object",
  "properties": {
    "interactionId": {"type": "string", "description": "The id of the question."},
    "status": {"enum": ["resolved", "cancelled"]},
    "payload": {"description": "The answer, which the responseSchema of the question describes. Only with the status resolved."}
  },
  "required": ["interactionId", "status"]
}
```

What the `payload` is depends on the kind of the question. For `approval`, the schema `approval-response`:

```json
{
  "type": "object",
  "properties": {"approved": {"type": "boolean"}, "comment": {"type": "string", "maxLength": 2000}},
  "required": ["approved"],
  "additionalProperties": false
}
```

For `outlineReview`, the schema `outline-review-response`. The person can approve an outline that is changed, in `editedArgs`. Its form is long and shown here as an object; `responseSchema` has all of it:

```json
{
  "type": "object",
  "properties": {
    "approved": {"type": "boolean"},
    "comment": {"type": "string", "maxLength": 2000},
    "editedArgs": {
      "type": "object",
      "properties": {"outline": {"type": "object"}},
      "required": ["outline"],
      "additionalProperties": false
    }
  },
  "required": ["approved"],
  "additionalProperties": false
}
```

For `choice`, the schema `choice-response`:

```json
{
  "type": "object",
  "properties": {"choice": {"type": "string", "description": "The ID of an option."}},
  "required": ["choice"],
  "additionalProperties": false
}
```

For `input`, the schema `input-response`:

```json
{
  "type": "object",
  "description": "A member for each field, by its name.",
  "additionalProperties": {"type": ["string", "number", "integer", "boolean"]}
}
```

`AgentHostSchemas.GetAll()` gives the same schemas to a program.

### A2UI surfaces

A client that can render [A2UI 1.0](https://a2ui.org) gets each question also as a ready form. It has to ask for that with every message: with the header `A2A-Extensions: https://a2ui.org/a2a-extension/a2ui/v1.0`, and with the catalog that it can show in the metadata of the message.

```json
{ "a2uiRendererCapabilities": { "1.0": { "supportedCatalogIds": ["https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json"] } } }
```

The status then has one more data part with the media type `application/a2ui+json`, whose `data` is a list of A2UI messages. The part of PowerSharp for the same question stays, so a client can always fall back to it. To answer, send what the renderer raised in a data part of the same media type, as a list with one message. The rules for an answer are the same, and so is what a person can decide.

### What does not count as an answer

- **A text approves nothing**, whatever it says. It is only the answer to an `input` question with exactly one field, when that field is a string. For any other question the task keeps waiting, and its status says so.
- A text beside a data part with an answer is not used.
- An answer that does not fit its schema leaves the question open, and the message of the status begins with the reason.
- An answer to a question of another task is an error, and so is a second answer to a task that has ended.
- After `AgentHostLimits.InteractionTimeout` the task is cancelled.

An agent that passes a question on should show it to a person. Whoever has the token can approve, so do not let a model do it on its own.

## Errors

Errors have the codes of A2A 1.0 in both bindings: a JSON-RPC error, or a `google.rpc` status in the HTTP+JSON binding. The metadata of `ErrorInfo` has the PowerSharp code in `code` and what to do in `hint`, when there is one. A run that fails is no error of the request: its task has the state `TASK_STATE_FAILED`, and the metadata of the message has the code in `powersharp.code`.

## The MCP door of the agent server

An MCP client has its own model, so this door does not start the agent. It gives the client the tools of PowerSharp for the workspaces of the person whose token it has. The door is off; the setting `Doors:Mcp` with the value `true` turns it on, under `/mcp`, with Streamable HTTP and the tokens of the server.

- **Decks.** Each workspace is an open deck. The tools that open, create, save, close or export a deck do not exist here, because they take file paths of the server: use the endpoints for workspaces and artifacts.
- **Changes.** They are in the same history as those of the person and of the agent, and show up in the web app at once. `undo` takes back only the newest changes that came through this door.
- **Approval.** The same policy as for the agent decides what a person has to approve. A client that can show forms is asked; for any other client such a change is refused.
- **Rights.** With OpenID Connect the scopes of the token count for each tool: reading, writing and exporting.
