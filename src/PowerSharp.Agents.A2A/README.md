# PowerSharp.Agents.A2A

The A2A 1.0 door of the PowerSharp agent host: other agents can give it work on a deck, follow the task, answer its questions and get the exported files. It needs the ASP.NET Core shared framework and no other package.

> **Status: pre-release.** The API can still change. It follows chapter 41 (agent host and web app) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Agents.A2A
```

## Usage

<!-- snippet-context
using Microsoft.AspNetCore.Builder;
using PowerSharp.Agents;
using PowerSharp.Agents.A2A;
static WebApplication app = null!;
static AgentHost host = null!;
-->

```csharp
app.MapPowerSharpA2A("/a2a", host, new A2AOptions
{
    ArtifactUrl = (request, workspace, artifact) => new Uri($"https://decks.example.com/files/{workspace}/{artifact}"),
}).RequireAuthorization();
```

`host` is an `AgentHost`. The JSON-RPC binding is at the path itself, the HTTP+JSON binding below it, and the Agent Card at `/.well-known/agent-card.json`.

- **Who asks.** The endpoints answer 401 unless the application has authenticated the user. The principal is the name-identifier claim, or what your `A2AOptions.PrincipalAccessor` says. The card is for everybody, and `A2AOptions.SecuritySchemes` says in it how clients sign in. Policies of the application go on the builder that `MapPowerSharpA2A` returns.
- **Which deck.** A context is a conversation about one deck, and a task is one run of the agent. A message without a context begins with a new, empty deck, or with the workspace in its metadata: `{"powersharp":{"workspaceId":"w_…"}}`.
- **Questions.** A task that waits for a person has a data part with the question. Only a data part with its ID answers it; a text never approves anything.
- **Files.** `raw` parts are uploads. `url` parts are refused unless you give an `IA2AUrlPartResolver`; the package itself opens no address. Exported files are artifacts: small ones in the answer, others at the address that `ArtifactUrl` makes, which has to ask who the client is.
- **Leaving.** A task goes on when its client has gone. `A2AOptions.Admission` limits how many do. The host remembers tasks while it runs; a restart forgets them, but neither the conversations nor the decks.

There are no push notifications, no extended card, no tenants and no gRPC. The media types of questions and answers are described in `docs/guides/agent-protocols.md` of the repository.

A client that activates the extension `https://a2ui.org/a2a-extension/a2ui/v1.0` and sends `a2uiRendererCapabilities` for version 1.0 with the basic catalog gets each question also as an A2UI surface, and can answer with the action of its renderer.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
