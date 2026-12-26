# 37. Compatibility facade and out-of-scope list

Status: Draft 0.1 · Area code: CMP · Epic: [E37](../backlog/E37-compat-out-of-scope.md) · Depends on: [00](00-overview.md), [01](01-architecture.md), [30](30-web-exports.md), [34](34-convenience-apis.md), [38](38-ai-agent-interface.md), [39](39-ai-services-mcp.md)

## 1. Scope

In scope:

- The **out-of-scope register**: inventoried capabilities that PowerSharp deliberately does not provide, each with the reason, the alternative, and the exact runtime behaviour when a caller or an agent asks for it: SWF export, licensing and metering APIs, build-version constants, live map geodata, vendor AI clients, PowerPoint 95 write, and Xamarin-specific resources, plus the non-goals of [00](00-overview.md) §3.
- **Migration documentation** for users of Aspose.Slides: a concept guide, task recipes, and an API mapping table generated from the research catalog and the coverage matrices of every chapter, in human-readable and machine-readable forms.
- The optional **`PowerSharp.Compat.AsposeSlides`** package: tiers, the legal gate (FR-GEN-006, ADR-0006 item 6), the thin-adapter design and the scope selection process.
- **Migration analyzers** (Roslyn) that point users from Aspose.Slides calls in their code to PowerSharp equivalents.

Out of scope: binary or source compatibility as a product goal ([00](00-overview.md) §3), a namespace-identical clone of the Aspose.Slides API (tier 3 below, not planned), and the AI namespace mapping, which [39](39-ai-services-mcp.md) §8 covers. PowerSharp's own license is MIT (decided); nothing in this chapter adds licensing machinery.

## 2. Normative references

- ADR-0001 (original API with feature parity), ADR-0006 (clean-room process), ADR-0007 (AI-first), ADR-0008 (latest-standards policy); FR-GEN-001 and FR-GEN-006 of [00](00-overview.md).
- Semantic Versioning 2.0.0 (version strings in assembly metadata).
- Adobe SWF File Format Specification, version 19 — cited only to identify the excluded format.
- ECMA-376-1:2016 with [MS-ODRAWXML] chartex elements for map charts (`cx:geography`, `cx:geoCache` and their cached data), as handled by [16](16-charts-model-data.md) and [17](17-charts-rendering.md).
- [MS-PPT] — its scope (PowerPoint 97 and later) is why no public specification exists for PowerPoint 95.

## 3. Concepts and model

### 3.1 Migration tiers

| Tier | Deliverable | Uses Aspose.Slides names | Gate |
|---|---|---|---|
| 0 | Migration guide, recipes and mapping table (`api-map.json`, Markdown pages, `llms-migration.txt`) | In documentation only, to identify features | Counsel reviews the published material (FR-GEN-006) |
| 1 | `PowerSharp.Migration.Analyzers`: build-time analyzers and code fixes that recognize Aspose.Slides symbols in user code | Recognizes symbol names; embeds the member map | Counsel approval recorded before merge |
| 2 | `PowerSharp.Compat.AsposeSlides`: thin adapters for the most-used entry points, in the `PowerSharp.Compat.AsposeSlides` namespace | Type and member names mirroring the selected entry points | Counsel approval recorded before any code is merged |
| 3 | Namespace-identical shim (`Aspose.Slides` namespace) | Identical namespace and names | Not planned; only with written counsel approval |

### 3.2 Facade design (tier 2)

```csharp
namespace PowerSharp.Compat.AsposeSlides;

public sealed class Presentation : IDisposable          // adapter; owns a PowerSharp.Presentation
{
    public Presentation();                               // PowerSharp.Presentation.Create()
    public Presentation(string path);                    // PowerSharp.Presentation.Load(path)
    public Presentation(Stream stream);
    public SlideCollection Slides { get; }               // view over PowerSharp slides, no copies
    public void Save(string path, SaveFormat format);    // explicit table SaveFormat -> DocumentFormat or exporter
    public PowerSharp.Presentation Inner { get; }        // escape hatch for incremental migration
    public void Dispose();
}

public enum SaveFormat { Pptx, Pptm, Ppsx, Potx, Ppt, Odp, Pdf, Xps, Html, Html5, Tiff, Gif, Markdown /* Swf not present */ }
```

Rules: adapters hold PowerSharp objects and keep no document state of their own; geometry in `float` points converts through `Length`; colors use `System.Drawing.Color` from `System.Drawing.Primitives` (part of the shared framework) as a package-local exception to API12; every member's XML documentation names the PowerSharp API to migrate to; PowerSharp exceptions propagate unchanged.

### 3.3 Mapping data

```json
{
  "schemaVersion": "1.0",
  "notice": "Product names such as Aspose and Aspose.Slides appear here only to identify features for migration. PowerSharp is not affiliated with, endorsed by or sponsored by Aspose.",
  "entries": [
    { "namespace": "Aspose.Slides.Charts", "type": "Charts.IChartSeries",
      "kind": "type", "typeKind": "interface",
      "powerSharp": "`ChartSeries`", "status": "mapped",
      "requirements": ["FR-CHM-040..049"], "chapter": "16", "priority": "P0",
      "notes": "Group-level values exposed read-only through `Group`", "facade": false }
  ]
}
```

Fields of an entry (all required; the JSON schema is `schemas/compat/api-map.schema.json`): `namespace` is the full CLR namespace of the inventoried type; `type` is its name relative to `Aspose.Slides` as the research catalog and the coverage matrices spell it (nested types with `+`, generic types with the catalog's arity notation); `kind` is the constant `"type"` because `api-map.json` holds types only and members are in `member-map.json`; `typeKind` is the catalog's kind (`class`, `static class`, `interface`, `enum`, `delegate`, `struct` or `type`); `powerSharp`, `requirements`, `priority` and `notes` are the cells of the coverage row (Markdown kept verbatim; `requirements` split into IDs and ranges in row order); `chapter` is the two-digit chapter whose section 11 holds the row; `facade` is true when the type is in the facade scope. The file also carries a top-level `notice` (FR-CMP-027). `status` is one of `mapped`, `partial`, `outOfScope`, `notApplicable`. A separate hand-curated `member-map.json` maps the most-used members to PowerSharp members, operations or recipe links; its field list is open question 7.

### 3.4 Out-of-scope register

| Item | Inventory evidence | Reason | Alternative | Behaviour when requested |
|---|---|---|---|---|
| SWF export | `Export.SwfOptions`, `Export.ISwfOptions`, `SaveFormat.Swf` | Flash Player reached end of life on 31 December 2020 and browsers removed it; no current consumer plays SWF | HTML5 export with animations and transitions, animated GIF and frame sequences ([30](30-web-exports.md)), PDF ([27](27-pdf-export.md)) | No SWF member in `DocumentFormat`; saving to `.swf` throws `UnsupportedFormatException`; operations and tools return `PSA3701` |
| Licensing APIs | `License`, `ILicense` | PowerSharp is MIT-licensed: no license keys, activation, evaluation limits or watermarks | None needed | No such types; tier 2 MAY add no-op shims (FR-CMP-067) |
| Metering APIs | `Metered`, `IMetered` | No usage metering and no network access from library code (C3) | Hosts that need usage accounting read the `Meter("PowerSharp")` counters | No such types; tier 2 MAY add no-op shims |
| Build-version constants | `BuildVersionInfo` | Duplicates standard assembly metadata, and constant fields compile into callers and go stale | `AssemblyInformationalVersionAttribute` (SemVer with source revision) and `AssemblyName.Version` | No dedicated type |
| Live map geodata | Map chart types of the chart catalog | Creating or re-gridding map charts needs boundary data from an online service that PowerSharp cannot call or license | Map charts load, save and render from their cached geography; new regions need caller-supplied geometry ([16](16-charts-model-data.md)) | `FeatureNotSupportedException`; operations return `PSA3702` |
| Vendor AI clients | `AI.OpenAIWebClient`, `AI.OpenAICompatibleWebClient`, `AI.AsposeAIWebClient` | Provider neutrality (ADR-0007), no network code in the library | Any `IChatClient`: vendor adapters and local models ([39](39-ai-services-mcp.md)); MCP hosts can also drive the deterministic tools with their own model through the MCP prompts. The agent server application of [41](41-agent-host-web-app.md) may contain a generic client for the OpenAI-compatible chat-completions format with no default endpoint (D-110); it is part of that application, not of any package | Not present |
| PowerPoint 95 write | `LoadFormat.Ppt95` | Obsolete format without a public specification and without current consumers; reading is P3 ([00](00-overview.md) §5) | PPT 97–2003 ([22](22-ppt-binary-io.md)) or PPTX | No save format; loading raises `UnsupportedFormatException` unless the P3 reader exists |
| Xamarin-specific resources | Xamarin.Forms templates and assets among the embedded resources | Xamarin support ended on 1 May 2024 | XAML output for WPF, WinUI and .NET MAUI apps without project templates ([30](30-web-exports.md)) | Not generated |
| Product non-goals | [00](00-overview.md) §3 | A full manual editor UI and a player UI (the agent web app of [41](41-agent-host-web-app.md) is a separate deliverable and no library package depends on it), PowerPoint automation, media transcoding, running VBA or ActiveX, pre-.NET 10 targets, `System.Drawing` in the public API | Documented per item in the register | Not present |

## 4. Functional requirements

### 4.1 Out-of-scope behaviour

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CMP-001 | The out-of-scope register MUST be one data file (`docs/out-of-scope/register.json`) that generates `docs/out-of-scope.md` and the alternative texts used by exceptions and operation errors, so docs and runtime cannot disagree. | P1 | M7 | C |
| FR-CMP-002 | `DocumentFormat` MUST NOT define SWF or PowerPoint 95 save formats, and saving to a path with the `.swf` extension MUST throw `UnsupportedFormatException` naming HTML5, animated GIF and PDF as alternatives. | P1 | M6 | U |
| FR-CMP-003 | Saving as PowerPoint 95 MUST NOT be possible, and loading a PowerPoint 95 file MUST throw `UnsupportedFormatException` unless the P3 reader of [22](22-ppt-binary-io.md) is present. | P1 | M5 | U |
| FR-CMP-004 | PowerSharp MUST NOT contain license-key, activation, evaluation-limit, watermark or metering code. | P0 | M7 | A |
| FR-CMP-005 | Library code MUST NOT contact any license, activation or metering service. | P0 | M0 | C |
| FR-CMP-006 | Every assembly MUST carry `AssemblyInformationalVersionAttribute` with the SemVer 2.0.0 version and source revision, and PowerSharp MUST NOT expose version constants as public `const` fields. | P1 | M7 | U |
| FR-CMP-007 | The `ActivitySource` and `Meter` named `PowerSharp` MUST be created with the informational version, so hosts can report it. | P2 | M7 | U |
| FR-CMP-008 | Map charts with cached geography MUST load, save and render from the cache, and any request that needs new geodata MUST throw `FeatureNotSupportedException` naming caller-supplied geometry as the alternative. | P1 | M4 | U |
| FR-CMP-009 | PowerSharp packages MUST NOT ship vendor AI clients (the application-level generic client of [41](41-agent-host-web-app.md) FR-AGT-359 is not part of any package), and the documentation MUST show vendor `IChatClient` adapters, local models and the MCP prompts that let a client's own model drive the tools as the alternatives. | P0 | M6 | A |
| FR-CMP-010 | XAML export MUST NOT generate Xamarin project templates, and the documentation MUST show how to embed XAML output in WPF apps and how to show slides in .NET MAUI and WinUI apps, which cannot load the WPF dialect that the export writes (D-077). | P2 | M6 | M |
| FR-CMP-011 | Exceptions raised for out-of-scope requests MUST include the register's alternatives in their message. | P1 | M6 | U |

### 4.2 Migration documentation (tier 0)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CMP-020 | A generator MUST build `docs/migration/aspose-slides/api-map.json` from the research catalog (`api-surface.json`) and the feature coverage matrices of all spec chapters, with one entry per inventoried type giving the PowerSharp equivalent, requirement IDs, priority, chapter, status and notes. | P1 | M7 | U |
| FR-CMP-021 | `status` MUST be `outOfScope` when the coverage row's equivalent says "Out of scope", `notApplicable` when the row says the type has no counterpart by design, `partial` when its notes say so, and `mapped` otherwise (the exact phrases the generator recognizes are open question 9). | P1 | M7 | U |
| FR-CMP-022 | The generator MUST fail when a catalog type has no coverage row or a coverage row names a type absent from the catalog. | P1 | M7 | C |
| FR-CMP-023 | Per-namespace Markdown pages MUST be generated from the JSON under `docs/migration/aspose-slides/`: one page per inventoried namespace, named `Core.md` for the root namespace `Aspose.Slides` and `<Namespace>.md` for every other namespace with the `Aspose.Slides.` prefix removed (for example `Charts.md` and `DOM.Ole.md`), plus a generated `README.md` index in the same folder that lists each namespace with its page, type count and counts per `status`, and states the notice of FR-CMP-027. | P1 | M7 | C |
| FR-CMP-024 | A hand-curated `member-map.json` MUST map at least the 300 members selected by FR-CMP-050 to a PowerSharp member, an operation or a recipe link. | P2 | M7 | M |
| FR-CMP-025 | The concept guide MUST explain sealed classes without interface-per-class, `Length`, `Angle` and `Ratio`, declared versus effective values, options records, exporters and importers as extension methods, collections with mutation methods, the absence of license setup, `System.Drawing` replacements, exceptions and diagnostics, threading and async I/O. | P1 | M7 | M |
| FR-CMP-026 | Task recipes (load, save and convert; thumbnails; iterating shapes; replacing text; adding tables, charts and pictures; PDF export with options; encryption; merging decks; PDF, HTML and Excel import; agent operations) MUST be written by the team against PowerSharp's API, and any Aspose.Slides code shown MUST be written by the team, never copied. | P1 | M7 | M |
| FR-CMP-027 | Generated migration material MUST state that product names are used only to identify features for migration and that PowerSharp is not affiliated with Aspose, and MUST NOT be published before counsel's review (FR-GEN-006). | P0 | M7 | M |
| FR-CMP-028 | Enhancement: the mapping MUST also be generated as `docs/migration/aspose-slides/llms-migration.txt`, a compact text form for coding agents, linked from `llms.txt` ([38](38-ai-agent-interface.md) §11). | P2 | M7 | C |
| FR-CMP-029 | `api-map.json` and `member-map.json` MUST have published JSON schemas and deterministic ordering (by namespace, type, member). | P1 | M7 | U |

### 4.3 Legal gate

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CMP-040 | Tier 1, 2 or 3 code MUST NOT be merged to the main branch or published before the decision log records counsel's approval for that tier, in addition to the review required by FR-GEN-006. | P0 | M7 | M |
| FR-CMP-041 | The release workflow MUST refuse to pack `PowerSharp.Compat.AsposeSlides` and `PowerSharp.Migration.Analyzers` unless their decision entries are recorded as approved. | P0 | M7 | C |
| FR-CMP-042 | Facade and analyzer code MUST be written from the PowerSharp spec and the names and signatures in the research catalog only (ADR-0006), without consulting Aspose binaries, documentation or samples. | P0 | M7 | M |
| FR-CMP-043 | No PowerSharp package except the facade itself MAY reference the facade or the analyzers, and neither MAY be part of `PowerSharp.All`. | P0 | M7 | C |
| FR-CMP-044 | Package metadata and documentation MUST use "Aspose" only descriptively and MUST state non-affiliation. | P0 | M7 | M |

### 4.4 Facade scope selection

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CMP-050 | The owner MUST select the tier 2 scope and the curated member list from the research catalog, optionally informed by aggregate usage counts from public open-source code, and record it in `docs/migration/facade-scope.md`. | P3 | M7 | M |
| FR-CMP-051 | The initial facade scope SHOULD cover presentation load, save and dispose; slide navigation and cloning; shape enumeration with name, bounds and alternative text; text frames, paragraphs and runs with basic formatting; table cell text; adding and replacing pictures; slide thumbnails; PDF and HTML export with common options; and text find-and-replace. | P3 | M7 | M |
| FR-CMP-052 | Usage counts MUST come only from publicly available user code, MUST be stored as aggregate counts per member, and MUST NOT use Aspose documentation or samples. | P3 | M7 | M |

### 4.5 Facade adapters (tier 2)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CMP-060 | The facade MUST be the separate optional package `PowerSharp.Compat.AsposeSlides` with the namespace `PowerSharp.Compat.AsposeSlides`, never `Aspose.*`, referencing only `PowerSharp.Conversion` and its dependencies. | P3 | M7 | A |
| FR-CMP-061 | The facade MUST contain only the scope recorded under FR-CMP-050. | P3 | M7 | A |
| FR-CMP-062 | Facade types MUST be thin adapters that hold a PowerSharp object, forward to the PowerSharp API or the operations engine, keep no independent document state, and expose the wrapped object through an `Inner` property. | P3 | M7 | U |
| FR-CMP-063 | Facade members taking or returning `float` points MUST convert through `Length` with the rounding to EMU documented in each member. | P3 | M7 | U |
| FR-CMP-064 | The facade MAY expose `System.Drawing.Color`, `PointF`, `SizeF` and `RectangleF` from `System.Drawing.Primitives` as an exception to API12 limited to this package, and MUST NOT reference `System.Drawing.Common`. | P3 | M7 | C |
| FR-CMP-065 | Every facade member's XML documentation MUST name the PowerSharp API to migrate to and describe any behaviour difference. | P3 | M7 | A |
| FR-CMP-066 | Members included only so migrated code compiles and that cannot work MUST throw `NotSupportedException` with the register's alternative and MUST carry `[Obsolete]` with diagnostic ID `PSCMP001`. | P3 | M7 | U |
| FR-CMP-067 | The facade MAY include licensing and metering shims (`License.SetLicense`, `Metered.SetMeteredKey`) that do nothing, carry `[Obsolete]` with diagnostic ID `PSCMP002`, and report licensed. | P3 | M7 | U |
| FR-CMP-068 | PowerSharp exceptions MUST propagate unchanged through the facade, and the migration guide MUST map Aspose.Slides exception names to them. | P3 | M7 | U |
| FR-CMP-069 | Facade collections MUST be live views over PowerSharp collections, with indexers and `Add`, `Insert`, `Remove` and `Clear` forwarding to PowerSharp mutation methods. | P3 | M7 | U |
| FR-CMP-070 | Facade enums for formats and options MUST map to PowerSharp formats, exporters and options records through explicit tables, and unmapped values MUST behave as FR-CMP-066 specifies. | P3 | M7 | U |
| FR-CMP-071 | The facade MUST be NativeAOT- and trim-compatible with zero warnings. | P3 | M7 | C |
| FR-CMP-072 | The facade's public API MUST be baselined with PublicApiAnalyzers and versioned with PowerSharp. | P3 | M7 | C |
| FR-CMP-073 | A namespace-identical shim (tier 3) MUST NOT be built unless counsel approves it in writing. | P3 | M7 | M |

### 4.6 Migration analyzers (tier 1)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CMP-080 | Enhancement: `PowerSharp.Migration.Analyzers` MUST report each use of a catalogued Aspose.Slides type or member in user code with diagnostic `PSMIG001`, naming the mapped PowerSharp API or recipe from the member map. | P2 | M7 | U |
| FR-CMP-081 | Enhancement: code fixes MUST rewrite simple mapped uses (loading, saving, format enums, common properties) to PowerSharp code and annotate the rest with a comment linking the matching recipe. | P3 | M7 | U |
| FR-CMP-082 | The analyzers MUST identify symbols by fully qualified name only, MUST NOT require Aspose assemblies, and MUST ship as a build-time-only package. | P2 | M7 | U |
| FR-CMP-083 | The analyzers MUST embed the member map generated at build time from `member-map.json`. | P2 | M7 | U |
| FR-CMP-084 | Enhancement: a `PSMIG002` diagnostic MUST flag licensing and metering calls as removable, with a code fix that deletes them. | P2 | M7 | U |

## 5. Serialization mapping

Not applicable: this chapter defines no document format. The mapping file format is described in section 3.3 and validated by its schema (FR-CMP-029).

## 6. Behaviour and algorithms

### 6.1 Mapping generation

1. Read `api-surface.json` and list every public type with its namespace, kind and members.
2. Parse the section 11 tables of every chapter: each first-column entry (comma-separated types allowed) yields the PowerSharp equivalent, requirement IDs, priority and notes of that row.
3. Join catalog types with coverage rows. A type without a row, or a row without a catalog type, fails the run (FR-CMP-022).
4. Derive `status` by FR-CMP-021 and `facade` from `docs/migration/facade-scope.md`.
5. Join `member-map.json` entries to their types.
6. Write the JSON sorted by namespace, type and member, the Markdown pages, and `llms-migration.txt`, each with the notice of FR-CMP-027.

### 6.2 Out-of-scope requests

Format dispatch (entry points, `PowerSharp.Conversion`, the CLI, AI tools and the MCP server) looks requested formats and features up in the register before failing. A match produces `UnsupportedFormatException` or `FeatureNotSupportedException` for API callers, and `PSA3701` or `PSA3702` with the alternatives for operations and tools. Unknown values that are not in the register keep the generic errors of their chapters.

## 7. Rendering rules

Not applicable: nothing in this chapter renders.

## 8. Errors, limits and security

| Code | Meaning | Hint |
|---|---|---|
| PSA3701 | Requested format or feature is out of scope | Lists the register's alternatives, for example `html5`, `gif` or `pdf` instead of `swf` |
| PSA3702 | Map-chart change needs geodata PowerSharp cannot obtain | Supply region geometry through the chart APIs of [16](16-charts-model-data.md) or keep the cached data |
| PSCMP001 | Facade member exists only for compilation and throws | Names the PowerSharp API or recipe |
| PSCMP002 | Licensing or metering call is a no-op | Remove the call |
| PSMIG001 | Aspose.Slides API use detected | Names the PowerSharp equivalent |
| PSMIG002 | Licensing or metering call detected | Remove the call |

Security and legal considerations: the facade and analyzers handle no untrusted input beyond what PowerSharp handles. The main risks are legal (copyright in API structure, EULA terms, trademarks), which the tiers and the gate of section 4.3 address.

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-CMP-001 | Facade calls MUST add at most 5% to the run time of the migration samples compared with direct PowerSharp calls. | P3 | M7 | B |
| NFR-CMP-002 | The facade package MUST be at most 1 MB. | P3 | M7 | B |
| NFR-CMP-003 | The migration analyzers MUST add at most 5% to the build time of a 100-file project. | P2 | M7 | B |
| NFR-CMP-004 | The mapping generator MUST finish in at most 10 seconds on R1 ([35](35-nfr-performance.md)). | P2 | M7 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-CMP-001 | Generator tests MUST use a fixture catalog and fixture chapters to cover joins, status derivation, missing and extra rows, and deterministic output. | P1 | M7 | U |
| TR-CMP-002 | CI MUST run the generator on the real spec and fail on any finding of FR-CMP-022. | P1 | M7 | C |
| TR-CMP-003 | Tests MUST assert the behaviour of every register item: `.swf` saves, PowerPoint 95 load and save, map-chart geodata requests, and operation and tool errors `PSA3701` and `PSA3702`. | P1 | M7 | U |
| TR-CMP-004 | An architecture test MUST fail if any PowerSharp assembly other than the facade defines types for licensing, activation or metering, or public version constants. | P0 | M7 | U |
| TR-CMP-005 | Team-written migration samples in the facade's style MUST compile against the facade and produce output identical to equivalent direct PowerSharp programs. | P3 | M7 | U |
| TR-CMP-006 | Analyzer tests MUST cover detection, the reported mapping, code fixes and the no-reference-required rule. | P2 | M7 | U |
| TR-CMP-007 | A documentation check MUST verify the non-affiliation notice on every generated migration page. | P0 | M7 | C |
| TR-CMP-008 | A dry run of the release workflow MUST show that packing the facade and analyzers fails while their decisions are pending. | P0 | M7 | C |

Epic exit criteria: the register drives docs and runtime behaviour; the mapping covers 100% of the catalog; the migration guide and recipes are reviewed by counsel; tiers 1 and 2 are either delivered after approval or explicitly deferred in the decision log.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `BuildVersionInfo` | Out of scope: `AssemblyInformationalVersionAttribute` and `AssemblyName.Version` | FR-CMP-006, FR-CMP-007 | P3 | No version constants; see the register |
| `ILicense`, `License` | Out of scope: PowerSharp is MIT-licensed and needs no license setup | FR-CMP-004, FR-CMP-005, FR-CMP-067 | P3 | Optional no-op shims in the tier 2 facade only |
| `IMetered`, `Metered` | Out of scope: no metering; hosts may use `Meter("PowerSharp")` counters | FR-CMP-004, FR-CMP-005, FR-CMP-067 | P3 | Optional no-op shims in the tier 2 facade only |
| `Export.ISwfOptions`, `Export.SwfOptions` | Out of scope: SWF export; use HTML5, animated GIF or PDF export | FR-CMP-002, FR-CMP-011 | P3 | Requests fail with `UnsupportedFormatException` or `PSA3701` |

## 12. AI surface

This chapter adds no `DeckView` field, ref step or operation. It defines how the agent surface answers requests for out-of-scope capabilities, and the machine-readable migration data for coding agents.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CMP-090 | Operations and AI tools asked for an out-of-scope format or feature (for example `export_presentation` with format `swf`) MUST fail with `PSA3701`, whose `hint` and `expected` list the register's alternatives. | P1 | M6 | U |
| FR-CMP-091 | Map-chart operations that need new geodata MUST fail with `PSA3702`. | P2 | M6 | U |
| FR-CMP-092 | Enhancement: `llms-migration.txt` and `api-map.json` MUST be listed in the agent documentation so that coding agents can migrate Aspose.Slides code with the mapping instead of guessing. | P2 | M7 | C |

## 13. Open questions

1. Whether tier 2 (the facade) is wanted at all, given the legal review. Default: tier 0 and tier 1 only. Owner decides with counsel. Tracked as D-098.
2. Whether the no-op licensing shims of FR-CMP-067 are acceptable. Default: omitted unless counsel approves. Counsel decides. Tracked as D-126.
3. Source of usage counts for the facade scope (public code search, owner-provided customer data, or none). Default: none; owner picks the scope by judgment. Owner decides. Tracked as D-099.
4. Wording of the non-affiliation notice and descriptive trademark use. Default: a short notice drafted by the team. Counsel decides. Tracked as D-127.
5. Whether PowerPoint 95 read stays P3 or is dropped. Default: P3 as in [00](00-overview.md) §5. Owner decides. Tracked as D-100.
6. Interface for caller-supplied map geometry. Default: defined by E16. Epic decides.
7. Field list of `member-map.json` (FR-CMP-024, FR-CMP-029). Proposed: the schema `schemas/compat/member-map.schema.json`, whose entries have `namespace`, `type` (which must name an `api-map.json` entry), `member` (the catalog name, `.ctor` for constructors), `memberKind` (`constructor`, `method`, `property`, `event`, `field`), optional `signature` (overload selector in catalog notation), `target` (a PowerSharp member, operation name or recipe anchor), `targetKind` (`member`, `operation`, `recipe`), optional `link` and `notes`, plus the top-level `schemaVersion` and `notice`. Decides: E37.
8. Format of `docs/migration/facade-scope.md` (FR-CMP-050), which the owner writes and the generator reads. The generator currently has no specified format and treats every backticked token that names a catalog type (relative to `Aspose.Slides`) as in tier 2 scope, ignoring other tokens and treating a missing file as an empty scope. Decide whether to keep that rule or fix a structure (for example a table of type, tier and reason, one row per type) that the generator validates and that records the 300-member curated list of FR-CMP-050. Decides: E37.
9. Wording conventions for `status` (FR-CMP-021). The generator reads the coverage row text: `outOfScope` when the equivalent starts with "Out of scope"; `notApplicable` when it starts with "Not applicable", "No counterpart", "No equivalent" or "n/a"; `partial` when the notes contain the word "partial"; otherwise `mapped`. Decide the exact phrases (including how a row says "no counterpart by design" and which word marks a partial equivalent) and add them to the chapter template of docs/spec/README.md, so that authors of section 11 tables and the generator agree. Decides: E37.
10. Register data, found by T37.01.01. The register adds ids, request keys (swf, ppt95 and map-chart-geodata, which T37.01.02 may rename), requirement links and split alternatives to the §3.4 table, and the page gains a Requirements column. The PowerPoint 95 row names no PSA code, though FR-CMP-090 suggests PSA3701 for a request through operations. FR-CMP-001 is M7 while S37.01 is M6.
11. Alternatives table, found by T37.01.02. §3.4 and FR-CMP-011 do not say which code an out-of-scope exception carries; the register's operation code is used when it has one (PSA3701, PSA3702), otherwise the format's existing code. FR-CMP-002 covers only saving .swf, so loading .swf keeps the generic error. Operation errors and the map-chart geodata refusal wait for their operations (T37.01.03, T37.01.04).
12. Out-of-scope behaviour and errors, found by T37.01.03 and T37.01.04. Presentation.Load on a .ppt still stops at PptFormat.Read's not-implemented error, so PowerPoint 95 detection is reached only through PptReader.Open until E22 wires the reader. The register gives ppt95 no operation code although FR-CMP-090 asks for PSA3701; OutOfScopeErrors defaults to PSA3701 while API exceptions keep PSA3102, PSA2102 and PS2218 on load. The ppt95 alternatives read as save targets even on a load. No export or map-chart operation exists yet to call the factory.
