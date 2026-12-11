# E37 — Compatibility facade and out-of-scope list

- Status: todo
- Milestones: M4, M6, M7
- Priority: P1
- Spec: [37-compat-out-of-scope.md](../spec/37-compat-out-of-scope.md)
- Depends on: E00, E01, E16, E34, E38
- Goal: Out-of-scope capabilities fail clearly with alternatives, PowerSharp carries no licensing machinery, Aspose.Slides users get a generated mapping and a migration guide, and the optional facade and analyzers are built only after counsel approves them.

## Scope

The out-of-scope register and its runtime behaviour (APIs, operations, tools), version metadata instead of version constants, the map-chart geodata boundary, alternative documentation, the migration mapping generator, the migration guide and agent-readable mapping, the legal gate, facade scope selection, the tier 2 facade and the tier 1 analyzers. The features themselves belong to their area epics; this epic maps and documents them.

## Exit criteria

1. Every register item has tested runtime behaviour and documentation generated from one data file.
2. The mapping covers 100% of the inventoried types, and the migration guide is reviewed by counsel.
3. The release workflow blocks the facade and analyzers until their decisions are approved.
4. Tiers 1 and 2 are delivered after approval or explicitly deferred in the decision log.

## Stories

### S37.01 — Out-of-scope register and runtime behaviour

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S01.09, T38.03.07
- Spec: FR-CMP-001..003, FR-CMP-011, FR-CMP-090, FR-CMP-091, TR-CMP-003
- Story: As a developer or an agent asking for an unsupported capability, I want a clear error that names the alternatives, so that I can switch to a supported path immediately.
- Acceptance criteria:
  1. Saving to `.swf` and saving as PowerPoint 95 fail with the documented exceptions and alternatives.
  2. Operations and tools return `PSA3701` or `PSA3702` with alternatives in `hint` and `expected`.

#### T37.01.01 — Register data file and page

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-CMP-001
- Files: docs/out-of-scope/register.json, schemas/compat/out-of-scope-register.schema.json, tools/OutOfScope/RegisterGen.cs, docs/out-of-scope.md
- Done when: The register of spec §3.4 is a schema-validated JSON file, and `docs/out-of-scope.md` is generated from it.
- Tests: tools/OutOfScope.Tests/RegisterGenTests.cs validates the file and snapshots the page.

#### T37.01.02 — Runtime alternatives table

- Status: todo
- Estimate: S
- Depends on: T37.01.01
- Spec: FR-CMP-001, FR-CMP-011
- Files: src/PowerSharp/OutOfScope/OutOfScopeRegister.g.cs, tools/OutOfScope/RegisterCodeGen.cs
- Done when: A generated internal table maps formats and features to their alternative texts, used by exceptions and operation errors.
- Tests: tests/PowerSharp.Tests/OutOfScope/RegisterTableTests.cs compares the table with the JSON.

#### T37.01.03 — SWF and PowerPoint 95 behaviour

- Status: todo
- Estimate: S
- Depends on: T37.01.02, T01.09.02
- Spec: FR-CMP-002, FR-CMP-003
- Files: src/PowerSharp/Formats/FormatTable.cs, src/PowerSharp/Formats/DocumentFormat.cs
- Done when: No SWF or PowerPoint 95 save format exists; `.swf` saves and PowerPoint 95 loads throw `UnsupportedFormatException` with the register alternatives.
- Tests: tests/PowerSharp.Tests/OutOfScope/FormatBehaviourTests.cs.

#### T37.01.04 — Operation and tool errors

- Status: todo
- Estimate: S
- Depends on: T37.01.02, T38.03.07
- Spec: FR-CMP-090, FR-CMP-091
- Files: src/PowerSharp/Agent/Errors/OutOfScopeErrors.cs
- Done when: `PSA3701` and `PSA3702` are registered with messages, hints and `expected` alternatives, and the export and chart operations use them.
- Tests: tests/PowerSharp.Tests/OutOfScope/OutOfScopeErrorTests.cs asserts codes, hints and alternatives.

#### T37.01.05 — Register behaviour suite

- Status: todo
- Estimate: S
- Depends on: T37.01.03, T37.01.04
- Spec: TR-CMP-003
- Files: tests/PowerSharp.Integration.Tests/OutOfScope/RegisterBehaviourTests.cs
- Done when: Every register item with runtime behaviour has an integration test through the API, the operations engine and, when present, the AI tools.
- Tests: The suite itself.

### S37.02 — No licensing, metering or version constants

- Status: todo
- Milestone: M7
- Priority: P0
- Depends on: S01.01, S01.08
- Spec: FR-CMP-004..007, TR-CMP-004
- Story: As a user of an MIT-licensed library, I want no license keys, metering or stale version constants, so that PowerSharp works offline and reports its version through standard metadata.
- Acceptance criteria:
  1. An architecture test proves no licensing, activation or metering types exist outside the facade.
  2. Version information is available from assembly metadata and telemetry.

#### T37.02.01 — Informational version metadata

- Status: todo
- Estimate: S
- Depends on: T01.01.01
- Spec: FR-CMP-006
- Files: Directory.Build.props, eng/Versioning.targets
- Done when: Every assembly carries `AssemblyInformationalVersionAttribute` with SemVer 2.0.0 and the source revision, and no public version constants exist.
- Tests: tests/PowerSharp.Architecture.Tests/VersionMetadataTests.cs reads every shipped assembly.

#### T37.02.02 — Telemetry version

- Status: todo
- Estimate: XS
- Depends on: T01.08.03, T37.02.01
- Spec: FR-CMP-007
- Files: src/PowerSharp.Primitives/Diagnostics/PowerSharpTelemetry.cs
- Done when: The `PowerSharp` `ActivitySource` and `Meter` are created with the informational version.
- Tests: tests/PowerSharp.Primitives.Tests/Diagnostics/TelemetryVersionTests.cs.

#### T37.02.03 — Licensing-code architecture test

- Status: todo
- Estimate: S
- Depends on: T01.02.01
- Spec: FR-CMP-004, FR-CMP-005, TR-CMP-004
- Files: tests/PowerSharp.Architecture.Tests/NoLicensingTests.cs
- Done when: The test fails when any assembly other than the facade defines licensing, activation or metering types, public version constants, or references network APIs for such purposes.
- Tests: The test, with a fixture assembly that violates it.

### S37.03 — Map-chart geodata boundary

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S16.01, S16.02
- Spec: FR-CMP-008
- Story: As a user of decks with map charts, I want them preserved and rendered from their cached data and a clear error when new geodata would be needed, so that map charts never silently break.
- Acceptance criteria:
  1. Map charts round-trip and render from cached geography.
  2. Changes that need new geodata fail with the documented exception.

#### T37.03.01 — Cached geography round trip

- Status: todo
- Estimate: S
- Depends on: S16.02
- Spec: FR-CMP-008
- Files: tests/PowerSharp.Conformance/Charts/MapChartRoundTripTests.cs
- Done when: Map chart fixtures keep `cx:geography` and `cx:geoCache` byte-equivalent after round trip and render from the cache.
- Tests: The round-trip suite with visual comparison.

#### T37.03.02 — Geodata-required detection

- Status: todo
- Estimate: S
- Depends on: T37.03.01
- Spec: FR-CMP-008
- Files: src/PowerSharp/Charts/MapChartGeodataGuard.cs
- Done when: Edits that add regions or change the map's region level without caller geometry throw `FeatureNotSupportedException` with the register alternative.
- Tests: tests/PowerSharp.Tests/Charts/MapChartGeodataGuardTests.cs.

#### T37.03.03 — Map-chart guidance

- Status: todo
- Estimate: XS
- Depends on: T37.03.02
- Spec: FR-CMP-008
- Files: docs/guides/map-charts.md
- Done when: The guide explains cached geography and how to supply geometry.
- Tests: The docs build with link checking.

### S37.04 — Alternatives for vendor AI clients and Xamarin resources

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S39.06, S30.24
- Spec: FR-CMP-009, FR-CMP-010
- Story: As a migrating user, I want documented replacements for vendor AI clients and Xamarin project templates, so that I can move those parts of my app too.
- Acceptance criteria:
  1. Guides show vendor `IChatClient` adapters and local models with PowerSharp.Ai, and the MCP prompts that let a client's own model drive the tools.
  2. A guide shows embedding XAML output in .NET MAUI, WPF and WinUI.

#### T37.04.01 — Chat client alternatives guide

- Status: todo
- Estimate: S
- Depends on: S39.06
- Spec: FR-CMP-009
- Files: docs/guides/ai-clients.md
- Done when: The guide shows vendor adapters and a local model feeding PowerSharp.Ai features, and an MCP host using the server's prompts with its own model, with no vendor code in PowerSharp.
- Tests: The guide's snippets compile in the snippet job.

#### T37.04.02 — XAML embedding guide

- Status: todo
- Estimate: S
- Depends on: S30.24
- Spec: FR-CMP-010
- Files: docs/guides/xaml-in-apps.md
- Done when: The guide shows XAML output used in .NET MAUI, WPF and WinUI apps without generated project templates.
- Tests: The guide's snippets compile in the snippet job.

#### T37.04.03 — Architecture check for vendor clients

- Status: todo
- Estimate: XS
- Depends on: T01.02.01
- Spec: FR-CMP-009
- Files: tests/PowerSharp.Architecture.Tests/NoVendorClientsTests.cs
- Done when: The test fails if any PowerSharp package assembly references a vendor AI SDK or defines an HTTP client for an AI service, and if the application `PowerSharp.AgentServer` references a vendor AI SDK; the generic OpenAI-compatible client of spec 41 FR-AGT-359 is allowed in the application only, and the test asserts that no package assembly contains it.
- Tests: The test with one fixture violation per rule.

### S37.05 — Migration mapping generator

- Status: todo
- Milestone: M7
- Priority: P1
- Depends on: T00.03.03
- Spec: FR-CMP-020..023, FR-CMP-029, TR-CMP-001, TR-CMP-002, NFR-CMP-004
- Story: As a migrating user, I want a complete, generated map from every Aspose.Slides type to its PowerSharp equivalent, so that I know where each feature lives.
- Acceptance criteria:
  1. The generated map covers 100% of the inventoried types and fails on gaps.
  2. Output is deterministic and validates against its schema.

#### T37.05.01 — Catalog and coverage readers

- Status: in-progress (claude, 2026-12-11)
- Estimate: M
- Depends on: none
- Spec: FR-CMP-020
- Files: tools/MigrationMap/MigrationMap.csproj, tools/MigrationMap/CatalogReader.cs, tools/MigrationMap/CoverageReader.cs
- Done when: The tool reads `api-surface.json` and the section 11 tables of every chapter, including comma-separated type lists.
- Tests: tools/MigrationMap.Tests/ReaderTests.cs with fixture files.

#### T37.05.02 — Join and status derivation

- Status: in-progress (claude, 2026-12-11)
- Estimate: S
- Depends on: T37.05.01
- Spec: FR-CMP-021, FR-CMP-022
- Files: tools/MigrationMap/MapBuilder.cs
- Done when: Types and rows join as spec §6.1 describes, status follows FR-CMP-021, and missing or extra rows fail the run.
- Tests: tools/MigrationMap.Tests/MapBuilderTests.cs covers each status and both failure kinds.

#### T37.05.03 — Schema and deterministic writer

- Status: in-progress (claude, 2026-12-11)
- Estimate: S
- Depends on: T37.05.02
- Spec: FR-CMP-029
- Files: tools/MigrationMap/MapWriter.cs, schemas/compat/api-map.schema.json, schemas/compat/member-map.schema.json
- Done when: `api-map.json` is written sorted and validates against the schema.
- Tests: tools/MigrationMap.Tests/MapWriterTests.cs asserts byte-identical output across runs.

#### T37.05.04 — Markdown pages

- Status: in-progress (claude, 2026-12-11)
- Estimate: S
- Depends on: T37.05.03
- Spec: FR-CMP-023, FR-CMP-027
- Files: tools/MigrationMap/PageWriter.cs, docs/migration/aspose-slides/README.md
- Done when: One page per namespace is generated with the non-affiliation notice.
- Tests: tools/MigrationMap.Tests/PageWriterTests.cs snapshots a page.

#### T37.05.05 — CI wiring

- Status: todo
- Estimate: XS
- Depends on: T37.05.04
- Spec: TR-CMP-002
- Files: .github/workflows/ci.yml
- Done when: CI runs the generator on the real spec and fails on findings or on drift in the generated files.
- Tests: A branch that removes a coverage row fails the job.

#### T37.05.06 — Generator test suite and timing

- Status: in-progress (claude, 2026-12-11)
- Estimate: S
- Depends on: T37.05.04
- Spec: TR-CMP-001, NFR-CMP-004
- Files: tools/MigrationMap.Tests/EndToEndTests.cs
- Done when: An end-to-end test runs the generator on fixtures and on the real spec within 10 seconds.
- Tests: The suite itself.

### S37.06 — Migration guide, recipes and agent-readable mapping

- Status: todo
- Milestone: M7
- Priority: P1
- Depends on: S37.05, S34.13
- Spec: FR-CMP-024..028, FR-CMP-092, TR-CMP-007
- Story: As a developer moving from Aspose.Slides, I want a concept guide, task recipes and a mapping my coding agent can read, so that migration is quick and accurate.
- Acceptance criteria:
  1. The guide and recipes cover every topic of FR-CMP-025 and FR-CMP-026 and are reviewed by counsel before publication.
  2. `llms-migration.txt` is generated and linked from `llms.txt`.

#### T37.06.01 — Concept guide

- Status: todo
- Estimate: M
- Depends on: T37.05.04
- Spec: FR-CMP-025
- Files: docs/migration/aspose-slides/concepts.md
- Done when: Every concept of FR-CMP-025 is explained with PowerSharp code.
- Tests: Snippets compile in the snippet job; counsel review recorded.

#### T37.06.02 — Task recipes

- Status: todo
- Estimate: M
- Depends on: T37.06.01
- Spec: FR-CMP-026
- Files: docs/migration/aspose-slides/recipes.md
- Done when: Every recipe of FR-CMP-026 exists with team-written code on both sides.
- Tests: PowerSharp snippets compile in the snippet job; counsel review recorded.

#### T37.06.03 — Curated member map

- Status: todo
- Estimate: M
- Depends on: T37.08.01, T37.05.03
- Spec: FR-CMP-024
- Files: docs/migration/aspose-slides/member-map.json
- Done when: At least 300 selected members map to PowerSharp members, operations or recipes, validating against the schema.
- Tests: tools/MigrationMap.Tests/MemberMapTests.cs validates the file and checks that every target exists.

#### T37.06.04 — Agent-readable mapping

- Status: todo
- Estimate: S
- Depends on: T37.06.03, T38.10.06
- Spec: FR-CMP-028, FR-CMP-092
- Files: tools/MigrationMap/LlmsWriter.cs, docs/migration/aspose-slides/llms-migration.txt
- Done when: The compact text mapping is generated and linked from `llms.txt`.
- Tests: tools/MigrationMap.Tests/LlmsWriterTests.cs snapshots the output.

#### T37.06.05 — Notice check

- Status: todo
- Estimate: S
- Depends on: T37.05.04
- Spec: FR-CMP-027, TR-CMP-007
- Files: tools/DocChecks/MigrationNoticeCheck.cs
- Done when: Every page under `docs/migration/aspose-slides/` must carry the notice, or the docs job fails.
- Tests: tools/DocChecks.Tests/MigrationNoticeCheckTests.cs.

### S37.07 — Legal gate for the facade and analyzers

- Status: todo
- Milestone: M7
- Priority: P0
- Depends on: S00.02
- Spec: FR-CMP-040..044, TR-CMP-008
- Story: As the project owner, I want the facade and analyzers blocked until counsel approves them, so that no legally risky code ships by accident.
- Acceptance criteria:
  1. Packing either package fails while its decision is pending.
  2. Core packages never reference the facade or analyzers.

#### T37.07.01 — Decision entries

- Status: todo
- Estimate: XS
- Depends on: T00.02.01
- Spec: FR-CMP-040
- Files: docs/decisions.md
- Done when: Decision entries exist for the tier 1 analyzers, the tier 2 facade and the licensing shims, each pending with options and a default.
- Tests: Manual review by the owner.

#### T37.07.02 — Release workflow guard

- Status: todo
- Estimate: S
- Depends on: T37.07.01, T00.05.01
- Spec: FR-CMP-041, TR-CMP-008
- Files: .github/workflows/release.yml, tools/ReleaseGate/CompatGate.cs
- Done when: The release workflow refuses to pack the facade and analyzers unless their decisions are approved.
- Tests: A dry run on a test tag with pending decisions fails.

#### T37.07.03 — Reference and meta-package checks

- Status: todo
- Estimate: S
- Depends on: T01.02.01
- Spec: FR-CMP-043
- Files: tests/PowerSharp.Architecture.Tests/CompatIsolationTests.cs, eng/layering.json
- Done when: Only the facade may reference itself and the analyzers; `PowerSharp.All` excludes both.
- Tests: The architecture test with a fixture violation.

#### T37.07.04 — Clean-room and trademark checklist

- Status: todo
- Estimate: XS
- Depends on: T37.07.01
- Spec: FR-CMP-042, FR-CMP-044
- Files: docs/migration/clean-room-checklist.md
- Done when: The checklist covers allowed sources, descriptive name use and the non-affiliation statement, and PRs touching the facade or analyzers must link it.
- Tests: Manual review; the PR template links the checklist.

### S37.08 — Facade scope selection

- Status: todo
- Milestone: M7
- Priority: P3
- Depends on: S37.07
- Spec: FR-CMP-050..052
- Story: As the project owner, I want the facade limited to an explicit list of entry points, so that it stays small and reviewable.
- Acceptance criteria:
  1. The scope document lists every included type and member and is approved.
  2. Usage data, if any, is aggregate and from public user code only.

#### T37.08.01 — Scope document

- Status: todo
- Estimate: S
- Depends on: T37.07.01
- Spec: FR-CMP-050, FR-CMP-051
- Files: docs/migration/facade-scope.md
- Done when: The document lists the proposed types and members from the catalog with the initial scope of FR-CMP-051.
- Tests: Owner review.

#### T37.08.02 — Usage-count procedure

- Status: todo
- Estimate: S
- Depends on: T37.08.01
- Spec: FR-CMP-052
- Files: docs/migration/usage-counts.md
- Done when: The procedure for aggregate counts from public code is documented, or the owner records that no counts are used.
- Tests: Owner review.

#### T37.08.03 — Scope approval

- Status: todo
- Estimate: XS
- Depends on: T37.08.02
- Spec: FR-CMP-050
- Files: docs/decisions.md
- Done when: The owner records the approved scope with its date.
- Tests: Manual review.

### S37.09 — Facade core adapters

- Status: todo
- Milestone: M7
- Priority: P3
- Depends on: S37.08, S34.02, S34.03, S34.04, S34.05
- Spec: FR-CMP-060..065, FR-CMP-069, FR-CMP-071, FR-CMP-072
- Story: As a migrating developer, I want my most common Aspose.Slides calls to compile against thin adapters, so that I can migrate a large code base incrementally.
- Acceptance criteria:
  1. Adapters cover the approved scope and forward to PowerSharp without copying state.
  2. The package builds AOT-clean with a baselined API.

#### T37.09.01 — Package skeleton and API baseline

- Status: todo
- Estimate: S
- Depends on: T37.08.03
- Spec: FR-CMP-060, FR-CMP-072
- Files: src/PowerSharp.Compat.AsposeSlides/PowerSharp.Compat.AsposeSlides.csproj, src/PowerSharp.Compat.AsposeSlides/PublicAPI.Unshipped.txt
- Done when: The package exists with the allowed references, namespace and public API baseline.
- Tests: Build in CI; layering test passes.

#### T37.09.02 — Presentation, slide and shape adapters

- Status: todo
- Estimate: M
- Depends on: T37.09.01
- Spec: FR-CMP-062, FR-CMP-069
- Files: src/PowerSharp.Compat.AsposeSlides/Presentation.cs, src/PowerSharp.Compat.AsposeSlides/SlideCollection.cs, src/PowerSharp.Compat.AsposeSlides/ShapeCollection.cs
- Done when: Adapters for the approved presentation, slide and shape members forward to PowerSharp with live collection views and an `Inner` property.
- Tests: tests/PowerSharp.Compat.AsposeSlides.Tests/CoreAdapterTests.cs.

#### T37.09.03 — Geometry and color conversion

- Status: todo
- Estimate: S
- Depends on: T37.09.01
- Spec: FR-CMP-063, FR-CMP-064
- Files: src/PowerSharp.Compat.AsposeSlides/Interop/GeometryConversions.cs, src/PowerSharp.Compat.AsposeSlides/Interop/ColorConversions.cs
- Done when: Points convert through `Length` with documented rounding, and `System.Drawing.Primitives` colors convert to and from PowerSharp colors.
- Tests: tests/PowerSharp.Compat.AsposeSlides.Tests/ConversionTests.cs round-trips values.

#### T37.09.04 — Text and table adapters

- Status: todo
- Estimate: M
- Depends on: T37.09.02
- Spec: FR-CMP-062
- Files: src/PowerSharp.Compat.AsposeSlides/TextFrame.cs, src/PowerSharp.Compat.AsposeSlides/Table.cs
- Done when: Approved text-frame, paragraph, run and table-cell members forward to PowerSharp.
- Tests: tests/PowerSharp.Compat.AsposeSlides.Tests/TextAdapterTests.cs.

#### T37.09.05 — Migration-target documentation

- Status: todo
- Estimate: S
- Depends on: T37.09.04
- Spec: FR-CMP-065
- Files: src/PowerSharp.Compat.AsposeSlides/*.cs
- Done when: Every member's XML documentation names the PowerSharp API and any behaviour difference.
- Tests: A doc check fails on facade members without a migration target.

#### T37.09.06 — AOT and trim check

- Status: todo
- Estimate: XS
- Depends on: T37.09.04
- Spec: FR-CMP-071
- Files: tests/PowerSharp.Aot.Smoke/CompatSmoke.cs
- Done when: The AOT smoke app uses the facade with zero warnings.
- Tests: The AOT smoke job.

### S37.10 — Facade formats, unsupported members and samples

- Status: todo
- Milestone: M7
- Priority: P3
- Depends on: S37.09
- Spec: FR-CMP-066..068, FR-CMP-070, FR-CMP-073, NFR-CMP-001, NFR-CMP-002, TR-CMP-005
- Story: As a migrating developer, I want formats and options mapped, unsupported members clearly flagged, and proof that the facade behaves like PowerSharp, so that I can trust migrated code.
- Acceptance criteria:
  1. Migration samples produce output identical to direct PowerSharp programs.
  2. Unsupported members fail with alternatives and obsolete warnings.

#### T37.10.01 — Format and options tables

- Status: todo
- Estimate: M
- Depends on: T37.09.02
- Spec: FR-CMP-070
- Files: src/PowerSharp.Compat.AsposeSlides/SaveFormat.cs, src/PowerSharp.Compat.AsposeSlides/Export/OptionsMapping.cs
- Done when: Facade format and options values map through explicit tables to PowerSharp formats, exporters and options records.
- Tests: tests/PowerSharp.Compat.AsposeSlides.Tests/FormatMappingTests.cs covers every value.

#### T37.10.02 — Unsupported members

- Status: todo
- Estimate: S
- Depends on: T37.10.01, T37.01.02
- Spec: FR-CMP-066
- Files: src/PowerSharp.Compat.AsposeSlides/Unsupported.cs
- Done when: Compile-only members throw `NotSupportedException` with register alternatives and carry `[Obsolete]` with `PSCMP001`.
- Tests: tests/PowerSharp.Compat.AsposeSlides.Tests/UnsupportedMemberTests.cs.

#### T37.10.03 — Licensing shims

- Status: todo
- Estimate: XS
- Depends on: T37.10.02
- Spec: FR-CMP-067
- Files: src/PowerSharp.Compat.AsposeSlides/Licensing.cs
- Done when: If counsel approves, no-op `License` and `Metered` shims exist with `PSCMP002`; otherwise the task is closed as `wont-do` with the decision link.
- Tests: tests/PowerSharp.Compat.AsposeSlides.Tests/LicensingShimTests.cs.

#### T37.10.04 — Exception mapping and tier 3 statement

- Status: todo
- Estimate: XS
- Depends on: T37.09.02
- Spec: FR-CMP-068, FR-CMP-073
- Files: docs/migration/aspose-slides/exceptions.md
- Done when: Aspose.Slides exception names map to the PowerSharp exceptions that propagate, and the page states that no namespace-identical shim is offered.
- Tests: Docs build; counsel review recorded.

#### T37.10.05 — Migration samples and equivalence tests

- Status: todo
- Estimate: M
- Depends on: T37.10.01, T37.09.04
- Spec: TR-CMP-005, NFR-CMP-001, NFR-CMP-002
- Files: samples/Migration/FacadeSamples/, tests/PowerSharp.Compat.AsposeSlides.Tests/EquivalenceTests.cs
- Done when: Team-written samples in the facade style produce output identical to equivalent direct PowerSharp programs, with run-time overhead within 5% and a package of at most 1 MB.
- Tests: The equivalence tests and a benchmark in the nightly job.

### S37.11 — Migration analyzers

- Status: todo
- Milestone: M7
- Priority: P2
- Depends on: S37.07, T37.06.03
- Spec: FR-CMP-080..084, NFR-CMP-003, TR-CMP-006
- Story: As a developer starting a migration, I want my build to point at every Aspose.Slides call with its PowerSharp replacement, so that I can see the whole job and fix simple cases automatically.
- Acceptance criteria:
  1. Analyzers report mapped replacements without needing Aspose assemblies.
  2. Code fixes rewrite the simple cases and the build overhead stays within 5%.

#### T37.11.01 — Analyzer package skeleton

- Status: todo
- Estimate: S
- Depends on: T37.07.02
- Spec: FR-CMP-082
- Files: src/PowerSharp.Migration.Analyzers/PowerSharp.Migration.Analyzers.csproj
- Done when: A build-time-only analyzer package exists that identifies symbols by fully qualified name.
- Tests: tests/PowerSharp.Migration.Analyzers.Tests/PackageTests.cs.

#### T37.11.02 — Member-map embedding

- Status: todo
- Estimate: S
- Depends on: T37.11.01, T37.06.03
- Spec: FR-CMP-083
- Files: src/PowerSharp.Migration.Analyzers/MemberMap.g.cs, tools/MigrationMap/AnalyzerTableWriter.cs
- Done when: The member map is compiled into the analyzer at build time.
- Tests: A test compares the embedded table with `member-map.json`.

#### T37.11.03 — PSMIG001 detection

- Status: todo
- Estimate: M
- Depends on: T37.11.02
- Spec: FR-CMP-080
- Files: src/PowerSharp.Migration.Analyzers/AsposeUsageAnalyzer.cs
- Done when: Uses of catalogued types and members are reported with the mapped API or recipe.
- Tests: tests/PowerSharp.Migration.Analyzers.Tests/AsposeUsageAnalyzerTests.cs with source fixtures that define stub symbols.

#### T37.11.04 — Code fixes

- Status: todo
- Estimate: M
- Depends on: T37.11.03
- Spec: FR-CMP-081
- Files: src/PowerSharp.Migration.Analyzers/AsposeUsageCodeFix.cs
- Done when: Simple mapped uses are rewritten and the rest get recipe comments.
- Tests: tests/PowerSharp.Migration.Analyzers.Tests/CodeFixTests.cs.

#### T37.11.05 — PSMIG002 licensing removal

- Status: todo
- Estimate: S
- Depends on: T37.11.03
- Spec: FR-CMP-084
- Files: src/PowerSharp.Migration.Analyzers/LicensingCallAnalyzer.cs
- Done when: Licensing and metering calls are flagged with a code fix that deletes them.
- Tests: tests/PowerSharp.Migration.Analyzers.Tests/LicensingCallTests.cs.

#### T37.11.06 — Build overhead check

- Status: todo
- Estimate: S
- Depends on: T37.11.04
- Spec: NFR-CMP-003, TR-CMP-006
- Files: benchmarks/PowerSharp.Benchmarks/Migration/AnalyzerOverheadBenchmarks.cs
- Done when: Build time of a generated 100-file project with and without the analyzers is measured against the 5% budget.
- Tests: The benchmark in the nightly job.
