# PowerSharp.Agents.AgUi

The AG-UI 1.0 door of the PowerSharp agent host: any AG-UI client can work on a deck with the agent, see the shared state, and answer its questions. It needs the ASP.NET Core shared framework and no other package.

> **Status: pre-release.** The API can still change. It follows chapter 41 (agent host and web app) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Agents.AgUi
```

## Usage

<!-- snippet-context
using Microsoft.AspNetCore.Builder;
using PowerSharp.Agents;
using PowerSharp.Agents.AgUi;
static WebApplication app = null!;
static AgentHost host = null!;
-->

```csharp
app.MapPowerSharpAgUi("/agent", host).RequireAuthorization();
```

`host` is an `AgentHost`. A client sends a `RunAgentInput` by POST and gets one segment of a run as `text/event-stream`: up to the end of the run, or up to the next question to the person, which is an AG-UI interrupt. The next request answers it with `resume`.

- **Who asks.** The endpoint answers 401 unless the application has authenticated the user. The principal is the name-identifier claim, or what your `AgUiOptions.PrincipalAccessor` says. Authorization, rate limiting and CORS are policies of the application; `MapPowerSharpAgUi` returns the convention builder for them.
- **Which deck.** `threadId` names a conversation of the principal. A new one belongs to the workspace in `forwardedProps.powersharp.workspaceId`, or to a new, empty one.
- **History and state.** Both live on the server. From `messages` only new messages of the person count, and how much of the thread the client still has: when it sends less, the conversation goes back to that message. From `state` only the member `client` counts, which says what the person looks at.
- **Files.** A part of a message with the source `{"type":"file","provider":"powersharp","value":"<upload ID>"}` attaches an uploaded file. Other sources are skipped.
- **What it can do.** GET at the route with `/capabilities` after it answers with the protocol version, the kinds of questions, the names of the tools, the limits and the optional features that are on. Your policies hold for it as well.
- **Tools of the client.** With `AgentHostOptions.AllowClientTools` the model can call the `tools` of a request, which the client executes. The segment then ends with the outcome `success` and `pendingToolCallIds`, and the results come as `tool` messages of the next request, one for each call. They are ignored when the option is off, which is the default, and so are results for any other call.
- **Reasoning.** What the model writes about its own reasoning is not sent. With `AgentHostOptions.Reasoning = ReasoningPolicy.Forwarded` it comes as the reasoning events of AG-UI. The thread never keeps it.
- **Leaving.** A client that closes the stream cancels its run. What the run changed before stays, and can be undone.

A client that sends `forwardedProps.powersharp.a2ui` with the ID of the basic catalog of A2UI 1.0 gets each question and report also as an `ACTIVITY_SNAPSHOT` of the type `powersharp:a2ui`: `surfaceId`, `interactionId` (or null), `text` and the A2UI `messages`. When the renderer raises `powersharp.resolve`, resume with `context.interactionId` and `context.response`.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
