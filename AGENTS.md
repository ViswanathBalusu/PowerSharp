# AGENTS.md — start here

PowerSharp is an AI-first, MIT-licensed .NET 10 library for creating, reading, editing, converting and rendering presentations (PPTX, PPT, ODP; PDF, XPS, SVG, images, HTML, Markdown). It depends only on .NET and Microsoft-published .NET packages, with an optional Rust rendering core. On top of the library sit an agent host with AG-UI, A2A and MCP doors, an agent server and a Svelte web app in which a person builds decks with an agent ([spec 41](docs/spec/41-agent-host-web-app.md), [ADR-0010](docs/spec/adr/0010-agent-host-and-web-app.md)).

**Current state (2026-12-11):** M0 foundations in progress; the build baseline and the spec tool exist, the library does not yet. Your job is to implement the backlog, task by task.

| What | Size |
|---|---|
| Spec | 42 chapters (00–41), 8,857 requirement rows, 10 ADRs |
| Backlog | 42 epics, 915 stories, 4,779 tasks (about 7,000 task-days by estimate) |
| Coverage | All 1,193 inventoried Aspose.Slides public types mapped to PowerSharp equivalents or explicitly out of scope |
| Decisions | 150 entries in `docs/decisions.md`; pending ones state the default the spec assumes |

When the docs were handed over, every requirement row, every backlog field and dependency, and the coverage check passed the rules of [docs/backlog/README.md](docs/backlog/README.md) and [docs/spec/README.md](docs/spec/README.md). There were no cycles, readiness deadlocks or milestone inversions, so keep it that way.

## Rules that are never negotiable

1. **Clean room.** Never open, decompile, run or copy anything in `Aspose.Slides/`, and never read Aspose documentation. Work from `docs/spec` and the public standards it cites. Read [ADR-0006](docs/spec/adr/0006-clean-room-process.md).
2. **Do not commit `Aspose.Slides/`.** Your first task (T00.01.01) creates `.gitignore` before anything is committed. Check `git status` before your first commit.
3. **Dependencies:** the .NET 10 shared framework plus the allow-list in [spec 02 §2](docs/spec/02-platform-build-packaging.md#2-dependency-policy). Nothing else without an approved ADR. npm packages exist only under `apps/web`, under the policy of spec 02 §2.4.
4. **AI-first:** a feature is done only when its operations, `DeckView` fields and lint rules exist ([spec 38](docs/spec/38-ai-agent-interface.md), AP9 in [spec 01](docs/spec/01-architecture.md)).
5. **Latest standards:** the newest edition is normative ([ADR-0008](docs/spec/adr/0008-latest-standards-policy.md)).
6. **NativeAOT and trimming safe, deterministic output, culture-invariant, no network or process launching in library code** ([spec 00 §6](docs/spec/00-overview.md#6-constraints)).
7. **MIT license** for everything you write ([ADR-0009](docs/spec/adr/0009-mit-license.md)).

## Where things are

| Path | What |
|---|---|
| [docs/spec/README.md](docs/spec/README.md) | Spec index (chapters 00–41), requirement ID rules, chapter template |
| [docs/spec/adr/](docs/spec/adr/README.md) | Architecture decision records |
| [docs/backlog/README.md](docs/backlog/README.md) | Backlog format, how to pick work, Definition of Ready/Done |
| [docs/backlog/epics.md](docs/backlog/epics.md) | Epic index with milestones and dependencies |
| [docs/backlog/STATUS.md](docs/backlog/STATUS.md) | Generated progress report and the next ready tasks |
| [docs/decisions.md](docs/decisions.md) | Owner decisions. A pending decision does not block work: implement the default it states and keep the code easy to switch. Chapter open questions end with "Tracked as D-NNN" |
| [docs/research/aspose-slides-inspection/](docs/research/aspose-slides-inspection/README.md) | Feature inventory used only for coverage checks |

Epic `ENN` implements spec chapter `NN`. Every task cites requirement IDs (`FR-TXT-042` etc.) defined in the chapter tables.

## Where to start

Done so far (M0): the repository, `.gitignore` and templates (S00.01), the standards index (T00.04.01), the spec tool `powersharp-spec` (T00.03.01) and the SDK/MSBuild baseline (S02.01). Builds use the .NET 11 SDK and target `net10.0` (D-112).

Always take the next task from the tool, not from this file:

```bash
dotnet run --project tools/PowerSharp.SpecTool -c Release -- backlog ready --top 10
```

The next M0 steps it leads to are the engineering tool and policy tests (T02.01.06, T02.01.07), then the solution and project skeleton (T01.01.01 onward), the dependency allow-list audit (S02.02), the coverage gate (T00.03.03) and the citation check (T00.04.02).

## Working loop

1. Pick the first ready task (milestone, then priority, then ID). Mark it `in-progress (<you>, <date>)` and commit that alone.
2. Read its story, the cited requirements and the chapter sections they live in.
3. Implement with tests until the [Definition of Done](docs/backlog/README.md#definition-of-done-task) holds.
4. Mark it `done`, run `powersharp-spec backlog validate` and `backlog status`, commit with subject `TNN.MM.KK: <title>`.
5. If the spec is wrong or silent, fix the chapter in the same change (with the reason) or add an open question and a decision entry; never guess silently.
6. When you add work, keep the backlog rules: depend on the precise story or task you need (not a whole epic), never wait on work scheduled for a later milestone, and put work that lands later than its story into its own story.

## Commands

```bash
dotnet build PowerSharp.slnx -c Release
```

```bash
dotnet test PowerSharp.slnx
```

```bash
dotnet run --project tools/PowerSharp.SpecTool -c Release -- backlog ready --top 10
```

`dotnet tool run powersharp-spec` also works after `dotnet pack tools/PowerSharp.SpecTool -c Release -o artifacts/tools -p:Version=0.1.0` and `dotnet tool restore --configfile tools/PowerSharp.SpecTool/tool-restore.nuget.config` (delete `~/.nuget/packages/powersharp.spectool` after changing the tool).
