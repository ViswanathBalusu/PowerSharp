# E38 — AI-first agent interface

- Status: todo
- Milestones: M1, M2, M4
- Priority: P0
- Spec: [38-ai-agent-interface.md](../spec/38-ai-agent-interface.md)
- Depends on: E01, E07, E21
- Goal: Agents can address every element, read budgeted and prefix-stable deck and template views, apply validated, atomic and reversible operations, lint and visually check their work, build decks from outlines and chunk decks for retrieval, through one engine that area epics plug into.

## Scope

The provider-neutral agent interface of chapter 38: element refs, `DeckView` and `TemplateView` with contributor hooks for area epics, the operations engine (contracts, registry, envelope, schema and semantic validation, transactions, results, errors, test kit), guards and diffs, history, the lint engine with the generic PSL38xx rules and their fixture harness, vision renders with marks, crops, contact sheets and diffs, the outline-to-deck builder, retrieval chunking, JSON schemas, the code catalog, `llms.txt` and the scenario suite. Area epics own their operations, view fields and lint rules; model-powered features and MCP are E39; SARIF lint output and semantic deck diff and merge are chapter 40.

## Exit criteria

1. Refs, `DeckView`, the operations engine, history, structural lint and schemas pass their tests at M1; layout lint, vision, `TemplateView`, the builder and chunking at M2.
2. Area epics can register operations, view contributors, ref steps and lint rules without changing E38 code, proven by the test kits.
3. Applying the same operations to the same deck produces byte-identical output on every Tier 1 RID.
4. Every PSA and PSL code has a catalog entry, and schemas are versioned, embedded and drift-checked.
5. The scripted scenario suite passes.

## Stories

### S38.01 — ElementRef addressing

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S01.04, S07.01, S09.01, S11.01
- Spec: FR-AIX-001..004, FR-AIX-100..104
- Story: As an AI agent, I want stable, readable addresses for every element, so that I can target edits precisely across many turns.
- Acceptance criteria:
  1. Every grammar form of spec §4.1 parses, formats and resolves, round-tripping on the golden corpus.
  2. Area epics add ref steps by registration only.

#### T38.01.01 — Grammar, parser and formatter

- Status: done
- Estimate: M
- Depends on: T01.04.01
- Spec: FR-AIX-001, FR-AIX-104, FR-AIX-210
- Files: src/PowerSharp/Agent/Refs/ElementRef.cs, src/PowerSharp/Agent/Refs/RefStep.cs, src/PowerSharp/Agent/Refs/RefParser.cs, src/PowerSharp/Agent/Refs/ElementRefJsonConverter.cs
- Done when: `ElementRef` is an immutable value with scope, steps and optional range; `Parse` and `TryParse` report error positions; `ToString` is canonical; a source-generated converter writes the string form.
- Tests: tests/PowerSharp.Tests/Agent/Refs/RefParserTests.cs covers every production, malformed inputs and round trips.

#### T38.01.02 — Resolution and step registry

- Status: done
- Estimate: M
- Depends on: T38.01.01, S07.01, S09.01, S11.01
- Spec: FR-AIX-001, FR-AIX-101, FR-AIX-102, FR-AIX-210
- Files: src/PowerSharp/Agent/Refs/RefResolver.cs, src/PowerSharp/Agent/Refs/IRefStepResolver.cs, src/PowerSharp/Agent/Refs/RefError.cs, src/PowerSharp/Agent/Refs/CoreStepResolvers.cs
- Done when: Scopes (deck, slide, layout, master, notes, notes master, handout master, section, image, theme) and core steps (shape, text, para, run) resolve to typed nodes; area steps register through `IRefStepResolver`; failures return `RefError` with step index, reason and nearest ancestor.
- Tests: tests/PowerSharp.Tests/Agent/Refs/RefResolverTests.cs covers each scope and step and a fake area step resolver.

#### T38.01.03 — Input aliases

- Status: done
- Estimate: S
- Depends on: T38.01.02
- Spec: FR-AIX-004, FR-AIX-102
- Files: src/PowerSharp/Agent/Refs/RefAliases.cs
- Done when: `slide#n`, `shape#n` and `shape[name="…"]` (with quote escaping) resolve, unknown names return up to three closest names, and output is always canonical.
- Tests: tests/PowerSharp.Tests/Agent/Refs/RefAliasTests.cs.

#### T38.01.04 — Canonical refs for nodes

- Status: done
- Estimate: S
- Depends on: T38.01.02
- Spec: FR-AIX-100
- Files: src/PowerSharp/Agent/Refs/ElementRefFactory.cs
- Done when: `ElementRef.Of(node)` returns the canonical ref for every addressable core node, and area nodes obtain refs through their registered step resolvers.
- Tests: tests/PowerSharp.Tests/Agent/Refs/ElementRefFactoryTests.cs asserts `Resolve(Of(n)) == n` for every node of the golden corpus.

#### T38.01.05 — Text ranges

- Status: done
- Estimate: S
- Depends on: T38.01.02
- Spec: FR-AIX-103
- Files: src/PowerSharp/Agent/Refs/TextRange.cs
- Done when: `@start..end` ranges validate against the text length, reject surrogate splits, and map to runs and offsets.
- Tests: tests/PowerSharp.Tests/Agent/Refs/TextRangeTests.cs covers multi-run ranges, emoji and invalid ranges.

#### T38.01.06 — Stability tests

- Status: done
- Estimate: S
- Depends on: T38.01.04, S21.01
- Spec: FR-AIX-002, FR-AIX-003
- Files: tests/PowerSharp.Tests/Agent/Refs/RefStabilityTests.cs
- Done when: ID-based refs stay valid across unrelated inserts, deletes, moves and save/load, and files with duplicate shape IDs resolve after the reader's PS0902 repair.
- Tests: The suite itself.

### S38.02 — DeckView representation

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S38.01, S01.06, S07.01
- Spec: FR-AIX-010..014, FR-AIX-110..114, TR-AIX-001, TR-AIX-003
- Story: As an AI agent, I want a token-budgeted, deterministic, prefix-stable view of a deck at the detail I need, so that I can understand decks cheaply and safely.
- Acceptance criteria:
  1. All five detail levels produce schema-valid, deterministic JSON and prompt text with a ref on every node.
  2. Budgeted output is fair and marks truncated nodes; document text cannot break out of its delimiters.

#### T38.02.01 — Contracts and contributor framework

- Status: done
- Estimate: M
- Depends on: T38.01.04
- Spec: FR-AIX-010, FR-AIX-110
- Files: src/PowerSharp/Agent/Views/DeckView.cs, src/PowerSharp/Agent/Views/DeckViewNode.cs, src/PowerSharp/Agent/Views/IDeckViewContributor.cs, src/PowerSharp/Agent/Views/DeckViewJsonContext.cs
- Done when: View records and a source-generated context exist; contributors registered explicitly add fields per node kind and detail level with static names.
- Tests: tests/PowerSharp.Tests/Agent/Views/ContributorTests.cs registers a fake area contributor and checks field placement per level.

#### T38.02.02 — Describe pipeline and Outline level

- Status: done
- Estimate: M
- Depends on: T38.02.01, S07.03
- Spec: FR-AIX-010, FR-AIX-111, FR-AIX-113
- Files: src/PowerSharp/Agent/Views/Describer.cs, src/PowerSharp/Agent/Views/DescribeOptions.cs, src/PowerSharp/Agent/Views/OutlineContributor.cs
- Done when: `Describe` walks the deck with scope, notes and hidden filters, emits version and ETag, and fills the Outline fields of spec §5.1.
- Tests: tests/PowerSharp.Tests/Agent/Views/OutlineViewTests.cs with golden snapshots.

#### T38.02.03 — Content level

- Status: done
- Estimate: M
- Depends on: T38.02.02, S07.04
- Spec: FR-AIX-010, TR-AIX-001
- Files: src/PowerSharp/Agent/Views/ContentContributor.cs
- Done when: Text by placeholder role with levels, notes, hyperlinks, comments and image alt text appear; tables, charts and SmartArt come from area contributors.
- Tests: tests/PowerSharp.Tests/Agent/Views/ContentViewTests.cs snapshots the golden corpus.

#### T38.02.04 — Layout and Style levels

- Status: done
- Estimate: M
- Depends on: T38.02.03, S08.02, S11.03
- Spec: FR-AIX-010, TR-AIX-001
- Files: src/PowerSharp/Agent/Views/LayoutContributor.cs, src/PowerSharp/Agent/Views/StyleContributor.cs
- Done when: Bounds in EMU and percent, rotation, z-order, placeholder type and index, groups, overflow and autofit state, and effective fonts, sizes, colors (theme slot and hex), fills, lines, alignment and bullets appear.
- Tests: tests/PowerSharp.Tests/Agent/Views/LayoutStyleViewTests.cs snapshots.

#### T38.02.05 — Full level

- Status: done
- Estimate: S
- Depends on: T38.02.04, S01.05, S07.05
- Spec: FR-AIX-010
- Files: src/PowerSharp/Agent/Views/FullContributor.cs
- Done when: Preserved-content markers, custom data and tags appear, and animation and transition summaries come from area contributors.
- Tests: tests/PowerSharp.Tests/Agent/Views/FullViewTests.cs snapshots.

#### T38.02.06 — Token estimator

- Status: done
- Estimate: S
- Depends on: T38.02.01, T36.02.04, T36.02.06, T36.02.07, T36.02.09, T36.08.02
- Spec: FR-AIX-013
- Files: src/PowerSharp/Agent/Views/ITokenEstimator.cs, src/PowerSharp/Agent/Views/HeuristicTokenEstimator.cs, corpus/tokens/manifest.json
- Done when: The heuristic of spec §5.3 is implemented without allocation and stays within ±15% of recorded reference counts on the token corpus.
- Tests: tests/PowerSharp.Tests/Agent/Views/TokenEstimatorTests.cs runs the corpus comparison.

#### T38.02.07 — Budgeted truncation

- Status: done
- Estimate: M
- Depends on: T38.02.01, T38.02.03
- Spec: FR-AIX-012, FR-AIX-114
- Files: src/PowerSharp/Agent/Views/BudgetedWriter.cs, src/PowerSharp/Agent/Views/PromptProfiles.cs
- Done when: `MaxTokens` keeps outlines first, allocates content round-robin per slide, cuts at paragraph boundaries, marks truncated nodes with refs, and the `Compact` profile meets its budget.
- Tests: tests/PowerSharp.Tests/Agent/Views/BudgetedWriterTests.cs checks fairness, determinism and the Compact budget.

#### T38.02.08 — Prompt text, escaping and prefix stability

- Status: done
- Estimate: M
- Depends on: T38.02.07
- Spec: FR-AIX-011, FR-AIX-014, FR-AIX-112, TR-AIX-003
- Files: src/PowerSharp/Agent/Views/PromptTextWriter.cs, src/PowerSharp/Agent/Views/UntrustedText.cs, tests/PowerSharp.Tests/Agent/Views/InjectionCorpus/
- Done when: Prompt text wraps document text in `<document_content>` blocks with delimiter escaping, escapes controls and bidi overrides, and orders output so volatile fields come last and earlier slides are unaffected by later edits.
- Tests: tests/PowerSharp.Tests/Agent/Views/PromptTextTests.cs runs the injection corpus and a prefix-stability test that edits slide k and compares prefixes.

### S38.03 — Operations engine

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S38.01, S01.04, S01.08
- Spec: FR-AIX-030..032, FR-AIX-034, FR-AIX-035, FR-AIX-130..142, TR-AIX-002
- Story: As an area implementer and as an agent, I want one engine that parses, validates, applies atomically and reports results for every operation, so that operations behave identically everywhere and area epics only write their own validators and appliers.
- Acceptance criteria:
  1. A fake area module registers an operation and passes the test kit (valid apply, every error, dry run, rollback).
  2. Batches are all-or-nothing, dry runs leave the deck untouched, and errors carry code, pointer, target, expected, found and hint.

#### T38.03.01 — Operation contracts and descriptors

- Status: done
- Estimate: S
- Depends on: T38.01.01
- Spec: FR-AIX-030, FR-AIX-130
- Files: src/PowerSharp/Agent/Operations/DeckOperation.cs, src/PowerSharp/Agent/Operations/OperationDescriptor.cs, src/PowerSharp/Agent/Operations/IOperationModule.cs, src/PowerSharp/Agent/Operations/OperationFlags.cs
- Done when: `DeckOperation` is an abstract record with `op`, optional `id` and `as`; descriptors carry name, group, flags (read-only, destructive, idempotent), JSON type info, schema accessor, validator and applier; modules register descriptors.
- Tests: tests/PowerSharp.Tests/Agent/Operations/DescriptorTests.cs.

#### T38.03.02 — Registry and AOT-safe polymorphic JSON

- Status: done
- Estimate: M
- Depends on: T38.03.01
- Spec: FR-AIX-130, FR-AIX-131, FR-AIX-132, FR-AIX-211
- Files: src/PowerSharp/Agent/Operations/OperationRegistry.cs, src/PowerSharp/Agent/Operations/OperationRegistryBuilder.cs, src/PowerSharp/Agent/Operations/PolymorphicOperationResolver.cs
- Done when: Modules combine into an immutable registry; a resolver modifier over source-generated contexts maps `op` to types; duplicates fail at build time of the registry; unknown names produce `PSA3807` with three closest names.
- Tests: tests/PowerSharp.Tests/Agent/Operations/RegistryTests.cs, plus an AOT smoke check that deserializes registered operations.

#### T38.03.03 — Request envelope and strict parsing

- Status: done
- Estimate: M
- Depends on: T38.03.02
- Spec: FR-AIX-133, FR-AIX-134, FR-AIX-138
- Files: src/PowerSharp/Agent/Operations/ApplyRequest.cs, src/PowerSharp/Agent/Operations/RequestParser.cs, src/PowerSharp/Agent/Operations/JsonPointerTracker.cs
- Done when: The envelope maps to `ApplyOptions`; size and count limits are checked before parsing (`PSA3808`); unknown, missing or mistyped members yield `PSA3805` with JSON Pointers such as `/ops/3/bounds/width`.
- Tests: tests/PowerSharp.Tests/Agent/Operations/RequestParserTests.cs covers each error kind and pointer.

#### T38.03.04 — Schema-validation stage

- Status: done
- Estimate: M
- Depends on: T38.03.03, T38.10.02
- Spec: FR-AIX-135
- Files: src/PowerSharp/Agent/Schema/JsonSchemaValidator.cs, src/PowerSharp/Agent/Operations/SchemaStage.cs
- Done when: A JSON Schema 2020-12 subset validator checks every operation against its embedded schema and reports all violations with pointers as `PSA3805` or `PSA3806`; the validator is public for E39 structured-output checks.
- Tests: tests/PowerSharp.Tests/Agent/Schema/JsonSchemaValidatorTests.cs covers each keyword and nested pointers.

#### T38.03.05 — Semantic validation and batch aliases

- Status: done
- Estimate: M
- Depends on: T38.03.03, T38.01.02
- Spec: FR-AIX-034, FR-AIX-136, FR-AIX-137, FR-AIX-212
- Files: src/PowerSharp/Agent/Operations/ValidationContext.cs, src/PowerSharp/Agent/Operations/CommonChecks.cs, src/PowerSharp/Agent/Operations/BatchAliases.cs
- Done when: Validators get a context over the transaction state with helpers for target existence (`PSA3803`), kind (`PSA3804`) and ranges (`PSA3806`); `as` and `$alias` work within a batch with `PSA3810` errors.
- Tests: tests/PowerSharp.Tests/Agent/Operations/SemanticValidationTests.cs covers each helper and alias chains.

#### T38.03.06 — Transactions and rollback

- Status: done
- Estimate: L
- Depends on: T01.04.03, T01.05.01, T01.07.02
- Spec: FR-AIX-031, FR-AIX-140
- Files: src/PowerSharp/Agent/Transactions/DeckTransaction.cs, src/PowerSharp/Agent/Transactions/ChangeRecord.cs, src/PowerSharp/Agent/Transactions/Savepoint.cs
- Done when: Every model mutation inside a transaction records a reversible change (property values, node insert, remove and move, preserved payloads, blob references); savepoints nest; rollback restores the exact model; commit publishes the changes once.
- Tests: tests/PowerSharp.Tests/Agent/Transactions/DeckTransactionTests.cs mutates every node kind and compares saved bytes after rollback.

#### T38.03.07 — Apply pipeline, results and error model

- Status: done
- Estimate: M
- Depends on: T38.03.04, T38.03.05, T38.03.06
- Spec: FR-AIX-031, FR-AIX-032, FR-AIX-034, FR-AIX-035, FR-AIX-139, FR-AIX-141
- Files: src/PowerSharp/Agent/Operations/OperationEngine.cs, src/PowerSharp/Agent/Operations/ApplyOptions.cs, src/PowerSharp/Agent/Operations/ApplyResult.cs, src/PowerSharp/Agent/Operations/OpError.cs, src/PowerSharp/Agent/Operations/PsaCodes.cs
- Done when: `Apply` runs parse, schema, semantic validation, apply and commit; `Atomic` false uses per-operation savepoints with status `partial`; dry runs always roll back with identical results; results list created, changed and deleted refs and versions; PSA codes have templates and hints; applier exceptions return `PSA3809`. `ApplyOptions` already exists (added by T38.03.03 exactly as spec §6.2 defines it); the request errors of `RequestError` are wrapped, not redefined.
- Tests: tests/PowerSharp.Tests/Agent/Operations/OperationEngineTests.cs covers statuses, dry runs, partial mode and exception rollback.

#### T38.03.08 — Operation test kit

- Status: done
- Estimate: M
- Depends on: T38.03.07
- Spec: FR-AIX-142, TR-AIX-002
- Files: tests/PowerSharp.Agent.TestKit/PowerSharp.Agent.TestKit.csproj, tests/PowerSharp.Agent.TestKit/OperationTestKit.cs
- Done when: Area test projects can assert valid apply, each validation error (code, pointer, expected, found), dry-run equality and rollback with a fluent helper, and a fake module demonstrates every case.
- Tests: tests/PowerSharp.Tests/Agent/OperationKit/OperationTestKitTests.cs, with the fake module beside it, because building decks needs internal members and the testing conventions grant InternalsVisibleTo to no other assembly.

#### T38.03.09 — Agent interface namespaces

- Status: done
- Estimate: S
- Depends on: T38.03.02
- Spec: FR-AIX-030
- Files: src/PowerSharp/Agent/**, src/PowerSharp/PublicAPI.Unshipped.txt, tests/PowerSharp.Architecture.Tests/NamespaceTests.cs
- Done when: Every type under `src/PowerSharp/Agent` lives in the namespace `docs/api/namespaces.md` assigns it (`PowerSharp.AgentInterface` for refs and shared agent types, `.Views`, `.Operations`, `.History` and so on), not `PowerSharp.Agent.*`, which rule NS5 reserves for the Agents assemblies; public API lines, tests and the smoke app follow; and an architecture test fails when a core type uses a reserved first segment (found by T38.03.01: refs, views, operations and transactions were written under `PowerSharp.Agent.*`).
- Tests: tests/PowerSharp.Architecture.Tests/NamespaceTests.cs checks NS5 over the core assembly.

#### T38.03.10 — Agent request fuzz target

- Status: done
- Estimate: S
- Depends on: T38.03.03
- Spec: FR-AIX-133, FR-AIX-138
- Files: fuzz/PowerSharp.Fuzz/Targets/AgentRequestTarget.cs, fuzz/PowerSharp.Fuzz/TargetRegistry.cs, fuzz/seeds/agent-request
- Done when: A fuzz target feeds arbitrary bytes to `RequestReader.Read` over a registry with test operation modules, asserting that it never throws, that every error carries a valid RFC 6901 pointer and a PSA code, and that limits hold (threat model C12.1; found by T38.03.03, whose reader is named RequestReader rather than RequestParser so the parser fuzz gate does not cover it); seeds cover each error kind.
- Tests: fuzz/PowerSharp.Fuzz.Tests/TargetRegistryTests.cs lists the target, and the seeds pass the oracle.

### S38.04 — Lint engine and core generic rules

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S38.01, S07.01, S07.02
- Spec: FR-AIX-050, FR-AIX-052, FR-AIX-160..163, TR-AIX-004
- Story: As an agent and as an area implementer, I want a lint engine with the generic structural rules and a fixture harness, so that quality problems come back with ready-to-apply fixes.
- Acceptance criteria:
  1. Core rules PSL3801–PSL3803, PSL3810–PSL3814, PSL3828 and PSL3829 run without `PowerSharp.Rendering`.
  2. Suggested operations of PSL3802 and PSL3810 clear their findings in the harness.

#### T38.04.01 — Lint engine

- Status: done
- Estimate: M
- Depends on: T38.01.04
- Spec: FR-AIX-050, FR-AIX-160, FR-AIX-161
- Files: src/PowerSharp/Agent/Lint/DeckLinter.cs, src/PowerSharp/Agent/Lint/ILintRule.cs, src/PowerSharp/Agent/Lint/LintOptions.cs, src/PowerSharp/Agent/Lint/LintRuleRegistry.cs
- Done when: Rules from registered modules run per slide or deck with enable, severity, threshold and scope options.
- Tests: tests/PowerSharp.Tests/Agent/Lint/DeckLinterTests.cs with fake rules.

#### T38.04.02 — Titles and placeholders: PSL3801–PSL3803

- Status: done
- Estimate: S
- Depends on: T38.04.01, S07.02, T09.13.05
- Spec: FR-AIX-050, FR-AIX-052
- Files: src/PowerSharp/Agent/Lint/Rules/TitleRules.cs
- Done when: Missing titles, empty placeholders (with a delete or fill suggestion) and duplicate titles are reported.
- Tests: tests/PowerSharp.Tests/Agent/Lint/TitleRulesTests.cs through the fixture harness.

#### T38.04.03 — Accessibility: PSL3810, PSL3812, PSL3813, PSL3814

- Status: done
- Estimate: M
- Depends on: T38.04.01, S09.01, S13.01, S14.01
- Spec: FR-AIX-050, FR-AIX-052
- Files: src/PowerSharp/Agent/Lint/Rules/AccessibilityRules.cs
- Done when: Missing alt text on non-decorative graphics (with a `setAltText` suggestion when there is an alternative-text title, and otherwise a message to look at the graphic first; `setDecorative` is never suggested, because it would hide informative pictures from blind readers), tables without header rows, non-descriptive link text and missing language tags in mixed-language decks are reported with WCAG references.
- Tests: tests/PowerSharp.Tests/Agent/Lint/AccessibilityRulesTests.cs.

#### T38.04.04 — Reading order: PSL3811

- Status: done
- Estimate: S
- Depends on: T38.04.01
- Spec: FR-AIX-050
- Files: src/PowerSharp/Agent/Lint/Rules/ReadingOrderRule.cs
- Done when: Z-order reading order is compared with top-to-bottom, left-to-right visual order and reported above the threshold with the suggested order.
- Tests: tests/PowerSharp.Tests/Agent/Lint/ReadingOrderRuleTests.cs.

#### T38.04.05 — Text density and off-brand: PSL3828, PSL3829

- Status: done
- Estimate: S
- Depends on: T38.04.01, S08.02, S11.03
- Spec: FR-AIX-050
- Files: src/PowerSharp/Agent/Lint/Rules/ContentRules.cs
- Done when: Word counts above the threshold and fonts or colors outside the theme are reported with measured values.
- Tests: tests/PowerSharp.Tests/Agent/Lint/ContentRulesTests.cs.

#### T38.04.06 — Findings contract and ordering

- Status: done
- Estimate: S
- Depends on: T38.04.01
- Spec: FR-AIX-162
- Files: src/PowerSharp/Agent/Lint/LintFinding.cs, src/PowerSharp/Agent/Lint/LintJsonContext.cs
- Done when: Findings serialize with all fields of FR-AIX-162 in deterministic order.
- Tests: tests/PowerSharp.Tests/Agent/Lint/LintFindingTests.cs.

#### T38.04.07 — Rendering rule-module contract

- Status: done
- Estimate: S
- Depends on: T38.04.01
- Spec: FR-AIX-051, FR-AIX-160
- Files: src/PowerSharp/Agent/Lint/ILayoutMeasurement.cs, src/PowerSharp.Rendering/Agent/Lint/RenderingLintModule.cs
- Done when: Layout rules can register from `PowerSharp.Rendering` through a module that receives a layout measurement service; the core reports layout rules as unavailable without it.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/RenderingLintModuleTests.cs.

#### T38.04.08 — Lint fixture harness

- Status: done
- Estimate: M
- Depends on: T38.04.06, T38.03.07
- Spec: FR-AIX-163, TR-AIX-004
- Files: tests/PowerSharp.Agent.TestKit/LintTestKit.cs
- Done when: Area tests declare positive and negative fixtures and the harness applies suggested operations and asserts the finding is cleared or reduced.
- Tests: tests/PowerSharp.Agent.TestKit.Tests/LintTestKitTests.cs.

### S38.05 — Vision renders, marks, crops, contact sheets and diffs

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S38.01, S24.01, S25.01, S25.07, S03.02
- Spec: FR-AIX-060, FR-AIX-061, FR-AIX-170..176, FR-AIX-178
- Story: As a multimodal agent, I want budgeted renders with numbered marks mapped to refs, crops, contact sheets and diffs, so that I can check my work visually and point at elements precisely.
- Acceptance criteria:
  1. Renders respect the pixel budget, and mark-map bounds match the drawn badges.
  2. Crops, contact sheets and before/after diffs are available and deterministic.

#### T38.05.01 — Options, budget fitting and profiles

- Status: done
- Estimate: S
- Depends on: S25.07
- Spec: FR-AIX-170, FR-AIX-176
- Files: src/PowerSharp.Rendering/Agent/Vision/VisionRenderOptions.cs, src/PowerSharp.Rendering/Agent/Vision/VisionBudget.cs, src/PowerSharp.Rendering/Agent/Vision/VisionProfiles.cs
- Done when: Scale fits both `MaxLongEdge` and `MaxPixels`, and named profiles resolve.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Vision/VisionBudgetTests.cs.

#### T38.05.02 — RenderForVision pipeline

- Status: done
- Estimate: M
- Depends on: T38.05.01, S24.01
- Spec: FR-AIX-060
- Files: src/PowerSharp.Rendering/Agent/Vision/VisionRenderer.cs, src/PowerSharp.Rendering/Agent/Vision/VisionImage.cs
- Done when: Slides render through the scene and raster pipeline and encode as PNG or JPEG with pixel size, scale and deck version.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Vision/VisionRendererTests.cs.

#### T38.05.03 — Mark selection

- Status: done
- Estimate: S
- Depends on: T38.05.02
- Spec: FR-AIX-172
- Files: src/PowerSharp.Rendering/Agent/Vision/MarkSelector.cs
- Done when: Each `MarkScope` selects the documented elements in z-order with refs and kinds.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Vision/MarkSelectorTests.cs.

#### T38.05.04 — Badge placement and overlay

- Status: done
- Estimate: M
- Depends on: T38.05.03, S03.02
- Spec: FR-AIX-171
- Files: src/PowerSharp.Rendering/Agent/Vision/MarkPlacer.cs, src/PowerSharp.Rendering/Agent/Vision/MarkOverlay.cs
- Done when: Badges are placed by a deterministic candidate search avoiding other badges and image edges, drawn with optional outlines as an overlay layer in high-contrast style.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Agent/MarkOverlayVisualTests.cs and placement unit tests on crowded slides.

#### T38.05.05 — MarkMap

- Status: done
- Estimate: S
- Depends on: T38.05.04
- Spec: FR-AIX-060
- Files: src/PowerSharp.Rendering/Agent/Vision/MarkMap.cs
- Done when: The map lists mark number, ref, kind and pixel bounds, serialized with a schema.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Vision/MarkMapTests.cs compares map bounds with badge pixels.

#### T38.05.06 — Element crops

- Status: done
- Estimate: S
- Depends on: T38.05.05
- Spec: FR-AIX-173
- Files: src/PowerSharp.Rendering/Agent/Vision/CropRenderer.cs
- Done when: `Crop` renders the element bounds plus padding at full budget resolution with marks limited to the crop.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Vision/CropRendererTests.cs.

#### T38.05.07 — Contact sheets

- Status: done
- Estimate: M
- Depends on: T38.05.02
- Spec: FR-AIX-061, FR-AIX-174
- Files: src/PowerSharp.Rendering/Agent/Vision/ContactSheet.cs
- Done when: Many slides lay out in a labeled grid within the budget, rendering slides in parallel where allowed.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Agent/ContactSheetVisualTests.cs.

#### T38.05.08 — Before/after diffs

- Status: done
- Estimate: M
- Depends on: T38.05.02, T38.06.02
- Spec: FR-AIX-061, FR-AIX-175
- Files: src/PowerSharp.Rendering/Agent/Vision/RenderDiff.cs
- Done when: Two renders compare with a per-pixel tolerance, changed regions are outlined, and changed refs come from the history change set or a model comparison.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Vision/RenderDiffTests.cs.

#### T38.05.09 — MarkMap without marks

- Status: done
- Estimate: S
- Depends on: T38.05.05
- Spec: FR-AIX-178
- Files: src/PowerSharp.Rendering/Agent/Vision/MarkMap.cs, src/PowerSharp.Rendering/Agent/Vision/VisionRenderer.cs
- Done when: With `Marks` false, `RenderForVision` draws no badge and no outline and still returns the `MarkMap` for the requested `MarkScope`, with element bounds in image pixels and entries in shape-tree order (back to front), so that a host can use the image as a canvas with hit testing.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Vision/UnmarkedMarkMapTests.cs checks that the image equals a plain render of the slide at that size, that the bounds equal those of the marked render, and the entry order for overlapping and grouped shapes.

### S38.06 — History: undo, redo and checkpoints

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S38.03
- Spec: FR-AIX-040, FR-AIX-150..153
- Story: As an agent or an app, I want to undo and redo operation batches and API edits and return to checkpoints, so that experiments are safe.
- Acceptance criteria:
  1. Undo and redo restore byte-identical saved output for batches and API calls.
  2. Memory stays within `MaxBytes` with oldest change sets evicted.

#### T38.06.01 — History options

- Status: done
- Estimate: S
- Depends on: T01.08.01
- Spec: FR-AIX-040
- Files: src/PowerSharp/Agent/History/HistoryOptions.cs, src/PowerSharp/Agent/History/PresentationHistory.cs
- Done when: History is opt-in through `CreateOptions` and `LoadOptions.EnableHistory` with `MaxBytes`.
- Tests: tests/PowerSharp.Tests/Agent/History/HistoryOptionsTests.cs.

#### T38.06.02 — Change sets from transactions and API calls

- Status: done
- Estimate: M
- Depends on: T38.06.01, T38.03.06
- Spec: FR-AIX-150
- Files: src/PowerSharp/Agent/History/ChangeSet.cs, src/PowerSharp/Agent/History/ChangeSetScope.cs
- Done when: Batches and public mutating calls (or explicit scopes) become change sets with size accounting.
- Tests: tests/PowerSharp.Tests/Agent/History/ChangeSetTests.cs.

#### T38.06.03 — Undo and redo

- Status: done
- Estimate: M
- Depends on: T38.06.02
- Spec: FR-AIX-040, FR-AIX-153
- Files: src/PowerSharp/Agent/History/PresentationHistory.cs
- Done when: Undo and redo replay change records, clear redo on new changes, and increment the version.
- Tests: tests/PowerSharp.Tests/Agent/History/UndoRedoTests.cs compares saved bytes.

#### T38.06.04 — Checkpoints

- Status: done
- Estimate: S
- Depends on: T38.06.03
- Spec: FR-AIX-151
- Files: src/PowerSharp/Agent/History/Checkpoints.cs
- Done when: `Checkpoint(name)`, listing and `UndoTo(name)` work.
- Tests: tests/PowerSharp.Tests/Agent/History/CheckpointTests.cs.

#### T38.06.05 — Memory bound and eviction

- Status: done
- Estimate: S
- Depends on: T38.06.03
- Spec: FR-AIX-152
- Files: src/PowerSharp/Agent/History/HistoryBudget.cs
- Done when: Exceeding `MaxBytes` evicts the oldest change sets with a diagnostic.
- Tests: tests/PowerSharp.Tests/Agent/History/HistoryBudgetTests.cs.

### S38.07 — TemplateView

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T38.02.05, T38.02.08, S07.02, S08.01, S12.05
- Spec: FR-AIX-020, FR-AIX-120..122
- Story: As a generating agent, I want to know which layouts and placeholders a template offers and how much text fits, so that I can plan content that fits.
- Acceptance criteria:
  1. Every layout lists placeholders with roles, bounds, default sizes, capacities and a usage hint.
  2. Capacity estimates are within 15% of measured fits on the template corpus.

#### T38.07.01 — Contracts and theme section

- Status: done
- Estimate: S
- Depends on: T38.02.01, S08.01
- Spec: FR-AIX-020, FR-AIX-122
- Files: src/PowerSharp/Agent/Views/TemplateView.cs, src/PowerSharp/Agent/Views/TemplateViewBuilder.cs
- Done when: Slide size, theme colors (slot and hex) and fonts are described.
- Tests: tests/PowerSharp.Tests/Agent/Views/TemplateViewTests.cs.

#### T38.07.02 — Layouts and placeholders

- Status: done
- Estimate: M
- Depends on: T38.07.01, S07.02
- Spec: FR-AIX-020
- Files: src/PowerSharp/Agent/Views/TemplateLayouts.cs
- Done when: Each layout lists name, type and placeholders with role, index, bounds and effective default font size.
- Tests: tests/PowerSharp.Tests/Agent/Views/TemplateLayoutsTests.cs on the template corpus.

#### T38.07.03 — Capacity estimates

- Status: done
- Estimate: M
- Depends on: T38.07.02, S12.05
- Spec: FR-AIX-120
- Files: src/PowerSharp/Agent/Views/CapacityEstimator.cs, src/PowerSharp.Rendering/Agent/Views/LayoutCapacityEstimator.cs
- Done when: Capacities in characters and lines come from the layout engine with Rendering and from the documented heuristic without it.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Views/CapacityEstimatorTests.cs compares with measured fits.

#### T38.07.04 — Usage hints

- Status: done
- Estimate: S
- Depends on: T38.07.02
- Spec: FR-AIX-121
- Files: src/PowerSharp/Agent/Views/UsageHintRules.cs
- Done when: Hints derive from layout type and placeholder sets by a documented rule table.
- Tests: tests/PowerSharp.Tests/Agent/Views/UsageHintRulesTests.cs.

#### T38.07.05 — JSON and prompt text

- Status: done
- Estimate: S
- Depends on: T38.07.03, T38.02.08
- Spec: FR-AIX-122
- Files: src/PowerSharp/Agent/Views/TemplateViewWriter.cs
- Done when: `TemplateView` writes deterministic JSON and prompt text with `DeckView` escaping.
- Tests: tests/PowerSharp.Tests/Agent/Views/TemplateViewWriterTests.cs snapshots.

### S38.08 — Outline-to-deck builder

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S38.07, S38.03, S11.01, S13.01, S14.01
- Spec: FR-AIX-070, FR-AIX-071, FR-AIX-180..183
- Story: As a developer or a model producing structured output, I want a deterministic builder that turns an outline into a finished deck, so that generation needs no layout code.
- Acceptance criteria:
  1. The outline corpus builds into decks that pass structural lint, with a report of chosen layouts and overflow actions.
  2. The same outline, template and fonts produce byte-identical decks.

#### T38.08.01 — DeckOutline contracts

- Status: done
- Estimate: S
- Depends on: T38.03.01
- Spec: FR-AIX-070
- Files: src/PowerSharp/Agent/Builder/DeckOutline.cs, src/PowerSharp/Agent/Builder/BuildOptions.cs, src/PowerSharp/Agent/Builder/BuilderJsonContext.cs
- Done when: Outline records cover deck title, template reference, sections and slides with kind hints, titles, bullets, Markdown body, notes, images, tables, charts and two-column content.
- Tests: tests/PowerSharp.Tests/Agent/Builder/DeckOutlineTests.cs round-trips JSON.

#### T38.08.02 — Markdown subset parser

- Status: done
- Estimate: M
- Depends on: T38.08.01, S11.01
- Spec: FR-AIX-180
- Files: src/PowerSharp/Agent/Builder/MarkdownSubset.cs
- Done when: Paragraphs, bold, italic, code, links and nested lists map to paragraphs, runs and levels; other syntax stays literal.
- Tests: tests/PowerSharp.Tests/Agent/Builder/MarkdownSubsetTests.cs.

#### T38.08.03 — Layout selection and scoring

- Status: done
- Estimate: M
- Depends on: T38.08.01, T38.07.03
- Spec: FR-AIX-181
- Files: src/PowerSharp/Agent/Builder/LayoutScorer.cs
- Done when: Candidates from the hint are scored by role coverage and capacity fit, ties broken by layout order, and scores are reported.
- Tests: tests/PowerSharp.Tests/Agent/Builder/LayoutScorerTests.cs.

#### T38.08.04 — Placeholder filling through the engine

- Status: done
- Estimate: M
- Depends on: T38.08.02, T38.08.03, T38.03.07
- Spec: FR-AIX-070, FR-AIX-182
- Files: src/PowerSharp/Agent/Builder/DeckBuilder.cs
- Done when: Titles, subtitles, bullets, body, links and notes are written through engine operations in one transaction.
- Tests: tests/PowerSharp.Tests/Agent/Builder/DeckBuilderTests.cs builds the outline corpus.

#### T38.08.05 — Overflow policy

- Status: done
- Estimate: M
- Depends on: T38.08.04, S12.05
- Spec: FR-AIX-070
- Files: src/PowerSharp/Agent/Builder/OverflowPolicy.cs
- Done when: Autofit, shrink to `MinFontSize`, split into "(cont.)" slides and error apply in configured order.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Builder/OverflowPolicyTests.cs uses long content.

#### T38.08.06 — Pictures and tables

- Status: done
- Estimate: M
- Depends on: T38.08.04, S13.01, S14.01
- Spec: FR-AIX-183
- Files: src/PowerSharp/Agent/Builder/PictureAndTableContent.cs
- Done when: Pictures resolve through the resolver or blobs and fit `cover` or `contain` with focal points; tables use the theme's default style.
- Tests: tests/PowerSharp.Tests/Agent/Builder/PictureAndTableContentTests.cs.

#### T38.08.07 — BuildReport and determinism

- Status: done
- Estimate: S
- Depends on: T38.08.05, T38.08.06
- Spec: FR-AIX-070, FR-AIX-071
- Files: src/PowerSharp/Agent/Builder/BuildReport.cs
- Done when: The report maps outline items to refs, layouts with scores, overflow actions and lint findings; repeated builds are byte-identical.
- Tests: tests/PowerSharp.Tests/Agent/Builder/BuildDeterminismTests.cs.

### S38.09 — Retrieval chunking

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: T38.02.05, T38.02.08
- Spec: FR-AIX-080, FR-AIX-190, FR-AIX-191
- Story: As a retrieval developer, I want decks split into stable, self-contained chunks with metadata, so that search and question answering cite precise slides.
- Acceptance criteria:
  1. Chunks have stable IDs, respect `MaxTokens` and carry their title context.
  2. Output is deterministic JSON.

#### T38.09.01 — Chunk contracts and options

- Status: done
- Estimate: S
- Depends on: T38.02.01
- Spec: FR-AIX-080
- Files: src/PowerSharp/Agent/Chunking/DeckChunk.cs, src/PowerSharp/Agent/Chunking/ChunkOptions.cs
- Done when: Chunk records carry ID, text and metadata (deck title, slide ID and index, section, refs, language).
- Tests: tests/PowerSharp.Tests/Agent/Chunking/ChunkContractTests.cs.

#### T38.09.02 — Chunk text assembly

- Status: done
- Estimate: M
- Depends on: T38.09.01, T38.02.03
- Spec: FR-AIX-190
- Files: src/PowerSharp/Agent/Chunking/ChunkTextBuilder.cs
- Done when: Title hierarchy, body, tables as text, chart summaries, alt text and optional notes are assembled in reading order.
- Tests: tests/PowerSharp.Tests/Agent/Chunking/ChunkTextBuilderTests.cs snapshots.

#### T38.09.03 — Strategies

- Status: done
- Estimate: S
- Depends on: T38.09.02
- Spec: FR-AIX-080
- Files: src/PowerSharp/Agent/Chunking/DeckChunker.cs
- Done when: Per-slide, per-section and per-group strategies produce chunks.
- Tests: tests/PowerSharp.Tests/Agent/Chunking/DeckChunkerTests.cs.

#### T38.09.04 — Token splitting with overlap

- Status: done
- Estimate: S
- Depends on: T38.09.03, T38.02.07
- Spec: FR-AIX-191
- Files: src/PowerSharp/Agent/Chunking/ChunkSplitter.cs
- Done when: Oversized chunks split at paragraph boundaries with overlap, repeating the title context.
- Tests: tests/PowerSharp.Tests/Agent/Chunking/ChunkSplitterTests.cs.

#### T38.09.05 — Stable chunk IDs

- Status: done
- Estimate: S
- Depends on: T38.09.03
- Spec: FR-AIX-080
- Files: src/PowerSharp/Agent/Chunking/ChunkId.cs
- Done when: IDs hash deck identity, ref and content, and stay stable across unrelated edits.
- Tests: tests/PowerSharp.Tests/Agent/Chunking/ChunkIdTests.cs.

### S38.10 — Schemas and agent documentation

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: T38.03.02
- Spec: FR-AIX-090..092, FR-AIX-200..203
- Story: As an agent developer, I want versioned JSON schemas, a code catalog and model-readable docs, so that clients, MCP hosts and models know exactly what PowerSharp accepts and returns.
- Acceptance criteria:
  1. Schemas for every contract are generated, versioned, embedded and drift-checked.
  2. Every PSA and PSL code has a catalog entry, and `llms.txt` and `llms-full.txt` are generated.

#### T38.10.01 — Schema generator

- Status: done
- Estimate: M
- Depends on: T38.03.02
- Spec: FR-AIX-090, FR-AIX-200, FR-AIX-211
- Files: tools/PowerSharp.SchemaGen/SchemaGen.cs, src/PowerSharp/Agent/Schema/SchemaConstraints.cs
- Done when: The tool runs `JsonSchemaExporter` over the source-generated contracts of every registered module plus descriptor constraint tables, producing self-contained JSON Schema 2020-12 documents with versioned `$id`.
- Tests: tools/PowerSharp.SchemaGen.Tests/SchemaGenTests.cs validates outputs against the 2020-12 meta-schema.

#### T38.10.02 — Checked-in schemas, embedding and drift check

- Status: done
- Estimate: S
- Depends on: T38.10.01
- Spec: FR-AIX-201
- Files: schemas/agent/, src/PowerSharp/PowerSharp.csproj, .github/workflows/ci.yml
- Done when: Generated schemas are committed, embedded as resources, and CI fails when regeneration changes them.
- Tests: The CI drift job; a deliberate contract change without regeneration fails.

#### T38.10.03 — Schema compatibility policy

- Status: done
- Estimate: M
- Depends on: T38.10.02
- Spec: FR-AIX-202
- Files: tools/PowerSharp.SchemaGen/CompatibilityCheck.cs, docs/agents/schema-versioning.md
- Done when: Additions require a minor and removals or type changes a major schema version, checked against the previous release's schemas.
- Tests: tools/PowerSharp.SchemaGen.Tests/CompatibilityCheckTests.cs.

#### T38.10.04 — Published schemas

- Status: done
- Estimate: XS
- Depends on: T38.10.02
- Spec: FR-AIX-090
- Files: docs/agents/schemas/README.md
- Done when: The docs site publishes every schema at a stable versioned URL.
- Tests: The docs build checks every schema link.

#### T38.10.05 — Code catalog

- Status: done
- Estimate: M
- Depends on: T38.03.07, T38.04.06
- Spec: FR-AIX-091
- Files: tools/CodeCatalog/CodeCatalog.cs, docs/agents/codes/README.md
- Done when: PS, PSA and PSL codes from every registry are listed with severity, meaning and remediation text, and a completeness test fails on any registered code without an entry.
- Tests: tools/CodeCatalog.Tests/CompletenessTests.cs.

#### T38.10.06 — llms.txt and llms-full.txt

- Status: done
- Estimate: M
- Depends on: T38.10.02
- Spec: FR-AIX-092
- Files: tools/PowerSharp.SchemaGen/LlmsTxtWriter.cs, docs/llms.txt, docs/llms-full.txt
- Done when: Both files are generated from the public API, operation schemas and the code catalog, with stable ordering.
- Tests: Snapshot tests; CI drift check.

#### T38.10.07 — Agent developer guide and samples

- Status: done
- Estimate: M
- Depends on: T38.03.07, T38.02.08
- Spec: FR-AIX-203
- Files: docs/guides/agents.md, samples/Agents/AgentLoop/Program.cs
- Done when: The guide and a CI-run sample show describe, apply with guards, lint, render for vision and undo.
- Tests: The sample runs in the samples job with output checks.

### S38.11 — Guards, versions, diffs and the typed-API bridge

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S38.03
- Spec: FR-AIX-033, FR-AIX-035, FR-AIX-036, FR-AIX-143, FR-AIX-144
- Story: As an agent working over several turns, I want stale reads and mismatched positions rejected, compact diffs of what changed, and typed APIs that behave exactly like operations, so that concurrent edits are safe and results are trustworthy.
- Acceptance criteria:
  1. Stale versions and guard mismatches are rejected with `PSA3801` and `PSA3802`.
  2. Typed convenience calls and operations produce identical models.

#### T38.11.01 — Versions, ETags and IfMatchVersion

- Status: done
- Estimate: S
- Depends on: T38.03.07, T01.04.03
- Spec: FR-AIX-033
- Files: src/PowerSharp/Agent/Operations/VersionGuard.cs
- Done when: `ETag` combines identity and version, and `IfMatchVersion` rejects stale batches with `PSA3801` before validation.
- Tests: tests/PowerSharp.Tests/Agent/Operations/VersionGuardTests.cs.

#### T38.11.02 — expectText and expectValue guards

- Status: done
- Estimate: S
- Depends on: T38.03.05
- Spec: FR-AIX-033
- Files: src/PowerSharp/Agent/Operations/PositionalGuards.cs
- Done when: Exact and prefix text guards and value guards are reusable by area validators, failing with `PSA3802` and the actual value in `found`.
- Tests: tests/PowerSharp.Tests/Agent/Operations/PositionalGuardTests.cs.

#### T38.11.03 — DeckView diffs

- Status: done
- Estimate: M
- Depends on: T38.03.07, T38.02.04
- Spec: FR-AIX-035
- Files: src/PowerSharp/Agent/Views/DeckViewDiff.cs
- Done when: With `ReturnDiff`, results contain compact before and after views of changed refs only.
- Tests: tests/PowerSharp.Tests/Agent/Views/DeckViewDiffTests.cs.

#### T38.11.04 — Lint hook

- Status: done
- Estimate: S
- Depends on: T38.03.07, T38.04.01
- Spec: FR-AIX-035
- Files: src/PowerSharp/Agent/Operations/LintStage.cs
- Done when: With `Lint`, structural lint runs on changed slides after commit and findings are included in the result.
- Tests: tests/PowerSharp.Tests/Agent/Operations/LintStageTests.cs.

#### T38.11.05 — Progress and cancellation

- Status: done
- Estimate: S
- Depends on: T38.03.07
- Spec: FR-AIX-143
- Files: src/PowerSharp/Agent/Operations/OperationEngine.cs
- Done when: Batches report progress per operation and long operations, and cancellation rolls back the batch.
- Tests: tests/PowerSharp.Tests/Agent/Operations/CancellationTests.cs.

#### T38.11.06 — Typed-API bridge

- Status: done
- Estimate: M
- Depends on: T38.03.08
- Spec: FR-AIX-144
- Files: src/PowerSharp/Agent/Operations/TypedApiBridge.cs, tests/PowerSharp.Agent.TestKit/EquivalenceKit.cs
- Done when: Typed convenience methods execute through the engine, and an equivalence kit lets area epics prove identical results for each operation.
- Tests: tests/PowerSharp.Tests/Agent/Operations/TypedApiBridgeTests.cs with a fake operation.

#### T38.11.07 — Determinism of applied batches

- Status: done
- Estimate: S
- Depends on: T38.03.07, S21.02, S36.03, T38.16.02
- Spec: FR-AIX-036
- Files: tests/PowerSharp.Conformance/Agent/ApplyDeterminismTests.cs
- Done when: Applying recorded batches to corpus decks yields byte-identical saves across runs and Tier 1 RIDs.
- Tests: The suite in the nightly determinism job.

#### T38.11.08 — JSON contract of apply results

- Status: done
- Estimate: S
- Depends on: T38.11.01, T38.11.02, T38.11.04, T05.07.01
- Spec: FR-AIX-035
- Files: src/PowerSharp/Agent/Operations/ApplyResultJson.cs
- Done when: `ApplyResult` with its diagnostics, lint findings and errors has a source-generated JSON form and a published schema, and reading what was written gives an equal result.
- Tests: tests/PowerSharp.Tests/Agent/Operations/ApplyResultJsonTests.cs.

### S38.12 — Layout lint rules

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S38.04, S24.01, S25.01, S12.05
- Spec: FR-AIX-051, FR-AIX-052, TR-AIX-004, FR-AIX-213
- Story: As an agent, I want overflow, overlap, contrast, size, alignment, distortion and resolution problems found with the same layout engine that renders, so that what lint says matches what users see.
- Acceptance criteria:
  1. PSL3820–PSL3827 run from `PowerSharp.Rendering` with the rendering layout engine.
  2. Suggested operations of PSL3820, PSL3821, PSL3824 and PSL3826 clear or reduce their findings.

#### T38.12.01 — Layout measurement service

- Status: done
- Estimate: M
- Depends on: T38.04.07, S24.01, S12.05
- Spec: FR-AIX-051
- Files: src/PowerSharp.Rendering/Agent/Lint/LayoutMeasurement.cs
- Done when: Text overflow, rendered bounds and effective backgrounds are measured with the scene builder and cached per slide version.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/LayoutMeasurementTests.cs compares with rendered output.

#### T38.12.02 — PSL3820 overflow

- Status: done
- Estimate: M
- Depends on: T38.12.01
- Spec: FR-AIX-052
- Files: src/PowerSharp.Rendering/Agent/Lint/Rules/OverflowRule.cs
- Done when: Overflow in points and lines is reported with the suggested chain (normal autofit, smaller size, duplicate and split).
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/OverflowRuleTests.cs through the fixture harness.

#### T38.12.03 — PSL3821 off-slide and PSL3822 overlap

- Status: done
- Estimate: S
- Depends on: T38.12.01
- Spec: FR-AIX-052
- Files: src/PowerSharp.Rendering/Agent/Lint/Rules/GeometryRules.cs
- Done when: Shapes outside the slide (with a `setBounds` suggestion) and overlapping text shapes are reported.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/GeometryRulesTests.cs.

#### T38.12.04 — PSL3823 contrast

- Status: done
- Estimate: M
- Depends on: T38.12.01
- Spec: FR-AIX-051
- Files: src/PowerSharp.Rendering/Agent/Lint/Rules/ContrastRule.cs
- Done when: WCAG 2.2 contrast ratios of text against the effective background (sampled where backgrounds vary) are reported below 4.5:1, or 3:1 for large text.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/ContrastRuleTests.cs with gradient and picture backgrounds.

#### T38.12.05 — PSL3824 minimum size and PSL3825 near-alignment

- Status: done
- Estimate: S
- Depends on: T38.12.01
- Spec: FR-AIX-052
- Files: src/PowerSharp.Rendering/Agent/Lint/Rules/TypographyRules.cs
- Done when: Rendered font sizes below the minimum (with a `formatText` suggestion) and edges within 2 pt of alignment are reported.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/TypographyRulesTests.cs.

#### T38.12.06 — PSL3826 distortion and PSL3827 resolution

- Status: done
- Estimate: S
- Depends on: T38.12.01
- Spec: FR-AIX-052
- Files: src/PowerSharp/Agent/Lint/SlideMeasurement.cs, src/PowerSharp.Rendering/Agent/Lint/PictureDistortionMeasure.cs
- Done when: Aspect changes above 2% (with a fix suggestion) and effective resolutions below 150 DPI are reported.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/PictureQualityRulesTests.cs.

#### T38.12.07 — DeckView layout provider

- Status: done
- Estimate: S
- Depends on: T38.12.01, T38.02.01
- Spec: FR-AIX-213
- Files: src/PowerSharp/Agent/ILayoutProvider.cs, src/PowerSharp.Rendering/Agent/RenderingLayoutProvider.cs, tests/PowerSharp.Rendering.Tests/Agent/LayoutProviderTests.cs
- Done when: `ILayoutProvider` in the core package supplies text overflow and fitted size, chart element bounds and SmartArt node positions to `Describe`; `RenderingLayoutProvider` implements it on the layout measurement service; without a provider those fields are omitted and the view reports `layout: "unavailable"`, and the core package has no rendering reference (layering test).
- Tests: LayoutProviderTests (an overflowing text box with and without the provider; the unavailable marker; the layering test from E01 stays green).

### S38.13 — Builder chart content

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S38.08, S16.01
- Spec: FR-AIX-184, FR-AIX-177
- Story: As a generating agent, I want outline chart content to become real charts, so that data slides need no manual work.
- Acceptance criteria:
  1. Outline charts build with the theme's default chart style.
  2. Chart layouts are preferred for chart slides.

#### T38.13.01 — Chart content mapping

- Status: done
- Estimate: M
- Depends on: S16.01
- Spec: FR-AIX-184
- Files: src/PowerSharp/Agent/Builder/ChartContent.cs
- Done when: Outline chart type, categories and series map to the chart operations of E16.
- Tests: tests/PowerSharp.Tests/Agent/Builder/ChartContentTests.cs.

#### T38.13.02 — Chart placeholders and scoring

- Status: done
- Estimate: S
- Depends on: T38.13.01
- Spec: FR-AIX-184
- Files: src/PowerSharp/Agent/Builder/LayoutScorer.cs
- Done when: Chart placeholders score for chart slides and charts fill them.
- Tests: tests/PowerSharp.Tests/Agent/Builder/ChartLayoutTests.cs.

#### T38.13.03 — Chart outline tests

- Status: done
- Estimate: S
- Depends on: T38.13.02
- Spec: FR-AIX-184
- Files: tests/PowerSharp.Tests/Agent/Builder/ChartOutlineCorpusTests.cs
- Done when: The outline corpus with charts builds deterministically and passes lint.
- Tests: The suite itself.

#### T38.13.04 — Chart-element marks

- Status: done
- Estimate: S
- Depends on: T38.05.03, T38.05.05, S17.01, S17.03
- Spec: FR-AIX-177
- Files: src/PowerSharp.Rendering/Agent/Vision/ChartMarks.cs, tests/PowerSharp.Rendering.Tests/Agent/Vision/ChartMarksTests.cs
- Done when: `MarkScope.ChartElements` marks series, points, axes, titles and legend entries using element bounds from chart layout, and the `MarkMap` lists each mark with its chart ref steps (`chart/series:1/point:4`).
- Tests: ChartMarksTests on a clustered column and a pie chart (mark count, ref steps, badges inside the chart frame, deterministic placement).

### S38.14 — Agent interface performance and NativeAOT

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: T38.02.05, T38.02.08, S38.03, T35.02.03, T35.02.05, T35.02.06, T35.02.07
- Spec: NFR-AIX-001..004
- Story: As an agent developer, I want the agent interface fast and AOT-safe, so that interactive loops and native tools work.
- Acceptance criteria:
  1. Describe and apply budgets are measured with regression gates.
  2. An AOT app describes, applies and lints with zero warnings.

#### T38.14.01 — Describe benchmarks

- Status: review (measured here; the first night of the benchmarks has to show it)
- Estimate: S
- Depends on: T35.02.06
- Spec: NFR-AIX-001
- Files: benchmarks/PowerSharp.Benchmarks/Agent/DescribeBudgetBenchmarks.cs
- Done when: `Content` describe of a 50-slide deck is measured against its budget.
- Tests: The benchmark in the nightly job.

#### T38.14.02 — Apply and engine overhead benchmarks

- Status: review (measured here; the first night of the benchmarks has to show it)
- Estimate: S
- Depends on: T35.02.06
- Spec: NFR-AIX-002, NFR-AIX-004
- Files: benchmarks/PowerSharp.Benchmarks/Agent/ApplyBudgetBenchmarks.cs
- Done when: 50-operation batches and empty batches are measured against their budgets.
- Tests: The benchmark in the nightly job.

#### T38.14.03 — AOT smoke steps for refs, aliases and undo

- Status: todo
- Estimate: S
- Depends on: T02.04.04
- Spec: NFR-AIX-003
- Files: tests/PowerSharp.Smoke.Scenarios/Steps/AgentSteps.cs
- Done when: The agent-interface smoke steps of T02.04.04 (describe, apply, lint, schemas) gain three steps: parse and resolve every ref form of spec 38 §4, apply a batch whose later operations use aliases bound by earlier ones, and undo that batch and compare the deck version and text with the original; the AOT smoke app runs all steps with zero AOT or trim warnings.
- Tests: The aot-smoke CI job of T02.04.01 on Tier 1 RIDs; tests/PowerSharp.Smoke.Scenarios.Tests/AgentStepsTests.cs runs the same steps under JIT.

#### T38.14.04 — A batch of 50 operations within its budget

- Status: done
- Estimate: M
- Depends on: T38.14.02
- Spec: NFR-AIX-002
- Files: src/PowerSharp/Agent/Engine/*.cs
- Done when: The benchmark `agent.apply.budget.mixed50.M` stays below 20 ms; it takes 35 ms and allocates 41 MB on an M2 Max (2026-12-25). The report names where the time went, and the results of every scenario stay the same.
- Tests: The benchmark, and tests/PowerSharp.Agent.Scenarios.

### S38.15 — Agent scenario suite

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S38.08, S38.11, S38.12
- Spec: TR-AIX-005
- Story: As the project owner, I want scripted end-to-end agent tasks, so that the agent interface is proven on realistic work without a model.
- Acceptance criteria:
  1. Create, edit, fix-lint and undo scenarios pass on every Tier 1 RID.
  2. Scenario failures show the step, operation and diff.

#### T38.15.01 — Scenario format and runner

- Status: done
- Estimate: M
- Depends on: T38.03.08
- Spec: TR-AIX-005
- Files: tests/PowerSharp.Agent.Scenarios/ScenarioRunner.cs, tests/PowerSharp.Agent.Scenarios/ScenarioFormat.md
- Done when: JSON scripts of describe, apply, lint, render and undo steps with assertions run against decks and report step-level failures.
- Tests: tests/PowerSharp.Agent.Scenarios/RunnerSelfTests.cs.

#### T38.15.02 — Create, edit and undo scenarios

- Status: done
- Estimate: S
- Depends on: T38.15.01, T38.08.07
- Spec: TR-AIX-005
- Files: tests/PowerSharp.Agent.Scenarios/Scenarios/create-edit-undo/
- Done when: Scenarios build from an outline, edit text and layout with guards, and undo to checkpoints with asserted results.
- Tests: The scenarios in CI.

#### T38.15.03 — Fix-lint scenarios

- Status: done
- Estimate: S
- Depends on: T38.15.01, T38.12.02
- Spec: TR-AIX-005
- Files: tests/PowerSharp.Agent.Scenarios/Scenarios/fix-lint/
- Done when: Scenarios apply suggested operations for every rule that has them and assert the findings clear. Rules whose suggestion cannot be shown in a scenario are listed with the reason in FixLintCoverageTests.
- Tests: The scenarios in CI.

### S38.16 — Operations reachable and repeatable

- Status: in-progress
- Milestone: M1
- Priority: P0
- Depends on: S38.03
- Spec: FR-AIX-030, FR-AIX-034, FR-AIX-036, FR-AIX-130
- Story: As an agent developer, I want every built-in operation in one registry and dry runs that predict the real run, so that I can apply operations to a presentation without setting anything up.
- Acceptance criteria:
  1. `Presentation.Apply` runs every built-in operation without a registry of the caller.
  2. A dry run and the real run that follows return the same refs.

#### T38.16.01 — Core operation modules and Presentation.Apply

- Status: done
- Estimate: S
- Depends on: T38.03.07, T38.10.02
- Spec: FR-AIX-030, FR-AIX-130
- Files: src/PowerSharp/Agent/Operations/CoreOperationModules.cs, src/PowerSharp/Agent/Operations/OperationRegistry.cs, src/PowerSharp/Agent/Operations/PresentationOperations.cs, tools/PowerSharp.SchemaGen/SchemaGen.cs
- Done when: One static list holds a module per area; `OperationRegistry.Core`, the builder, the `Apply` extension of spec 38 §6.2 and the schema export use it; an architecture test fails when an operation of the core assembly is in no module.
- Tests: tests/PowerSharp.Tests/Agent/Operations/CoreOperationModulesTests.cs and the schema drift test.

#### T38.16.02 — Journaled ID allocators

- Status: done
- Estimate: S
- Depends on: T38.03.07, T01.04.02
- Spec: FR-AIX-034, FR-AIX-036
- Files: src/PowerSharp/Agent/Transactions/AllocatorJournal.cs
- Done when: Rollback, a dry run and a failed batch restore every ID allocator, so that the next run gives the same IDs and refs.
- Tests: tests/PowerSharp.Tests/Agent/Transactions/AllocatorRollbackTests.cs covers shapes, slides and sections.
