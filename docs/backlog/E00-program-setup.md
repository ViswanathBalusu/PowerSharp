# E00 — Program setup and governance

- Status: todo
- Milestones: M0, M7
- Priority: P0
- Spec: [00-overview.md](../spec/00-overview.md)
- Depends on: none
- Goal: The repository is safe to commit to, agents know the rules, owner decisions have a home, and spec/backlog validation runs automatically.

## Scope

Repository hygiene, contribution templates, the decision log, standards index, and the governance steps that must happen before release. Build and CI mechanics are E02; test infrastructure is E36.

## Exit criteria

1. `.gitignore`, PR template and issue templates committed; `Aspose.Slides/` is ignored.
2. `docs/decisions.md` exists with every open owner decision listed.
3. `SpecTool spec validate` and `backlog validate` run in CI (wired in E02's `ci` workflow).
4. Standards index lists every normative reference cited by chapters 00–41.

## Stories

### S00.01 — Repository hygiene and contribution templates

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: none
- Spec: FR-GEN-001, FR-GEN-002, FR-GEN-007
- Story: As the project owner, I want a repository that cannot accidentally include proprietary binaries and that prompts contributors for task links and clean-room attestation, so that provenance stays clean from the first commit.
- Acceptance criteria:
  1. `git status` on a fresh clone with `Aspose.Slides/` present shows the folder as ignored.
  2. Opening a PR shows the template with the attestation checkbox and task/requirement fields.
  3. `AGENTS.md` describes rules, commands and the first ready tasks.

#### T00.01.01 — Initialize git repository and .gitignore

- Status: done
- Estimate: XS
- Depends on: none
- Spec: FR-GEN-001
- Files: .gitignore, .gitattributes
- Done when: The repository is initialized on branch `main`; `.gitignore` covers `Aspose.Slides/`, `bin/`, `obj/`, `artifacts/`, `TestResults/`, `*.user`, `.vs/`, `.idea/`, `native/target/`, `corpus/.cache/`, `docs/standards/cache/`; `.gitattributes` sets `* text=auto eol=lf` with binary overrides for `*.pptx *.ppt *.odp *.png *.jpg *.emf *.wmf *.pdf *.ttf *.otf`.
- Tests: Manual check recorded in the PR: `git check-ignore Aspose.Slides/net6.0/default/Aspose.Slides.dll` prints the path.

#### T00.01.02 — Pull-request and issue templates

- Status: done
- Estimate: XS
- Depends on: T00.01.01
- Spec: FR-GEN-002
- Files: .github/pull_request_template.md, .github/ISSUE_TEMPLATE/bug.yml, .github/ISSUE_TEMPLATE/feature.yml, .github/ISSUE_TEMPLATE/spec-gap.yml
- Done when: The PR template asks for backlog task IDs, cited requirement IDs, test evidence and the clean-room attestation text from ADR-0006; issue forms exist for bugs (with corpus file and format), features (with requirement ID) and spec gaps.
- Tests: Manual: create a draft PR and confirm the template renders.

#### T00.01.03 — README and AGENTS.md upkeep rules

- Status: done
- Estimate: XS
- Depends on: T00.01.01
- Spec: FR-GEN-007
- Files: README.md, AGENTS.md
- Done when: README states the product in three sentences, links spec, backlog and build instructions; AGENTS.md (created by the spec author) is reviewed and its "where to start" list matches `backlog ready` output.
- Tests: Manual review; the "where to start" list in AGENTS.md matches the "Next ready tasks" section of docs/backlog/STATUS.md.

### S00.02 — Owner decision log and legal gates

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S00.01
- Spec: FR-GEN-003, FR-GEN-006
- Story: As the project owner, I want every pending decision in one place with its options, so that agents do not guess and blocked work is visible.
- Acceptance criteria:
  1. `docs/decisions.md` lists each open question from chapters 00–03 and ADR-0004 with options, default, and who decides.
  2. Tasks blocked on a decision reference the decision ID.

#### T00.02.01 — Create the decision log

- Status: done (targets approved by the owner, 2026-12-11)
- Estimate: S
- Depends on: none
- Spec: FR-GEN-003
- Files: docs/decisions.md
- Done when: `docs/decisions.md` (seeded by the spec author with D-001…D-019; D-001 MIT decided) is reviewed with the owner, every pending entry has a target date, and decisions made since are recorded with date and outcome.
- Tests: `SpecTool spec validate` still clean; every "Open questions" item in chapters 00–03 maps to a D-number.

#### T00.02.02 — Link open questions across all chapters

- Status: done
- Estimate: S
- Depends on: T00.02.01, T00.03.01
- Spec: FR-GEN-003
- Files: docs/decisions.md, docs/spec/*.md, tools/PowerSharp.SpecTool/OpenQuestions.cs
- Done when: Every "Open questions" item in chapters 04–41 has a D-number in `docs/decisions.md`, and the chapter item links to it.
- Tests: A check in the spec tool (`spec validate`) warns when an open question lacks a `D-` link; unit test with a fixture chapter.

#### T00.02.03 — Legal review request package

- Status: review (brief written; owner to send it to counsel)
- Estimate: S
- Depends on: T00.02.01
- Spec: FR-GEN-006
- Files: docs/legal/review-request.md
- Done when: A short brief for counsel exists: what was inspected and how (link to the research README), the clean-room process (ADR-0006), the planned license, and the questions to answer (EULA reverse-engineering clause, use of the research catalog, compat facade).
- Tests: Manual: owner confirms the brief was sent; decision D-011 records the outcome.

### S00.03 — Spec and backlog validation

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S00.01
- Spec: FR-GEN-004
- Story: As a maintainer, I want spec and backlog structure checked on every change, so that requirement IDs, dependencies and coverage stay consistent while many agents edit them.
- Acceptance criteria:
  1. A PR that introduces a duplicate requirement ID or a dangling dependency fails CI.
  2. `docs/backlog/STATUS.md` in the repository is always current (CI fails if regeneration changes it).

#### T00.03.01 — Build the spec and backlog tool

- Status: done
- Estimate: L
- Depends on: T02.01.01
- Spec: FR-GEN-004
- Files: tools/PowerSharp.SpecTool/PowerSharp.SpecTool.csproj, tools/PowerSharp.SpecTool/*.cs, tests/PowerSharp.Tools.Tests/SpecToolTests.cs, tests/PowerSharp.Tools.Tests/Fixtures/
- Done when: A .NET 10 console tool (packaged as local tool command `powersharp-spec`) implements: `spec validate` (requirement rows per docs/spec/README.md: ID pattern `KIND-AREA-NNN`, area code matching the chapter table, uniqueness across chapters, five columns, priority P0–P3, milestone M0–M7 or a range, verify letters, an RFC 2119 keyword); `spec coverage [--missing]` (every type in docs/research/aspose-slides-inspection/api-surface.json named in the first column of a chapter section whose `## ` heading contains "coverage"; a first cell of "—", "n/a" or "none" marks a PowerSharp-only row; flags names not in the inventory); `backlog validate [files]` (format per docs/backlog/README.md: em-dash headings, required fields per level, statuses, estimates, ID nesting by epic/story, dependency IDs exist, no cycles among story and task dependencies (an epic's own Depends on line is informational and never forms a cycle), cited requirement IDs and ranges exist, a task's optional Milestone/Priority override is never earlier/higher than its story's, each epic's Milestones line lists exactly the milestones its stories and task overrides use, no readiness deadlock (simulate completing tasks with story and epic dependencies expanded to their tasks and story dependencies inherited by tasks; report tasks that can never become ready and print one dependency loop per deadlock with the line that creates each edge), and no milestone inversion (a story or task waiting on a story, task or epic that finishes in a later milestone)); `backlog ready [--top N]` (status `todo`, dependencies done, story dependencies inherited, epic-level dependencies informational; ordered by milestone, priority, ID); `backlog status` (writes STATUS.md and index.json). The spec author validated the current documents with an equivalent prototype; results must match on the committed docs.
- Tests: tests/PowerSharp.Tools.Tests/SpecToolTests.cs with fixture Markdown under Fixtures/ covering each rule, range references, coverage extraction (including "—" rows), milestone/priority inheritance and overrides, readiness, cycle detection, a story-to-task deadlock loop and a milestone inversion through an epic dependency.

#### T00.03.02 — Wire validation into CI

- Status: done
- Estimate: XS
- Depends on: T00.03.01, T02.03.01
- Spec: FR-GEN-004
- Files: .github/workflows/ci.yml
- Done when: The `ci` workflow runs `spec validate`, `backlog validate` and `backlog status`, then fails if `git diff --exit-code docs/backlog/STATUS.md docs/backlog/index.json` reports changes.
- Tests: A deliberately broken branch (duplicate ID) shows a failing check; recorded in the PR.

#### T00.03.03 — Coverage gate

- Status: done (CI wiring lands with T00.03.02)
- Estimate: S
- Depends on: T00.03.01
- Spec: FR-GEN-004
- Files: tools/PowerSharp.SpecTool/Coverage.cs, .github/workflows/ci.yml
- Done when: `spec coverage` reports 100% of the 1,193 inventoried types mapped; CI fails if coverage drops below 100% or if a coverage row names a type that is not in the inventory.
- Tests: Unit test with a fixture inventory of 3 types and a chapter covering 2 asserts a failure listing the third.

### S00.04 — Standards reference index

- Status: todo
- Milestone: M0
- Priority: P1
- Depends on: S00.01
- Spec: FR-GEN-005
- Story: As an implementer, I want one place listing every standard the spec cites, with the exact edition and where to get it, so that everyone reads the same text.
- Acceptance criteria:
  1. Every standard cited in chapters 00–41 appears in the index with edition and source.
  2. A script fetches redistributable copies into `docs/standards/cache/` (ignored by git) and verifies SHA-256.

#### T00.04.01 — Build the standards index

- Status: done (SHA-256 column filled by the T00.04.02 fetch script)
- Estimate: M
- Depends on: none
- Spec: FR-GEN-005
- Files: docs/standards/README.md
- Done when: The index covers at least: ECMA-376 Parts 1–4 (5th edition) with schemas and the supplementary `presetShapeDefinitions.xml`/`presetTextWarpDefinitions.xml`; ISO/IEC 29500; [MS-PPT]; [MS-PPTX]; [MS-OI29500]; [MS-OE376]; [MS-ODRAW]; [MS-CFB]; [MS-OFFCRYPTO]; [MS-OVBA]; [MS-OSHARED]; [MS-EMF]; [MS-EMFPLUS]; [MS-WMF]; [MS-OLEDS]; [MS-OFORMS]; [MS-XLSX]/ECMA-376 SpreadsheetML; ODF 1.2 and 1.3 (OASIS); ISO 32000-1 and -2; ISO 19005-1/2/3 (PDF/A); ISO 14289-1 (PDF/UA); ECMA-388 (OpenXPS); MS-XPS 1.0; SVG 1.1 SE and SVG 2 (for reference); W3C Compositing and Blending; Unicode 16 UAX #9, #14, #24, #29, #50, UTS #51; OpenType 1.9.1; WOFF 1.0 and 2.0; MicroType Express (W3C submission); EOT (W3C submission); PNG (ISO 15948 / W3C 3rd edition); JPEG (ITU-T T.81) and JFIF; GIF89a; TIFF 6.0; ICC.1:2022; RFC 1950/1951 (zlib/deflate); RFC 7932 (Brotli); XML-DSig 1.1; XAdES (ETSI EN 319 132) for reference; InkML (W3C); MathML 3 (for import/export reference); WebVTT; and the agent protocol specifications of chapters 39 and 41 (MCP revision 2026-07-28 with the MCP Apps extension 2026-01-26, A2A 1.0, AG-UI 1.0, A2UI 1.0). Each entry: edition, URL, license note (redistributable or not), SHA-256 of the copy used.
- Tests: Manual review; SpecTool check (added in T00.04.02) that every `ECMA-`, `ISO `, `[MS-` citation in the spec matches an index entry.

#### T00.04.02 — Citation check and fetch script

- Status: done
- Estimate: S
- Depends on: T00.04.01, T00.03.01
- Spec: FR-GEN-005
- Files: tools/PowerSharp.SpecTool/Citations.cs, tools/fetch-standards/FetchStandards.cs
- Done when: `spec validate` reports citations not present in the index; `dotnet run tools/fetch-standards/FetchStandards.cs` downloads redistributable copies into `docs/standards/cache/` and verifies hashes, skipping entries marked non-redistributable.
- Tests: Unit test for citation extraction from a fixture chapter.

### S00.05 — Release governance

- Status: todo
- Milestone: M7
- Priority: P0
- Depends on: T00.02.01, T00.02.02
- Spec: FR-GEN-006
- Story: As the project owner, I want the legal and licensing gates closed before publishing, so that the first public release is defensible.
- Acceptance criteria:
  1. Decision D-011 (legal review) is recorded as approved before the `release` workflow publishes.
  2. LICENSE and THIRD-PARTY-NOTICES are present in every package.

#### T00.05.01 — Release gate check

- Status: todo
- Estimate: S
- Depends on: T02.08.01
- Spec: FR-GEN-006
- Files: .github/workflows/release.yml, docs/decisions.md
- Done when: The release workflow reads `docs/decisions.md` and refuses to publish unless D-001 (license) and D-011 (legal review) have status `decided` and `approved`.
- Tests: Dry-run of the release workflow on a test tag with D-011 pending fails with a clear message.

### S00.06 — No mention of other products

- Status: todo
- Milestone: M7
- Priority: P0
- Depends on: none
- Spec: FR-GEN-001
- Story: As the project owner, I want the repository and its history to name no other presentation library, so that PowerSharp stands on its own when it is released.
- Acceptance criteria:
  1. A search of the files, their paths, the commit messages and every old version of every file finds no name of the product that ADR-0006 is about.
  2. Nothing is pushed over the public history before the owner has seen the result and agreed.

#### T00.06.01 — Remove the other product from the files and the Git history

- Status: blocked (by the owner's decision of 2026-12-24: the last task, after all others are finished)
- Estimate: L
- Depends on: none
- Spec: FR-GEN-001
- Files: docs/research, docs/migration, docs/legal, docs/spec, docs/backlog, tools/MigrationMap, tools/MigrationMap.Tests, tools/PowerSharp.SpecTool, tools/corpus, src/PowerSharp.Migration.Analyzers, schemas/compat, .gitignore, README.md, AGENTS.md
- Done when: The feature inventory, the migration map with its generator, the coverage tables of the chapters with their check, and the migration analyzers and facade with their tasks are gone; the clean-room rule, the ignore rule and the check of deck producers in the corpus tool work without a name; every commit is rewritten the same way after a full backup; and the owner has agreed to the push, which needs a new clone on every computer, a rebuild of the branches of open pull requests, and a request to GitHub to delete its copies of old commits.
- Tests: A search of all objects and messages of the rewritten repository has no hit; the file tree of the last commit is the same before and after the rewrite; the build and all tests pass.
