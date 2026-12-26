# 05. Diagnostics, limits, cancellation and resource loading

Status: Draft 0.1 · Area code: DIA · Epic: [E05](../backlog/E05-diagnostics-limits-resources.md) · Depends on: [00](00-overview.md), [01](01-architecture.md), [04](04-core-primitives.md)

## 1. Scope

The cross-cutting services every reader, writer, renderer, exporter and agent operation uses to report problems, stay within resource bounds, stop on request, report progress and fetch content from outside the document.

In scope:

- **Diagnostics:** the `Diagnostic` record, severities, categories and locations; `IDiagnosticsSink` and the built-in sinks; the reporter that applies suppression, severity overrides, de-duplication, flood control and abort; `DiagnosticsOptions`; diagnostics as OpenTelemetry span events and metrics; the optional `Microsoft.Extensions.Logging` bridge; the SARIF mapping used by chapter 40 and the CLI.
- **Code registry for all chapters:** the `PS`/`PSA`/`PSL` code format, block allocation, the machine-readable registry, generated constants, and the generated error-code catalog for people and agents.
- **Exceptions and codes:** every exception from spec 01 §10 carries a registered code.
- **Resource limits:** `ResourceLimits`, the presets `Untrusted`, `Server` and `TrustedDesktop`, the limit catalog (each limit, its default per preset, the action on exceeding it, and the chapter that enforces it), budget tracking, the memory-budgeted buffer pool, time budgets, depth guards and limit-checked streams.
- **Cancellation and progress:** `CancellationToken` conventions, checkpoints, latency, state after cancellation, atomic saves to paths, `ProgressInfo` and the reporting rules.
- **Resource resolution:** `IResourceResolver`, requests and results, built-in resolvers (deny-all default, sandboxed file system, in-memory, callback, chain), data URIs, caching, limits, security rules, and the linked-resource save policy.
- **Source and stream access:** behaviour of `SourceAccess` for files and streams, spooling of non-seekable input, source-change detection, and `StreamAccess` for APIs that add media from caller streams.
- **AI surface:** diagnostics in operation results and `DeckView`, operation error codes for limits, cancellation and resources, and lint rules about external links.

Out of scope:

- The blob store itself and `BlobStoreOptions` fields ([01](01-architecture.md#65-blob-store)); this chapter specifies how sources and streams feed it.
- Enforcement points inside each parser: the owning chapters enforce the limits listed in §8.1 with the helpers defined here ([06](06-packaging.md) for containers and XML, [14](14-pictures-imaging.md) for images, and so on).
- Font lookup (`IFontProvider`, [12](12-fonts-text-layout.md)). Fonts are never fetched through `IResourceResolver`.
- Hyperlinks: never fetched by PowerSharp.
- Document inspection and sanitization (removing external links, hidden data, macros) and SARIF lint output: chapter 40.

## 2. Normative references

| Reference | Used for |
|---|---|
| OpenTelemetry Specification (latest release), trace API (span events) and metrics API; OpenTelemetry semantic conventions (latest), `exception` and general attributes | Diagnostics as span events and counters |
| OASIS SARIF 2.1.0 (2020) | Mapping of `Diagnostic` to SARIF `result` objects |
| RFC 3986 (URI), RFC 3987 (IRI) | Resource targets and base-URI resolution |
| RFC 8089 (2017) | `file` URI scheme |
| RFC 2397 | `data` URI scheme |
| ECMA-376-2:2021 (5th edition), relationship `TargetMode="External"` | Sources of linked resources in OOXML |
| OASIS ODF 1.3 (2021) Part 3, `xlink:href` | Sources of linked resources in ODF |
| RFC 9110 (2022), HTTP semantics | Guidance for caller-written HTTP resolvers only; PowerSharp contains no HTTP client |
| JSON Schema 2020-12 | Schema of the code registry and the agent code catalog |
| Unicode 17.0, Unicode Standard Annex #9 (bidi controls) | Escaping of document text inside diagnostic messages |

## 3. Concepts and model

### 3.1 Diagnostics

A diagnostic is a recoverable problem or noteworthy event: content repaired, dropped, approximated, clamped or not supported. Fatal problems are exceptions (spec 01 §10), and each exception also carries a code. Diagnostics go to one `IDiagnosticsSink` per operation, through a reporter that the operation creates from `DiagnosticsOptions`.

```csharp
namespace PowerSharp.Primitives.Diagnostics;

public readonly record struct DiagnosticCode : IComparable<DiagnosticCode>, ISpanParsable<DiagnosticCode>
{
    public string Value { get; }                       // "PS0411", "PSA0401", "PSL3801"
    public DiagnosticCodeKind Kind { get; }            // Diagnostic (PS), OperationError (PSA), LintRule (PSL)
    public int Block { get; }                          // NN: owning chapter, or an overflow block 42–99
    public int Number { get; }                         // xx: 01–99
    public static DiagnosticCode Parse(string value);
    public static bool TryParse(ReadOnlySpan<char> value, out DiagnosticCode code);
}
public enum DiagnosticCodeKind { Diagnostic, OperationError, LintRule }
public enum DiagnosticSeverity { Info = 1, Warning = 2, Error = 3 }
public enum DiagnosticCategory
{
    SourceCorruption, DataLoss, MajorFormattingLoss, MinorFormattingLoss, Compatibility, UnexpectedContent,
    NotImplemented, KnownIssue, Security, Limits, Signature, Obsolete, Performance,
}

public sealed record Diagnostic
{
    public required DiagnosticCode Code { get; init; }
    public required DiagnosticSeverity Severity { get; init; }
    public required DiagnosticCategory Category { get; init; }
    public required string Message { get; init; }                 // English, from the registry template, invariant formatting
    public DiagnosticLocation? Location { get; init; }
    public ImmutableArray<KeyValuePair<string, string>> Arguments { get; init; } // template arguments as invariant strings
    public string? ElementRef { get; init; }                       // canonical ref (38 §4) when the element is known
    public int Occurrences { get; init; } = 1;                     // > 1 for summaries
}
public sealed record DiagnosticLocation(
    string? PartName = null, long? ByteOffset = null, int? Line = null, int? Column = null,
    string? XmlPath = null, string? RecordPath = null, int? SlideIndex = null, int? PageIndex = null);

public interface IDiagnosticsSink
{
    DiagnosticAction Report(Diagnostic diagnostic);                // called on the worker thread
    bool IsEnabled(DiagnosticSeverity severity) => true;           // lets callers skip building messages
}
public enum DiagnosticAction { Continue, Abort }

public static class DiagnosticsSinks
{
    public static IDiagnosticsSink Null { get; }
    public static IDiagnosticsSink Callback(Func<Diagnostic, DiagnosticAction> callback);
    public static IDiagnosticsSink Filter(IDiagnosticsSink inner, DiagnosticSeverity minimum, IEnumerable<DiagnosticCode>? exclude = null);
    public static IDiagnosticsSink Composite(params IDiagnosticsSink[] sinks);
    public static IDiagnosticsSink Escalating(IDiagnosticsSink inner, DiagnosticSeverity abortAt);
    public static IDiagnosticsSink TextWriter(TextWriter writer);  // one line per diagnostic, for the CLI
}
public sealed class CollectingDiagnosticsSink : IDiagnosticsSink   // thread-safe, bounded
{
    public CollectingDiagnosticsSink(int maxCount = 10_000);
    public IReadOnlyList<Diagnostic> Diagnostics { get; }          // snapshot in report order
    public DiagnosticSummary Summarize();
}
public sealed record DiagnosticSummary(IReadOnlyList<DiagnosticSummaryEntry> Entries, int Dropped);
public sealed record DiagnosticSummaryEntry(DiagnosticCode Code, DiagnosticSeverity Severity, int Count, Diagnostic First);

public sealed record DiagnosticsOptions
{
    public IDiagnosticsSink Sink { get; init; } = DiagnosticsSinks.Null;
    public DiagnosticSeverity MinimumSeverity { get; init; } = DiagnosticSeverity.Info;
    public int MaxPerCode { get; init; } = 100;                    // then one PS0501 summary at the end of the operation
    public int MaxTotal { get; init; } = 10_000;                   // then PS0502 and silence
    public IReadOnlySet<DiagnosticCode> Suppressed { get; init; }  // empty by default
    public IReadOnlyDictionary<DiagnosticCode, DiagnosticSeverity> SeverityOverrides { get; init; }
    public DiagnosticSeverity? AbortAt { get; init; }              // abort when a diagnostic at or above this severity is reported
    public bool EmitTelemetry { get; init; } = true;
    public bool IncludeMessagesInTelemetry { get; init; }          // false: code, severity, category and part only
    public void Validate();
}
public sealed class DiagnosticAbortedException : PowerSharpException { public Diagnostic Diagnostic { get; } }
```

### 3.2 Codes and the registry

- Format: `PS` (diagnostic), `PSA` (operation error) or `PSL` (lint rule), followed by four digits `NNxx`. `NN` is the owning chapter (00–41) or an overflow block (42–99) assigned by the lead; `xx` is 01–99. `xx = 00` is never used.
- Allocated outside this chapter: PS0101 and PS0102 (chapter 01), PS0902 (chapter 09), PSA3801–PSA3806 and PSL3801–PSL3829 (chapter 38), PS04xx and PSA04xx (chapter 04), PS06xx, PSA06xx and PSL06xx (chapter 06), PSA4101–PSA4114 (chapter 41). Each chapter allocates inside its own block.
- Codes are never reused or renumbered. A code that is no longer raised stays in the registry with status `retired`.
- The registry is one JSON file, `eng/diagnostics/registry.json`, validated against `eng/diagnostics/registry.schema.json`. A build-time tool generates per-assembly descriptor classes, the human catalog `docs/reference/codes.md` and the agent catalog `codes.json` embedded in the `PowerSharp` package (§5).

```csharp
namespace PowerSharp.Primitives.Diagnostics;

public sealed record DiagnosticDescriptor(
    DiagnosticCode Code, string Name, DiagnosticSeverity DefaultSeverity, DiagnosticCategory Category,
    CompositeFormatTemplate MessageTemplate, string HelpAnchor);
// Generated per assembly, for example in PowerSharp.Primitives:
internal static partial class DiagnosticDescriptors
{
    public static DiagnosticDescriptor ValueClamped { get; } // PS0411, made at the first use (NFR-NFR-134)
    public static DiagnosticDescriptor LimitExceeded { get; } // PS0511, made at the first use (NFR-NFR-134)
}
```

### 3.3 Resource limits

```csharp
namespace PowerSharp.Primitives.Limits;

public sealed record ResourceLimits
{
    public static ResourceLimits Untrusted { get; }       // documents from unknown parties, agents and MCP clients
    public static ResourceLimits Server { get; }          // default: batch conversion of business documents
    public static ResourceLimits TrustedDesktop { get; }  // local files of the user
    // One init property per limit in §8.1, for example:
    public long MaxInputBytes { get; init; }
    public long MaxEntryUncompressedBytes { get; init; }
    public double MaxCompressionRatio { get; init; }
    public int MaxXmlDepth { get; init; }
    public long MaxImagePixels { get; init; }
    public long MemoryBudgetBytes { get; init; }
    public TimeSpan? MaxDuration { get; init; }
    public IReadOnlyDictionary<LimitId, LimitAction> ActionOverrides { get; init; }
    public long Get(LimitId id);                          // uniform access for tooling and diagnostics
    public void Validate();
}
public readonly record struct LimitId(string Name);       // "MaxImagePixels"; constants in LimitIds
public enum LimitAction { Fail, Clamp }

public sealed class ResourceBudget                       // one per operation; thread-safe
{
    public ResourceBudget(ResourceLimits limits, DiagnosticsReporter diagnostics, CancellationToken cancellation);
    public ResourceLimits Limits { get; }
    public CancellationToken Cancellation { get; }        // caller token linked with MaxDuration
    public LimitDecision Check(LimitId id, long observed, DiagnosticLocation? location = null);   // per-item limits
    public void Charge(LimitId id, long amount, DiagnosticLocation? location = null);             // cumulative limits
    public void Release(LimitId id, long amount);
    public DepthScope EnterDepth(LimitId id);             // disposable depth counter
    public BudgetedBufferPool Buffers { get; }            // MemoryBudgetBytes
}
public enum LimitDecision { WithinLimit, Clamp }          // Fail throws ResourceLimitExceededException
```

### 3.4 Cancellation and progress

```csharp
namespace PowerSharp.Primitives.Progress;

public readonly record struct ProgressInfo(
    ProgressPhase Phase, double Fraction, long Completed, long? Total, ProgressUnit Unit,
    string? CurrentItem = null, int? SlideIndex = null);    // CurrentItem: part name or file name, never document text
public enum ProgressPhase { Opening, Decrypting, Reading, Resolving, Writing, Compressing, Rendering, Exporting, Encrypting, Signing, Applying, Importing, Linting }    // Linting: checking what was changed or built, before it is returned
public enum ProgressUnit { Bytes, Parts, Slides, Pages, Operations, Items }

public sealed class ProgressReporter                      // internal helper, public for format implementers (Advanced)
{
    public ProgressReporter(IProgress<ProgressInfo>? sink, TimeProvider time);
    public ProgressScope BeginPhase(ProgressPhase phase, double weight, long? total, ProgressUnit unit);
    public void Complete();
}
public sealed class ProgressScope : IDisposable           // one phase; a nested weight is a share of its parent's span
{
    public ProgressPhase Phase { get; }
    public long? Total { get; }
    public ProgressUnit Unit { get; }
    public long Completed { get; }
    public ProgressScope BeginPhase(ProgressPhase phase, double weight, long? total, ProgressUnit unit);
    public void Advance(long delta = 1, string? currentItem = null, int? slideIndex = null);
    public void SetCompleted(long completed, string? currentItem = null, int? slideIndex = null);
    public void Complete();                               // reports the phase done; Dispose alone never reports
    public void Dispose();
}
public struct CancellationCheckpoint                      // amortized token checks in hot loops
{
    public CancellationCheckpoint(CancellationToken token, int interval = 1024);
    public void Tick();                                   // checks the token every `interval` ticks
    public void Check();                                  // checks now
}
public static class ProgressAdapters
{
    public static IProgress<ProgressInfo> FromPercent(Action<double> percentCallback);   // 0–100, monotonic
}
```

### 3.5 Resource resolution

```csharp
namespace PowerSharp.Primitives.Resources;

public interface IResourceResolver                        // implementations must be thread-safe
{
    ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken);
}
public sealed record ResourceRequest(
    ResourceKind Kind, ResourcePurpose Purpose, string Target, Uri? ResolvedUri, Uri? BaseUri,
    string? SourcePartName, string? RelationshipId, string? OwnerRef,
    IReadOnlyList<string> AcceptedMediaTypes, long MaxBytes);
public enum ResourceKind { Image, Audio, Video, OleObject, Workbook, SvgImage, Stylesheet, Document, Other }
public enum ResourcePurpose { Render, Export, Embed, Import, Operation, Lint }

public abstract record ResourceResolution
{
    public sealed record Provided(ResourceContent Content) : ResourceResolution;
    public sealed record Redirect(Uri Target) : ResourceResolution;
    public sealed record Denied(string Reason) : ResourceResolution;
    public sealed record NotFound(string? Reason = null) : ResourceResolution;
    public sealed record Skip : ResourceResolution;           // intentionally absent; no warning
    public sealed record UseDefault : ResourceResolution;     // pass to the next resolver in the chain
}
public sealed record ResourceContent(Func<CancellationToken, ValueTask<Stream>> OpenAsync, long? Length, string? MediaType, Uri? CacheKey = null)
{
    public static ResourceContent FromBytes(ReadOnlyMemory<byte> bytes, string? mediaType);
}

public static class ResourceResolvers
{
    public static IResourceResolver DenyAll { get; }                                     // the default
    public static IResourceResolver FileSystem(FileSystemResolverOptions options);       // sandboxed
    public static IResourceResolver InMemory(IReadOnlyDictionary<Uri, ResourceContent> resources);
    public static IResourceResolver Callback(Func<ResourceRequest, CancellationToken, ValueTask<ResourceResolution>> callback);
    public static IResourceResolver Chain(params IResourceResolver[] resolvers);         // first non-UseDefault wins
}
public sealed record FileSystemResolverOptions(IReadOnlyList<string> AllowedRoots)
{
    public bool AllowUncPaths { get; init; }              // false
    public bool AllowLinksInsideRoots { get; init; } = true;
    public long MaxBytes { get; init; } = 256L * 1024 * 1024;
}
public sealed record ResourceResolutionOptions
{
    public IResourceResolver Resolver { get; init; } = ResourceResolvers.DenyAll;
    public Uri? BaseUri { get; init; }                    // default: directory of the source file when loaded from a path
    public IReadOnlySet<string> AllowedSchemes { get; init; }   // default: file, data, http, https (still subject to the resolver)
    public bool DecodeDataUris { get; init; } = true;
    public TimeSpan PerResourceTimeout { get; init; } = TimeSpan.FromSeconds(30);
    public bool CacheResults { get; init; } = true;
    public int MaxRedirects { get; init; } = 5;
}
public enum LinkedResourceSavePolicy { KeepLinks, EmbedResolved }
```

### 3.6 Source and stream access

`LoadOptions.SourceAccess` ([01](01-architecture.md#65-blob-store)) has three values; this chapter fixes their behaviour for paths and streams:

| Value | Path source | Seekable stream | Non-seekable stream |
|---|---|---|---|
| `KeepOpen` (default) | File opened with `FileShare.Read`, kept open until dispose | Kept; caller must not dispose, move or modify it before the presentation is disposed | Spooled as for `CopyToTemp` (PS0551) |
| `CopyToTemp` | Copied to a temporary file, original closed before `Load` returns | Copied; caller may dispose it after `Load` returns | Copied |
| `LoadIntoMemory` | Read into memory within `BlobStoreOptions.MaxInMemoryBytes`, then closed | Read into memory | Read into memory |

APIs that add media from a caller stream (chapters 14 and 15) take a `StreamAccess`:

```csharp
public enum StreamAccess
{
    CopyAndRelease,   // default: the stream is read fully into the blob store before the method returns
    KeepOpen,         // lazy: the blob reads from the caller's seekable stream, which must stay open and unchanged
}
```

### 3.7 Terms

| Term | Meaning |
|---|---|
| Operation | One call of a load, save, render, export, import, inspect or apply entry point; it owns one reporter, one budget and one progress reporter |
| Reporter | `DiagnosticsReporter`: the per-operation object that turns raised diagnostics into sink calls (§6.1) |
| Per-item limit | A limit checked against one item (an image's pixels, a part's size) |
| Cumulative limit | A limit charged across an operation (total uncompressed bytes, memory budget, external resources) |
| Checkpoint | A place where an operation checks its cancellation token |
| External resource | Content addressed by a URI outside the document package |

## 4. Functional requirements

### 4.1 Diagnostic model

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-001 | `Diagnostic` MUST carry a registered code, a severity, a category and a message, and MAY carry a location, template arguments, an element ref and an occurrence count. | P0 | M0 | U |
| FR-DIA-002 | `DiagnosticCode` MUST accept only `PS`, `PSA` or `PSL` followed by four ASCII digits whose last two are not "00", and MUST expose its kind, block and number. | P0 | M0 | U |
| FR-DIA-003 | Severities MUST mean: `Info`, noteworthy with nothing lost; `Warning`, content repaired, approximated, clamped or dropped; `Error`, part of the operation failed, after which the operation continues or aborts. | P0 | M0 | A |
| FR-DIA-004 | `DiagnosticCategory` MUST include the 13 values of §3.1. | P0 | M0 | U |
| FR-DIA-005 | `DiagnosticLocation` MUST identify the part name and, when known, the byte offset, line and column, a simplified XML path, a binary record path, and the slide or page index. | P0 | M0 | U |
| FR-DIA-006 | Messages MUST be single English sentences produced from the registry template with invariant formatting, independent of the host culture. | P0 | M0 | U |
| FR-DIA-007 | Document-derived text inside messages and arguments (attribute values, names, targets) MUST be truncated to 64 characters with an ellipsis, and control and bidirectional control characters (UAX #9) MUST be escaped as in spec 38 §5.4. | P0 | M0 | U |
| FR-DIA-008 | Diagnostics MUST NOT contain timestamps, random values or machine-specific paths other than the caller's own source path, so that diagnostic output is deterministic (constraint C8). | P0 | M0 | U |
| FR-DIA-009 | `Diagnostic` MUST be immutable and remain valid after its operation ends. | P0 | M0 | U |

### 4.2 Sinks

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-020 | `IDiagnosticsSink.Report` MUST return `Continue` or `Abort`, and `IsEnabled` MUST let a sink decline severities so that raise sites skip building messages. | P0 | M0 | U |
| FR-DIA-021 | `DiagnosticsSinks.Null` MUST discard everything and return false from `IsEnabled` for every severity. | P0 | M0 | U |
| FR-DIA-022 | `CollectingDiagnosticsSink` MUST be thread-safe, keep diagnostics in delivery order up to its capacity, count dropped ones, and produce a `DiagnosticSummary` grouped by code with counts and the first occurrence. | P0 | M0 | U |
| FR-DIA-023 | `Callback`, `Filter`, `Composite`, `Escalating` and `TextWriter` sinks MUST behave as their names say; `Composite` MUST call every inner sink and return `Abort` if any inner sink does. | P0 | M0 | U |
| FR-DIA-024 | The `TextWriter` sink MUST write one line per diagnostic as "severity code [part:line:column] message", omitting unknown location fields. | P1 | M1 | U |
| FR-DIA-025 | Built-in sinks MUST NOT allocate per report beyond storing the diagnostic, and with the `Null` sink a raise site MUST NOT allocate. | P1 | M0 | B |

### 4.3 Reporter

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-040 | Every operation MUST create one `DiagnosticsReporter` from its options and route all of its diagnostics through it; code MUST NOT call a sink directly. | P0 | M0 | A |
| FR-DIA-041 | The reporter MUST apply, in order: suppression, severity override, minimum severity, de-duplication, per-code cap, total cap, telemetry and sink delivery (§6.1). | P0 | M0 | U |
| FR-DIA-042 | De-duplication MUST drop a diagnostic whose (code, part name, de-duplication key) was already delivered in the operation; raise sites supply the key (for example the attribute name), which defaults to the message text. | P0 | M0 | U |
| FR-DIA-043 | After `MaxPerCode` deliveries of a code, further ones MUST be counted and summarized at the end of the operation by one PS0501 per code carrying the code and the count. | P0 | M0 | U |
| FR-DIA-044 | After `MaxTotal` deliveries, the reporter MUST deliver PS0502 once and drop the rest, while still counting them in the summary. | P0 | M0 | U |
| FR-DIA-045 | When the sink returns `Abort`, or a diagnostic at or above `AbortAt` is delivered, the operation MUST stop at its next checkpoint and throw `DiagnosticAbortedException` carrying that diagnostic, after the cleanup of §6.7. | P0 | M0 | U |
| FR-DIA-046 | An exception thrown by a sink MUST be caught, recorded as PS0503 through telemetry only, and the sink MUST be disabled for the rest of the operation, which continues. | P1 | M0 | U |
| FR-DIA-047 | The reporter MUST be thread-safe: diagnostics raised concurrently reach the sink one at a time, and each thread's diagnostics keep their raise order. | P0 | M2 | U |
| FR-DIA-048 | The reporter MUST produce the operation's `DiagnosticSummary` when the operation ends, and load entry points MUST attach it to the loaded presentation as `LoadDiagnostics`. | P1 | M1 | U |
| FR-DIA-049 | Raise sites MUST ask the reporter whether a code and severity are enabled before formatting arguments, so that a disabled diagnostic costs one branch. | P1 | M0 | B |
| FR-DIA-050 | Enhancement: when parallel workers raise diagnostics, the reporter MUST deliver them in a deterministic order (by page index, then raise order within the page) at the end of each page, so that collected diagnostics are identical across runs. | P1 | M2 | U |

### 4.4 Options

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-060 | `DiagnosticsOptions` MUST be an immutable record with the members of §3.1, composed into every options record that starts an operation (load, save, render, export, import, apply, inspect). | P0 | M0 | U |
| FR-DIA-061 | `DiagnosticsOptions.Validate` MUST reject `MaxPerCode` or `MaxTotal` below 1 and severity overrides for operation-error and lint codes. | P0 | M0 | U |
| FR-DIA-062 | Severity overrides MUST change the delivered severity in both directions, and suppression MUST take precedence over overrides. | P0 | M0 | U |
| FR-DIA-063 | Enhancement: a `DiagnosticsOptions.Strict` preset (minimum severity info, `AbortAt` warning) MUST exist for validation tools and tests that must fail on any repaired content. | P1 | M1 | U |

### 4.5 Telemetry

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-070 | Enhancement: when `EmitTelemetry` is true and `Activity.Current` is recorded, each delivered diagnostic MUST be added as a span event named `powersharp.diagnostic` with the attributes `powersharp.diagnostic.code`, `powersharp.diagnostic.severity`, `powersharp.diagnostic.category`, `powersharp.diagnostic.part` and, only with `IncludeMessagesInTelemetry`, `powersharp.diagnostic.message`. | P1 | M0 | U |
| FR-DIA-071 | Enhancement: `Meter("PowerSharp")` MUST expose a counter `powersharp.diagnostics` tagged with code and severity, incremented for delivered and for capped diagnostics. | P1 | M0 | U |
| FR-DIA-072 | Telemetry MUST NOT include document text, element refs or arguments unless `IncludeMessagesInTelemetry` is true, and MUST cost nothing beyond a listener check when no listener is attached. | P0 | M0 | U |
| FR-DIA-073 | An exception that ends an operation MUST be recorded on the operation's activity following the OpenTelemetry `exception` event conventions, with its code as `powersharp.diagnostic.code`. | P1 | M1 | U |

### 4.6 Code registry

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-080 | `eng/diagnostics/registry.json` MUST list every PS, PSA and PSL code with: code, PascalCase name unique within its kind, owning chapter, kind, default severity (PS and PSL), category (PS), message template with named placeholders, remediation text in Markdown, status (`active` or `retired`), first version, and related requirement IDs. | P0 | M0 | C |
| FR-DIA-081 | The registry MUST record block ownership: blocks 00 to 41 belong to the chapter with that number, and blocks 42 to 99 are overflow blocks that the lead assigns to a named chapter when its own block is full. | P0 | M0 | C |
| FR-DIA-082 | A code MUST NOT be removed or reused; retiring a code MUST keep its entry with status `retired` and the version in which it was retired. | P0 | M0 | C |
| FR-DIA-083 | The registry tool MUST generate, for each assembly, an internal `DiagnosticDescriptors` class with exactly the codes that the registry's assembly table assigns to it. | P0 | M0 | C |
| FR-DIA-084 | The registry tool MUST generate `docs/reference/codes.md` with one section per chapter and one entry per code (name, severity, category, message, remediation, related requirements) and the anchors used by `DiagnosticDescriptor.HelpAnchor`. | P0 | M1 | C |
| FR-DIA-085 | The registry tool MUST generate `codes.json`, the agent catalog of spec 38 §11, embedded in the `PowerSharp` package and published with the schemas, with name, kind, severity, message template and remediation for every code. | P0 | M1 | C |
| FR-DIA-086 | CI MUST fail when a code is malformed or duplicated, a name is duplicated, a code lies in a block its chapter does not own, a generated file is stale, a code table in a spec chapter differs from the registry, or source code raises a code that is not registered. | P0 | M0 | C |
| FR-DIA-087 | The registry tool MUST check that each raise site passes exactly the placeholders of its code's message template. | P1 | M1 | C |
| FR-DIA-088 | Every active PSA and PSL code MUST have remediation text written for an agent that states what was expected and how to fix it (FR-AIX-091). | P0 | M2 | C |
| FR-DIA-089 | `PowerSharp` MUST expose `CodeCatalog.TryGet(DiagnosticCode, out CodeInfo)` over the embedded agent catalog. | P1 | M1 | U |
| FR-DIA-090 | A test MUST scan every chapter in `docs/spec/*.md` for PS, PSA and PSL codes (four-digit forms such as PS0301, PS4020 and PSL3801) and fail when a code is missing from the registry, registered twice, or registered for a chapter other than the one whose block contains it. | P0 | M0 | C |

### 4.7 Exceptions and codes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-110 | Every `PowerSharpException` MUST carry a registered `DiagnosticCode` in a `Code` property and MAY carry a `DiagnosticLocation`. | P0 | M0 | U |
| FR-DIA-111 | `ResourceLimitExceededException` MUST carry the `LimitId`, the configured value and the observed value; its code MUST be PS0511, or PS0512 for `MaxDuration`. | P0 | M0 | U |
| FR-DIA-112 | Before an operation throws a `PowerSharpException`, it MUST deliver the matching diagnostic through its reporter, so that collected diagnostics and telemetry show the failure. | P0 | M0 | U |
| FR-DIA-113 | Exceptions MUST NOT be used for recoverable conditions; any condition a chapter calls repaired, ignored, dropped or clamped MUST be a diagnostic. | P0 | M0 | A |
| FR-DIA-114 | Exception messages MUST follow the template, truncation and escaping rules of diagnostic messages. | P0 | M0 | U |

### 4.8 Resource limits

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-130 | `ResourceLimits` MUST define every limit of §8.1 with its unit, its three preset values and its default action. | P0 | M0 | U |
| FR-DIA-131 | `ResourceLimits.Server` MUST be the default in every options record, and `Untrusted` and `TrustedDesktop` MUST be available as named presets. | P0 | M0 | U |
| FR-DIA-132 | Enhancement: `Untrusted` MUST be the default preset of the MCP server and of agent tool sessions (chapter 39), including a `MaxDuration` of 60 seconds per operation. | P1 | M3 | U |
| FR-DIA-133 | `ResourceLimits.Validate` MUST reject zero or negative limits, `MaxEntryUncompressedBytes` above `MaxTotalUncompressedBytes`, `MaxXmlPartBytes` above `MaxEntryUncompressedBytes`, and `MaxCompressionRatio` below 1. | P0 | M0 | U |
| FR-DIA-134 | Options records MUST expose limits through one `Limits` property of type `ResourceLimits`, which callers customize with `with` expressions. | P0 | M0 | A |
| FR-DIA-135 | `ActionOverrides` MUST let callers switch a limit between `Fail` and `Clamp` only when §8.1 lists both actions for it. | P1 | M1 | U |
| FR-DIA-136 | Every limit MUST have a stable `LimitId` name used in exceptions, diagnostics, telemetry and documentation. | P0 | M0 | U |
| FR-DIA-137 | `docs/reference/limits.md` MUST be generated from the same source as `ResourceLimits`, so that the documented and implemented values cannot diverge. | P1 | M1 | C |
| FR-DIA-138 | Each chapter that enforces a limit MUST name it in its requirements and test exceeding it; the enforcing-chapter column of §8.1 indexes those requirements. | P0 | M1 | A |
| FR-DIA-139 | The limit catalog MUST include every limit that other chapters register (the limit tables in their section 8, such as chapters 07, 08, 21 and 34), with the owning chapter's default as the `Server` value; a test MUST parse the limit tables of every `docs/spec/*.md` chapter and fail when a limit is missing from `eng/limits/limits.json`, registered twice, or registered with a different `Server` value. | P0 | M1 | C |

### 4.9 Budget enforcement helpers

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-160 | `ResourceBudget.Check` MUST compare an observed per-item value with its limit and return `WithinLimit`, or apply the limit's action: `Clamp` returns `Clamp` after delivering PS0510; `Fail` delivers PS0511 and throws `ResourceLimitExceededException`. | P0 | M0 | U |
| FR-DIA-161 | `Charge` and `Release` MUST maintain cumulative totals with atomic operations, and a charge that would exceed a cumulative limit MUST fail before the total changes. | P0 | M0 | U |
| FR-DIA-162 | `EnterDepth` MUST return a disposable scope that increments a per-thread depth counter for its limit and fails with `ResourceLimitExceededException` when the depth limit is exceeded. | P0 | M0 | U |
| FR-DIA-163 | `BudgetedBufferPool` MUST rent arrays of up to 16 MiB from `ArrayPool<T>.Shared` and allocate larger ones at their exact length, charge their lengths against `MemoryBudgetBytes` and release them on return; a larger array MUST NOT go back to the shared pool, which would keep it for the life of the process after the budget released it; debug builds MUST report buffers still rented when the operation ends. | P0 | M1 | U |
| FR-DIA-164 | `LimitedReadStream` MUST count bytes read from the wrapped stream and fail with `ResourceLimitExceededException` when its byte limit would be exceeded, without returning the excess bytes. | P0 | M0 | U |
| FR-DIA-165 | `DecompressionMonitorStream` MUST track compressed bytes consumed and decompressed bytes produced, and fail when output exceeds the entry limit or when, after the first 1 MiB of output, output divided by input exceeds `MaxCompressionRatio`. | P0 | M0 | U |
| FR-DIA-166 | `MaxDuration` MUST be a timer from the operation's `TimeProvider` linked into the budget's cancellation token; when it fires, the operation MUST throw `ResourceLimitExceededException` with PS0512, not `OperationCanceledException`. | P1 | M1 | U |
| FR-DIA-167 | Budgets MUST NOT be shared between operations, except that an operation nested inside another (for example rendering a thumbnail during save) MUST use the outer operation's budget. | P0 | M1 | U |

### 4.10 Cancellation

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-190 | Every entry point that can run longer than 50 ms on large input MUST accept a `CancellationToken` (rule API6) and check it at checkpoints. | P0 | M0 | A |
| FR-DIA-191 | Checkpoints MUST occur at least per part read or written, per slide, per rendered page and per 64-row raster band, per 64 KiB of decompressed data, per 1,024 XML nodes, per 10,000 metafile records, per operation in an apply batch, and before every external resource request. | P0 | M1 | U |
| FR-DIA-192 | Cancellation MUST surface as `OperationCanceledException` whose `CancellationToken` is the caller's token. | P0 | M0 | U |
| FR-DIA-193 | A cancelled or failed load MUST return no presentation and MUST release all temporary files and pooled buffers of the operation. | P0 | M1 | U |
| FR-DIA-194 | After a cancelled or failed save to a stream, the stream content is undefined, which MUST be documented; PowerSharp MUST NOT dispose or truncate the caller's stream. | P0 | M1 | U |
| FR-DIA-195 | Enhancement: save and export entry points that take a path MUST write to a temporary file in the target directory and atomically replace the target only on success; on cancellation or failure the target MUST be unchanged and the temporary file deleted. | P1 | M1 | U |
| FR-DIA-196 | A cancelled batch apply MUST roll back like a failed atomic batch (spec 38 §6.2) and report PSA0502. | P0 | M1 | U |
| FR-DIA-197 | Async entry points MUST pass the token to every awaited I/O call, MUST NOT block on asynchronous work, and MUST use `ConfigureAwait(false)`. | P0 | M1 | A |
| FR-DIA-198 | `CancellationCheckpoint.Tick` MUST check the token every `interval` calls and cost no more than an increment and a comparison otherwise. | P1 | M0 | B |
| FR-DIA-199 | A presentation MUST remain usable after a cancelled read-only operation (render, export, describe) on it. | P0 | M2 | U |

### 4.11 Progress

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-210 | Long-running entry points MUST accept an optional `IProgress<ProgressInfo>` through their options (rule API6). | P0 | M0 | A |
| FR-DIA-211 | `ProgressInfo.Fraction` MUST be in [0, 1] and non-decreasing within an operation; the first report MUST be 0 and, on success, the last MUST be 1. Building pages reports as FR-SCN-474 says instead, without the first 0. | P0 | M0 | U |
| FR-DIA-212 | Reports MUST be throttled: always on a phase change, and otherwise only when the fraction grew by at least 0.01 and at least 50 ms (measured with the operation's `TimeProvider`) passed since the previous report. The reports per page of FR-SCN-474 are not throttled. | P0 | M0 | U |
| FR-DIA-213 | `ProgressReporter` MUST combine nested phases by declared weights; each owning chapter MUST declare the phase weights of its operations. | P1 | M1 | U |
| FR-DIA-214 | Progress MUST be reported synchronously on the worker thread; an exception thrown by the handler MUST propagate, abort the operation and trigger the cleanup of §6.7. | P0 | M0 | U |
| FR-DIA-215 | `CurrentItem` MUST contain only part names, file names or slide numbers, never document text. | P0 | M0 | U |
| FR-DIA-216 | `ProgressAdapters.FromPercent` MUST map fractions to monotonic percentages in [0, 100] for callers migrating from percentage callbacks. | P2 | M1 | U |
| FR-DIA-217 | Parallel rendering MUST report through one aggregated reporter so that fractions stay monotonic across threads. | P0 | M2 | U |

### 4.12 Resource resolution

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-230 | PowerSharp MUST fetch content addressed outside the package only through `IResourceResolver`, and the default resolver MUST be `ResourceResolvers.DenyAll`. | P0 | M1 | U |
| FR-DIA-231 | Loading MUST NOT request external resources; requests happen only when content is needed (render, export, embed, import, lint with link checking) or when the caller asks explicitly. | P0 | M1 | U |
| FR-DIA-232 | The resolution service MUST build each `ResourceRequest` with kind, purpose, target as written, resolved absolute URI (relative targets resolved against `BaseUri`), source part, relationship ID, owner ref, accepted media types and byte limit. | P0 | M1 | U |
| FR-DIA-233 | Results MUST be handled as: `Provided`, use the content; `Redirect`, resolve the new target, at most `MaxRedirects` times (PS0537 beyond); `Denied`, PS0530; `NotFound`, PS0531; `Skip`, no diagnostic; `UseDefault`, next resolver, where the end of the chain denies. | P0 | M1 | U |
| FR-DIA-234 | `ResourceResolvers.Chain` MUST ask its resolvers in order and return the first result other than `UseDefault`. | P0 | M1 | U |
| FR-DIA-235 | `ResourceResolvers.InMemory` MUST match by resolved URI after RFC 3986 normalization, and `Callback` MUST delegate to the caller's function. | P0 | M1 | U |
| FR-DIA-236 | With `DecodeDataUris`, `data:` URIs MUST be decoded by the service without calling resolvers, within `MaxExternalResourceBytes`; malformed data URIs MUST be reported with PS0534. | P0 | M1 | U |
| FR-DIA-237 | Provided content MUST be read through `LimitedReadStream` with the request's byte limit; larger content MUST be discarded and reported with PS0532. | P0 | M1 | U |
| FR-DIA-238 | Each request MUST be bounded by `PerResourceTimeout` through a linked token; a timeout MUST be reported with PS0533 and treated as not found. | P0 | M1 | U |
| FR-DIA-239 | With `CacheResults`, results MUST be cached per presentation by resolved URI and kind, concurrent requests for the same key MUST share one resolver call, and the cache MUST be released on dispose. | P1 | M1 | U |
| FR-DIA-240 | An exception thrown by a resolver MUST be caught, reported with PS0536, and the resource treated as not found; an `OperationCanceledException` for the caller's token MUST propagate. | P0 | M1 | U |
| FR-DIA-241 | Unresolved resources MUST render and export as the owning chapter's missing-content representation and MUST NOT fail the whole operation. | P0 | M2 | V |
| FR-DIA-242 | `MaxExternalResources` MUST bound the number of requests per operation; later requests MUST be skipped with PS0540. | P0 | M1 | U |
| FR-DIA-243 | Enhancement: `LinkedResourceSavePolicy.EmbedResolved` MUST let the save options of chapters 21 to 23 embed resolvable linked images and media as package parts in place of the links, reporting each conversion. | P2 | M6 | R |
| FR-DIA-244 | `Presentation.GetExternalResources()` MUST list every external target in the deck with kind, owner ref, target and relationship ID, without fetching anything. | P1 | M1 | U |

### 4.13 Resolver security

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-260 | A request whose scheme is not in `AllowedSchemes` MUST be denied with PS0535 before any resolver runs, and the schemes `javascript`, `vbscript`, `mhtml`, `jar` and `smb` MUST always be denied. | P0 | M1 | U |
| FR-DIA-261 | The `FileSystem` resolver MUST canonicalize paths with `Path.GetFullPath`, require them to lie inside an allowed root on a directory-separator boundary, and deny others with PS0530. | P0 | M1 | U |
| FR-DIA-262 | The `FileSystem` resolver MUST deny UNC paths (two leading separators, including `file://server/share` URIs) unless `AllowUncPaths` is true, because fetching them can disclose credentials to a remote host. | P0 | M1 | U |
| FR-DIA-263 | The `FileSystem` resolver MUST deny device and extended paths (`\\?\`, `\\.\`), alternate data stream syntax, and paths containing NUL or other control characters. | P0 | M1 | U |
| FR-DIA-264 | The `FileSystem` resolver MUST resolve symbolic links, junctions and other reparse points to their final target, and deny the request when that target lies outside the allowed roots, or when `AllowLinksInsideRoots` is false and any link is involved. | P0 | M1 | U |
| FR-DIA-265 | The `FileSystem` resolver MUST open files read-only with `FileShare.Read`, MUST NOT open directories or devices, and MUST check the file length against its byte limit before reading. | P0 | M1 | U |
| FR-DIA-266 | PowerSharp library code MUST NOT contain an HTTP client; documentation MUST include a sample HTTP resolver with SSRF protections: deny loopback, link-local, private and multicast addresses after DNS resolution, limit redirects, set timeouts and size caps, send no credentials. | P0 | M1 | M |
| FR-DIA-267 | Resource diagnostics MUST include the target as written (truncated per FR-DIA-007) and MUST NOT include file contents or resolver exception messages beyond the exception type name. | P0 | M1 | U |

### 4.14 Source and stream access

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-290 | `SourceAccess` MUST behave as the table in §3.6 states for paths, seekable streams and non-seekable streams. | P0 | M1 | U |
| FR-DIA-291 | Non-seekable sources MUST be spooled to a temporary file when `AllowTemporaryFiles` is true, otherwise into memory within `MaxInMemoryBytes`, reporting PS0551; when neither is possible the load MUST fail with PS0552. | P0 | M1 | U |
| FR-DIA-292 | PowerSharp MUST NOT dispose caller streams; with `KeepOpen` the caller keeps ownership and keeps the stream alive until the presentation is disposed. | P0 | M1 | A |
| FR-DIA-293 | Enhancement: for `KeepOpen` path sources, PowerSharp MUST record the file length and last-write time at open and, before later reads, detect changes and fail the read with `CorruptDocumentException` and PS0553 instead of reading mixed content. | P1 | M1 | U |
| FR-DIA-294 | `CopyToTemp` MUST report PS0550 with the temporary copy's size and release the original before `Load` returns. | P1 | M1 | U |
| FR-DIA-295 | `StreamAccess.CopyAndRelease` MUST read the caller's stream fully into the blob store before the adding method returns; `KeepOpen` MUST require a seekable stream (else `ArgumentException`) and read it lazily. | P0 | M1 | U |
| FR-DIA-296 | A `KeepOpen` media stream whose length changed when it is next read MUST fail that read with PS0553. | P1 | M1 | U |

### 4.15 AI surface

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-DIA-310 | Diagnostics raised while a batch is applied MUST appear in the per-operation results of `ApplyResult` (spec 38 §6.3) with code, severity, message and ref. | P0 | M1 | U |
| FR-DIA-311 | `DeckView` at `Full` level MUST include `loadDiagnostics`: the load summary grouped by code with count, severity, first message and first ref. | P1 | M1 | U |
| FR-DIA-312 | Operation failures caused by limits, cancellation, time budgets and resources MUST map to PSA0501 to PSA0507 (§12.2) with `expected` and `found` values. | P0 | M1 | U |
| FR-DIA-313 | The structural lint rules PSL0501 to PSL0503 (§12.3) MUST run in the core package, and PSL0501 MUST call resolvers only when `LintOptions.CheckExternalLinks` is true. | P1 | M2 | U |
| FR-DIA-314 | Agent-facing hosts MUST expose which limits preset is in effect and let the host application, not the agent, choose it. A file that breaks a limit gives the error with the name of the limit; one that is only damaged gives the code of the reader, or opens with what is readable (such as an archive with absurd ZIP64 counts). | P1 | M3 | U |

### 4.16 Interface rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-DIA-001 | Diagnostics, limits, progress and resource types MUST live in `PowerSharp.Primitives` (layer L0) so that every assembly can use them. | P0 | M0 | A |
| IR-DIA-002 | Options records MUST compose `DiagnosticsOptions Diagnostics`, `ResourceLimits Limits`, `IProgress<ProgressInfo>? Progress` and, where resources may be fetched, `ResourceResolutionOptions Resources`; the cancellation token MUST be a method parameter, not an option. | P0 | M0 | A |
| IR-DIA-003 | Helpers for format implementers (`DiagnosticsReporter`, `ResourceBudget`, `ProgressReporter`, `CancellationCheckpoint`, the monitored streams) MUST be public with `[EditorBrowsable(EditorBrowsableState.Advanced)]`. | P1 | M0 | A |
| IR-DIA-004 | No type in this chapter MAY depend on a logging framework; the logging bridge MUST be a separate package. | P0 | M0 | A |

## 5. Serialization mapping

This chapter has no document format of its own. It defines the registry and catalog files, the SARIF mapping and the text form of diagnostics.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-DIA-001 | The registry MUST be a JSON object with `schemaVersion`, `blocks` (block number to owning chapter and the assemblies that raise its codes) and `codes` (entries with the fields of FR-DIA-080), valid against `eng/diagnostics/registry.schema.json` (JSON Schema 2020-12). | P0 | M0 | C |
| SR-DIA-002 | Registry entries MUST be sorted by code, and the registry tool MUST rewrite the file in canonical form (two-space indentation, LF line ends, fixed key order). | P1 | M0 | C |
| SR-DIA-003 | Message templates MUST use `{name}` placeholders with camelCase names; literal braces MUST be doubled. | P0 | M0 | C |
| SR-DIA-004 | `codes.json` MUST contain `schemaVersion`, the PowerSharp version, and one object per code with `code`, `name`, `kind`, `chapter`, `severity`, `category`, `message`, `remediation`, `status` and `helpUrl`. | P0 | M1 | C |
| SR-DIA-005 | A `Diagnostic` MUST map to a SARIF 2.1.0 `result` with `ruleId` from the code, `level` note, warning or error from the severity, `message.text`, a physical location whose artifact URI is the source path with the part name as fragment and whose region comes from line and column, and `properties` holding category, element ref and occurrences; each registry entry MUST map to a `reportingDescriptor` with `id`, `name`, `shortDescription` and `help.markdown`. | P1 | M1 | U |
| SR-DIA-006 | The `TextWriter` sink line MUST be "severity code [location] message" with lowercase severity and location "part:line:column", "part" or omitted. | P1 | M1 | U |
| SR-DIA-007 | `docs/reference/limits.md` and the limit properties and presets of `ResourceLimits` MUST be generated from `eng/limits/limits.json`, which lists each limit with name, unit, description, the three preset values, allowed actions, default action and enforcing chapter. | P1 | M1 | C |
| SR-DIA-008 | `Diagnostic`, `DiagnosticSummary`, `ProgressInfo` and `ResourceRequest` MUST have System.Text.Json source-generated contracts, so that the CLI, the MCP server and agent tools serialize them without reflection. | P0 | M1 | U |

Registry entry example:

```json
{
  "code": "PS0411",
  "name": "ValueClamped",
  "kind": "diagnostic",
  "chapter": 4,
  "severity": "info",
  "category": "MinorFormattingLoss",
  "message": "The value {value} of {attribute} is outside the range of {type} and was clamped to {clamped}.",
  "remediation": "The file contains a value outside the schema range. PowerSharp uses the nearest valid value; re-save the file to make it valid.",
  "status": "active",
  "since": "1.0.0",
  "requirements": ["FR-CORE-235", "FR-CORE-252"]
}
```

## 6. Behaviour and algorithms

### 6.1 Reporter pipeline

For each raised diagnostic:

1. **Suppression:** if the code is in `Suppressed`, count it in the summary and stop.
2. **Override:** replace the severity with `SeverityOverrides[code]` when present.
3. **Minimum severity:** below `MinimumSeverity`, count and stop.
4. **De-duplication:** compute the key (code, part name, raise-site key); if already delivered in this operation, increment the occurrence count of the delivered entry and stop.
5. **Per-code cap:** if the code was delivered `MaxPerCode` times, count it for the end-of-operation PS0501 and stop.
6. **Total cap:** if `MaxTotal` deliveries happened, deliver PS0502 once, count, and stop.
7. **Telemetry:** add the span event and increment the counter (§4.5).
8. **Sink:** call `Report` under the reporter's lock. A thrown exception disables the sink (FR-DIA-046). `Abort`, or a severity at or above `AbortAt`, sets the operation's abort flag, which the next checkpoint turns into `DiagnosticAbortedException`.

At the end of the operation the reporter delivers the PS0501 summaries (bypassing the caps) and freezes the `DiagnosticSummary`. With parallel workers, steps 1 to 6 run per worker against shared atomic counters, and step 8 delivers per page in page order (FR-DIA-050).

### 6.2 Limit checks

- `Check(id, observed)`: if `observed ≤ limit` return `WithinLimit`. Otherwise read the action (override, else the catalog default). `Clamp`: deliver PS0510 with limit, configured and observed values, return `Clamp`; the caller reduces the content. `Fail`: deliver PS0511 and throw `ResourceLimitExceededException(id, limit, observed, location)`.
- `Charge(id, amount)`: loop with `Interlocked.CompareExchange` on the total; if `total + amount > limit`, fail as above without changing the total; otherwise commit. `Release` subtracts.
- Depth: `EnterDepth(id)` increments a `[ThreadStatic]` counter per limit and decrements on dispose; recursive parsers that hand work to other threads pass the current depth explicitly.

### 6.3 Decompression monitoring

`DecompressionMonitorStream` wraps the decompressor output and a counting wrapper on its input:

1. After each read, add the bytes returned to `produced`, and read `consumed` from the input counter.
2. If `produced` exceeds the entry's limit, fail with PS0511 (`MaxEntryUncompressedBytes`). The limit is `MaxEntryUncompressedBytes`, or the declared size when a caller passes one that is smaller; the package reader passes none, because chapter 06 (FR-PKG-011) reports a declared-size mismatch as PS0607 and reads on to `MaxEntryUncompressedBytes`.
3. If `produced > 1 MiB` and `produced / max(consumed, 1) > MaxCompressionRatio`, fail with PS0511 (`MaxCompressionRatio`).
4. Charge `produced` deltas to `MaxTotalUncompressedBytes`.

### 6.4 Checkpoints

`CancellationCheckpoint` keeps a counter; `Tick()` increments it and checks the budget token when the counter reaches the interval. The budget token is the caller's token linked with the `MaxDuration` timer and the abort flag. On a signal: if the caller's token is cancelled, throw `OperationCanceledException(callerToken)`; if the timer fired, throw `ResourceLimitExceededException` (PS0512); if aborted, throw `DiagnosticAbortedException`.

### 6.5 Progress aggregation

- An operation declares its phases with weights that sum to 1 (for example PPTX load: reading parts 0.85, resolving inheritance caches 0.15). Nested scopes subdivide their parent's weight.
- `Fraction = Σ completed phase weights + current phase weight × (completed / total)`; when `Total` is unknown, the phase advances in steps of 1% of its weight per `Advance` call, capped at 90% of the phase until it completes.
- Throttling per FR-DIA-212 uses the operation's `TimeProvider`, so tests are deterministic.

### 6.6 Resource resolution pipeline

1. Collect the target as written and its relationship context; reject empty targets (PS0534).
2. Parse it as a URI reference; in the path of a `file:` URI a backslash is a separator, because PowerPoint writes linked files as `file:///C:\folder\song.wav`; resolve relative references against `BaseUri` (RFC 3986 §5); if no base exists, the request has `ResolvedUri = null` and only resolvers that accept relative targets can answer.
3. Scheme check (FR-DIA-260). `data:` URIs are decoded here (FR-DIA-236).
4. Count against `MaxExternalResources`; check the cache.
5. Call the resolver chain with a token linked to `PerResourceTimeout`; follow `Redirect` up to `MaxRedirects`, repeating steps 2 to 4 for the new target.
6. For `Provided`, open the content through `LimitedReadStream`, check the media type against `AcceptedMediaTypes` (a mismatch is PS0531 with reason "type"), store it in the blob store, and cache the result.
7. Report the outcome (PS0530 to PS0540) once per (target, kind) per operation.

### 6.7 Cleanup after cancellation, abort or failure

In order: stop accepting work from parallel workers; dispose open part and entry streams; return pooled buffers; delete temporary files created by the operation (spooled sources, spilled blobs created during the operation, the atomic-save temporary file); release cache entries created by the operation; deliver the end-of-operation summaries; record the exception on the activity; rethrow. Cleanup never throws: secondary exceptions are recorded through telemetry only.

### 6.8 Atomic save to a path

1. Create a temporary file in the target's directory with a name derived from the target name and a counter (not random), opened with `FileMode.CreateNew`.
2. Write and flush the output to it (`Flush(flushToDisk: true)`).
3. Replace the target with `File.Move(temp, target, overwrite: true)`, which is atomic on the same volume.
4. On any failure or cancellation before step 3 completes, delete the temporary file and leave the target unchanged. File attributes and permissions of a replaced target are not preserved (documented).

### 6.9 File-system resolver checks

For a request with resolved URI `file:///…` or a relative path:

1. Reject UNC (FR-DIA-262), device paths, alternate-data-stream syntax and control characters (FR-DIA-263).
2. Combine with the base directory and call `Path.GetFullPath`.
3. For each allowed root (canonicalized once at construction, with a trailing separator), accept if the path starts with the root using the file system's case rules.
4. Call `FileSystemInfo.ResolveLinkTarget(returnFinalTarget: true)` on the file and each directory between root and file; if any link exists and `AllowLinksInsideRoots` is false, deny; if the final target lies outside every root, deny.
5. Open read-only with `FileShare.Read` and `FileOptions.SequentialScan`; deny directories and devices; check the length.

### 6.10 Migration mapping

| Concept | PowerSharp |
|---|---|
| Interruption token and source | `CancellationToken` and `CancellationTokenSource` |
| Interruption check | `CancellationToken.ThrowIfCancellationRequested` |
| Percentage progress callback | `IProgress<ProgressInfo>`, or `ProgressAdapters.FromPercent` |
| Warning callback with continue or abort | `IDiagnosticsSink` returning `DiagnosticAction` |
| Warning type | `DiagnosticCategory` |
| Resource loading callback with default, skip or user-provided data | `IResourceResolver` returning `UseDefault`, `Skip` or `Provided` |
| Blob management options | `BlobStoreOptions` (spec 01 §6.5) and `SourceAccess` |
| Stream locking when adding media | `StreamAccess` |

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-DIA-001 | When `MaxImagePixels` clamps an image, the decoder MUST produce the largest downsampled image within the limit (power-of-two reduction where the codec supports it, otherwise area resampling), and the renderer MUST draw it at the original destination size. | P1 | M2 | V |
| RR-DIA-002 | When `MaxRasterIslandPixels` clamps a raster island, the island resolution MUST be reduced uniformly until it fits, and PS0510 MUST name the island's bounds. | P1 | M3 | V |
| RR-DIA-003 | An unresolved external image MUST render as the owning chapter's placeholder without affecting the rest of the page. | P0 | M2 | V |
| RR-DIA-004 | `MaxRenderPixels` MUST be checked before the output surface is allocated; larger requests MUST fail with PS0511 unless the caller set the action to `Clamp`, in which case the output is scaled down uniformly to fit. | P0 | M2 | U |

## 8. Errors, limits and security

### 8.1 Limit catalog

Initial values; E05 calibrates them against corpus statistics (open question 2). "Fail/Clamp" means both actions are allowed and the first is the default.

| Limit | Unit | Untrusted | Server (default) | TrustedDesktop | Action | Enforced in |
|---|---|---|---|---|---|---|
| MaxInputBytes | bytes | 256 MiB | 2 GiB | 16 GiB | Fail | 06 |
| MaxPackageEntries | entries | 10,000 | 100,000 | 1,000,000 | Fail | 06 |
| MaxTotalUncompressedBytes | bytes | 1 GiB | 8 GiB | 64 GiB | Fail | 06 |
| MaxEntryUncompressedBytes | bytes | 256 MiB | 2 GiB | 8 GiB | Fail | 06 |
| MaxCompressionRatio | ratio | 100 | 1,000 | 10,000 | Fail | 06 |
| MaxXmlPartBytes | bytes | 64 MiB | 512 MiB | 2 GiB | Fail | 06 |
| MaxXmlDepth | levels | 128 | 256 | 1,024 | Fail | 06 |
| MaxXmlAttributesPerElement | attributes | 256 | 1,024 | 8,192 | Fail | 06 |
| MaxXmlNameLength | characters | 256 | 1,024 | 4,096 | Fail | 06 |
| MaxXmlAttributeValueLength | characters | 4 Mi | 64 Mi | 256 Mi | Fail | 06 |
| MaxRelationshipsPerPart | relationships | 10,000 | 100,000 | 1,000,000 | Fail | 06 |
| MaxCfbDirectoryEntries | entries | 10,000 | 100,000 | 1,000,000 | Fail | 06 |
| MaxCfbStreamBytes | bytes | 256 MiB | 2 GiB | 8 GiB | Fail | 06 |
| MaxEmbeddedPackageDepth | levels | 1 | 2 | 4 | Fail | 15, 31 |
| MaxSlides | slides | 2,000 | 10,000 | 100,000 | Fail | 07, 21, 22, 23 |
| MaxShapesPerSlide | shapes | 10,000 | 100,000 | 1,000,000 | Fail | 09 |
| MaxGroupDepth | levels | 32 | 64 | 256 | Fail | 09 |
| MaxSceneCommandsPerPage | commands | 100,000 | 1,000,000 | 10,000,000 | Fail | 24 |
| MaxZoomDepth | levels | 1 | 1 | 2 | Fail | 24 |
| MaxGeometryGuides | guides per shape | 1,000 | 10,000 | 100,000 | Fail | 09 |
| MaxGeometryPathCommands | commands per shape | 100,000 | 1,000,000 | 10,000,000 | Fail | 09 |
| MaxGeometryPaths | paths per shape | 1,000 | 10,000 | 100,000 | Fail | 09 |
| MaxGeometryConnectionSites | sites per shape | 1,024 | 4,096 | 65,536 | Fail | 09 |
| MaxGeometryHandles | handles per shape | 256 | 256 | 4,096 | Fail | 09 |
| MaxTextLength | characters per text body | 1 Mi | 16 Mi | 64 Mi | Fail | 11 |
| MaxTableRows | rows per table | 1,000 | 10,000 | 100,000 | Fail | 13 |
| MaxTableColumns | columns per table | 100 | 1,000 | 10,000 | Fail | 13 |
| MaxTableCells | cells per table | 10,000 | 100,000 | 1,000,000 | Fail | 13 |
| MaxChartDataPoints | points per chart | 100,000 | 1,000,000 | 10,000,000 | Fail | 16 |
| MaxChartSeries | series per chart | 256 | 1,024 | 16,384 | Fail | 16 |
| MaxChartDimensionPoints | points per dimension | 65,536 | 1,048,576 | 10,000,000 | Fail | 16 |
| MaxChartCacheTextLength | characters per text | 32,767 | 32,767 | 1,048,576 | Fail | 16 |
| MaxChartHierarchyLevels | category levels per chart | 256 | 256 | 1,024 | Fail | 16 |
| MaxChartUserShapes | user shapes per chart | 1,000 | 10,000 | 100,000 | Fail | 16 |
| MaxFormulaDepth | levels | 64 | 256 | 1,024 | Fail | 16 |
| MaxSmartArtNodes | nodes per diagram | 1,000 | 10,000 | 100,000 | Fail | 18 |
| SmartArtMaxPoints | points and connections per data model | 5,000 | 20,000 | 200,000 | Fail | 18 |
| SmartArtMaxDefinitionDepth | levels | 32 | 64 | 256 | Fail | 18 |
| SmartArtMaxPresentationPoints | presentation points per build | 10,000 | 100,000 | 1,000,000 | Fail | 18 |
| SmartArtMaxIterationResults | points per iteration step | 5,000 | 10,000 | 100,000 | Fail | 18 |
| SmartArtMaxConstraintEvaluations | evaluations per layout | 100,000 | 1,000,000 | 10,000,000 | Fail | 18 |
| SmartArtMaxRelayouts | relayouts per layout | 100 | 1,000 | 10,000 | Fail | 18 |
| MaxTimingNodes | nodes per slide | 10,000 | 100,000 | 1,000,000 | Fail | 20 |
| MaxAnimationFrames | frames per call | 10,000 | 100,000 | 1,000,000 | Clamp/Fail | 20 |
| MaxRecordDepth | levels (binary records) | 32 | 64 | 256 | Fail | 22 |
| MaxFontBytes | bytes per font | 32 MiB | 64 MiB | 256 MiB | Fail | 12 |
| MaxImagePixels | pixels per decoded image | 64 Mi | 256 Mi | 1 Gi | Clamp/Fail | 14 |
| MaxImageDimension | pixels per side | 16,384 | 32,768 | 65,535 | Clamp/Fail | 14 |
| MaxMetafileRecords | records | 1 M | 10 M | 100 M | Fail | 14 |
| MaxMetafileNesting | levels | 4 | 8 | 16 | Fail | 14 |
| MaxSvgElements | elements | 100,000 | 1,000,000 | 10,000,000 | Fail | 14 |
| MaxRenderPixels | pixels per output page | 64 Mi | 256 Mi | 1 Gi | Fail/Clamp | 25 |
| MaxRasterIslandPixels | pixels per island | 16 Mi | 64 Mi | 256 Mi | Clamp | 03, 25 |
| MaxExportBytes | bytes per file | 256 MiB | 256 MiB | 1 GiB | Fail | 29, 30 |
| MemoryBudgetBytes | pooled bytes per operation | 512 MiB | 2 GiB | 8 GiB | Fail | 05, 25 |
| MaxEncryptionSpinCount | iterations | 1,000,000 | 10,000,000 | 100,000,000 | Fail | 32 |
| MaxExternalResources | requests per operation | 100 | 1,000 | 10,000 | Fail | 05 |
| MaxExternalResourceBytes | bytes per resource | 16 MiB | 256 MiB | 2 GiB | Fail | 05 |
| MaxDuration | wall time per operation | 60 s | none | none | Fail | 05 |

Limits registered by other chapters in their section 8 are part of the same catalog (FR-DIA-139). Their owning chapter states the default, which is the `Server` value; the other presets are set here.

| Limit | Unit | Untrusted | Server (owner's default) | TrustedDesktop | Action | Owner |
|---|---|---|---|---|---|---|
| MaxLayoutsPerMaster | layouts | 200 | 1,000 | 10,000 | Fail | 07 |
| MaxMasters | masters | 100 | 1,000 | 10,000 | Fail | 07 |
| MaxCommentsPerSlide | comments | 1,000 | 10,000 | 100,000 | Fail | 07 |
| MaxSections | sections | 1,000 | 10,000 | 100,000 | Fail | 07 |
| MaxCustomShows | shows | 100 | 1,000 | 10,000 | Fail | 07 |
| MaxCustomProperties | properties | 1,000 | 10,000 | 100,000 | Fail | 07 |
| MaxCustomXmlParts | parts | 100 | 1,000 | 10,000 | Fail | 07 |
| MaxCustomXmlPartBytes | bytes | 4 MiB | 16 MiB | 128 MiB | Fail | 07 |
| MaxTagsPerOwner | tags | 1,000 | 10,000 | 100,000 | Fail | 07 |
| MaxScriptFontsPerCollection | fonts | 256 | 512 | 4,096 | Fail | 08 |
| MaxFormatStylesPerList | styles | 100 | 1,000 | 10,000 | Fail | 08 |
| MaxExtraColorSchemes | schemes | 32 | 256 | 2,048 | Fail | 08 |
| MaxCustomColors | colors | 256 | 1,024 | 8,192 | Fail | 08 |
| MaxPreservedBytesPerPart | bytes | 4 MiB | 16 MiB | 128 MiB | Fail | 21 |
| MaxAlternateContentDepth | levels | 4 | 8 | 32 | Fail | 21 (enforced by the MCE reader of 06) |
| MaxExtensionsPerList | extensions | 64 | 256 | 2,048 | Fail | 21 |
| MaxFlatOpcBytes | bytes | 64 MiB | 512 MiB | 4 GiB | Fail | 21 (enforced by the flat OPC reader of 06) |
| MaxMergeSources | presentations | 100 | 1,000 | 10,000 | Fail | 34 |
| MaxBatchInputs | inputs | 10,000 | 100,000 | 1,000,000 | Fail | 34 |
| MaxDisplayListCommands | commands per list | 100,000 | 1,000,000 | 10,000,000 | Fail | 03 |
| MaxDisplayListPathPoints | points per page | 1,000,000 | 10,000,000 | 100,000,000 | Fail | 03 |
| MaxDisplayListResourcesPerKind | resources per kind | 10,000 | 100,000 | 1,000,000 | Fail | 03 |
| MaxSubListDepth | levels | 16 | 32 | 64 | Fail | 03 |
| MaxPerSlideOutputs | outputs | equals MaxSlides | equals MaxSlides | equals MaxSlides | Fail | 34 |
| MaxRenderDimension | pixels per side | 16,384 | 32,768 | 65,535 | Clamp/Fail | 25 |
| MaxRasterLayerDepth | levels | 32 | 64 | 128 | Clamp | 25 |
| MaxRasterLayerPixels | pixels per render | 256 Mi | 1 Gi | 4 Gi | Clamp | 25 |
| MaxEffectRadiusPoints | points | 250 | 500 | 1,000 | Clamp | 25 |
| MaxGradientStops | stops | 1,024 | 1,024 | 1,024 | Clamp | 10 |
| MaxCustomDashStops | stops | 256 | 256 | 256 | Clamp | 10 |
| MaxImageEffectsPerBlip | effects | 64 | 64 | 64 | Clamp | 10 |
| MaxEffectDagDepth | levels | 32 | 32 | 32 | Clamp | 10 |
| MathMaxNestingDepth | levels | 32 | 64 | 64 | Fail | 19 |
| MathMaxNodesPerItem | nodes per equation | 20,000 | 100,000 | 100,000 | Fail | 19 |
| MathMaxMatrixCells | cells per matrix | 2,500 | 10,000 | 10,000 | Fail | 19 |
| MathMaxLatexLength | characters | 65,536 | 65,536 | 65,536 | Fail | 19 |
| MathMaxMathMLLength | characters | 1,048,576 | 1,048,576 | 1,048,576 | Fail | 19 |
| MathMaxAssemblyRepetitions | repetitions | 1,000 | 1,000 | 1,000 | Fail | 19 |

### 8.2 Diagnostic codes owned by this chapter

| Code | Name | Severity | Meaning |
|---|---|---|---|
| PS0501 | DiagnosticsSuppressedSummary | info | Further diagnostics with one code exceeded `MaxPerCode`; the count is reported |
| PS0502 | DiagnosticsLimitReached | warning | `MaxTotal` diagnostics were delivered; the rest were dropped |
| PS0503 | DiagnosticsSinkFailed | warning | The sink threw; it was disabled for the operation (telemetry only) |
| PS0504 | OperationAborted | error | The sink or `AbortAt` aborted the operation |
| PS0510 | LimitClamped | warning | A limit with the `Clamp` action reduced content (for example an image was downsampled) |
| PS0511 | LimitExceeded | error | A limit was exceeded and the operation fails |
| PS0512 | TimeLimitExceeded | error | `MaxDuration` elapsed |
| PS0530 | ExternalResourceDenied | info | The resolver or sandbox denied an external resource |
| PS0531 | ExternalResourceNotFound | warning | An external resource could not be found or had an unacceptable media type |
| PS0532 | ExternalResourceTooLarge | warning | An external resource exceeded its byte limit |
| PS0533 | ExternalResourceTimeout | warning | An external resource request timed out |
| PS0534 | InvalidResourceTarget | warning | A target or data URI is malformed |
| PS0535 | ResourceSchemeNotAllowed | warning | The target's scheme is not allowed |
| PS0536 | ResourceResolverFailed | warning | The resolver threw an exception |
| PS0537 | ResourceRedirectLimit | warning | More than `MaxRedirects` redirects |
| PS0538 | ResourceSubstituted | info | A resolver redirected to or provided different content |
| PS0540 | ExternalResourceQuotaReached | warning | `MaxExternalResources` was reached; further requests were skipped |
| PS0550 | SourceCopiedToTemporaryFile | info | The source was copied to a temporary file |
| PS0551 | NonSeekableSourceSpooled | info | A non-seekable source was spooled before reading |
| PS0552 | SpoolingNotPossible | error | A non-seekable source could not be spooled (temporary files not allowed and memory budget too small) |
| PS0553 | SourceModified | error | The source file or stream changed while the presentation depended on it |
| PS0560 | ObsoleteBehaviour | info | Reserved for runtime notices about obsolete behaviour |

Security rules are in §4.13 and §6.9. Diagnostics never contain document text beyond the truncated values of FR-DIA-007.

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-DIA-001 | Raising a disabled diagnostic MUST cost under 5 ns, and delivering one to `CollectingDiagnosticsSink` under 1 µs excluding message formatting. | P1 | M0 | B |
| NFR-DIA-002 | `ResourceBudget.Check` and `Charge` MUST cost under 20 ns uncontended and scale to 16 threads with atomic counters only. | P1 | M1 | B |
| NFR-DIA-003 | Cancellation latency from `Cancel()` to the exception MUST be under 100 ms at the 99th percentile for loading a 500 MB package, rendering a 4K page and exporting a 200-page PDF on the reference runner (chapter 35). | P0 | M2 | B |
| NFR-DIA-004 | Progress reporting with a no-op handler MUST add under 1% to operation time. | P1 | M1 | B |
| NFR-DIA-005 | `DecompressionMonitorStream` and `LimitedReadStream` together MUST reduce Deflate decompression throughput by under 2%. | P1 | M1 | B |
| NFR-DIA-006 | The resolution service MUST add under 50 µs per request, excluding the resolver's own work. | P2 | M2 | B |
| NFR-DIA-007 | All types in this chapter MUST be NativeAOT- and trim-compatible with zero warnings. | P0 | M0 | C |
| NFR-DIA-008 | With `ResourceLimits.Untrusted`, no single operation on any fuzz-corpus input MUST exceed a peak working set of 2 GiB. | P0 | M7 | F |
| NFR-DIA-009 | With `ResourceLimits.Untrusted`, every operation on any fuzz-corpus input MUST end (success, exception or limit) within `MaxDuration` plus 1 second. | P0 | M7 | F |
| NFR-DIA-010 | The registry tool MUST process 5,000 codes in under 2 seconds so that it can run in every build. | P2 | M1 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-DIA-001 | Unit tests MUST cover the reporter pipeline in every combination of suppression, override, minimum severity, de-duplication and caps. | P0 | M0 | U |
| TR-DIA-002 | A concurrency test MUST raise diagnostics from 16 threads and verify counts, caps, per-thread order and the deterministic page order of FR-DIA-050. | P0 | M2 | U |
| TR-DIA-003 | Telemetry tests MUST capture span events and counter increments with `ActivityListener` and `MeterListener`, including the default without messages. | P1 | M0 | U |
| TR-DIA-004 | Registry tests MUST include one fixture per CI failure condition of FR-DIA-086. | P0 | M0 | C |
| TR-DIA-005 | Every limit MUST have a test in its enforcing chapter's epic that exceeds it by one unit and asserts the action, code and exception properties, using the shared limit test kit from E05. | P0 | M1 | U |
| TR-DIA-006 | A bomb corpus (high-ratio and overlapping ZIP entries, deep XML, huge declared image sizes, CFB chain loops, recursive SVG references, oversized timing trees) MUST run under each preset and assert bounded memory and time. | P0 | M1 | F |
| TR-DIA-007 | A cancellation test kit MUST run an operation to count its checkpoints, then cancel at each checkpoint index (sampled for long operations) and assert the exception type, cleanup of temporary files and pooled buffers, and an unchanged target file for path saves. | P0 | M1 | U |
| TR-DIA-008 | Progress tests MUST assert monotonic fractions, first and last values, throttling with a fake `TimeProvider`, and weighted aggregation of nested phases. | P0 | M0 | U |
| TR-DIA-009 | Resolver tests MUST cover each result kind, chains, redirects and the redirect limit, timeouts with a fake `TimeProvider`, size limits, caching under concurrent requests, and resolver exceptions. | P0 | M1 | U |
| TR-DIA-010 | Sandbox tests MUST cover `..` traversal, absolute paths outside roots, UNC paths, device paths, alternate data streams, symbolic links and junctions pointing outside roots, case variants on case-insensitive file systems, and root-prefix confusion (`/data` versus `/data2`). | P0 | M1 | U |
| TR-DIA-011 | Source-access tests MUST cover each `SourceAccess` value with path, seekable and non-seekable sources, change detection (FR-DIA-293), and deleting the original after `CopyToTemp`. | P0 | M1 | U |
| TR-DIA-012 | AI-surface tests MUST check the PSA0501 to PSA0507 mappings, `loadDiagnostics` in `DeckView`, and positive and negative fixtures for PSL0501 to PSL0503. | P0 | M2 | U |
| TR-DIA-013 | SARIF output of diagnostics MUST validate against the SARIF 2.1.0 JSON schema. | P1 | M1 | C |
| TR-DIA-014 | Benchmarks MUST cover NFR-DIA-001 to NFR-DIA-006 in the performance suite. | P1 | M2 | B |

Exit criteria for E05:

1. Every operation entry point in chapters 01, 04 and 06 uses the reporter, budget, checkpoints and progress reporter of this chapter.
2. The code registry contains every code defined in chapters 01, 04, 05, 06 and 38, CI enforces FR-DIA-086, and the human and agent catalogs are generated.
3. The bomb corpus runs under all three presets within the memory and time bounds.
4. The cancellation test kit passes for PPTX load and save.
5. The file-system resolver passes the sandbox tests on Windows, Linux and macOS.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| BlobManagementOptions, IBlobManagementOptions | `BlobStoreOptions` on `LoadOptions.Blobs` (01 §6.5) and `LoadOptions.SourceAccess` | FR-ARC-041, FR-DIA-290..294 | P0 | Maximum in-memory bytes, temporary-file permission and directory map to `MaxInMemoryBytes`, `AllowTemporaryFiles` and `TemporaryDirectory`; the locking behaviour maps to `SourceAccess` |
| PresentationLockingBehavior | `SourceAccess` | FR-DIA-290..294 | P0 | Keep-locked maps to `KeepOpen`; load-and-release maps to `CopyToTemp` or `LoadIntoMemory` |
| LoadingStreamBehavior | `StreamAccess` | FR-DIA-295, FR-DIA-296 | P0 | Read-and-release maps to `CopyAndRelease`; keep-locked maps to `KeepOpen` |
| IInterruptionToken, InterruptionToken | `System.Threading.CancellationToken` | FR-DIA-190..199 | P0 | The static none token maps to `CancellationToken.None` |
| IInterruptionTokenSource, InterruptionTokenSource | `System.Threading.CancellationTokenSource` | FR-DIA-190..192 | P0 | Interrupt maps to `Cancel` |
| IProgressCallback | `IProgress<ProgressInfo>` | FR-DIA-210..217 | P0 | `ProgressAdapters.FromPercent` for percentage callbacks |
| IResourceLoadingCallback | `IResourceResolver` | FR-DIA-230..244 | P0 | Asynchronous, deny-all default, sandboxed file resolver |
| IResourceLoadingArgs | `ResourceRequest` with `ResourceResolution` results | FR-DIA-232, FR-DIA-233 | P0 | Original URI maps to `Target`; changing the URI maps to `Redirect`; supplying data maps to `Provided` |
| ResourceLoadingAction | `ResourceResolution` cases `UseDefault`, `Skip` and `Provided` | FR-DIA-233 | P0 | |
| Warnings.IWarningCallback | `IDiagnosticsSink` | FR-DIA-020..025 | P0 | |
| Warnings.IWarningInfo | `Diagnostic` | FR-DIA-001..009 | P0 | Type maps to `Category`, description to `Message`; no send method needed |
| Warnings.ReturnAction | `DiagnosticAction` | FR-DIA-020, FR-DIA-045 | P0 | Continue and Abort |
| Warnings.WarningType | `DiagnosticCategory` | FR-DIA-004 | P0 | All six values map, plus seven more categories |
| Warnings.IKnownIssueWarningInfo | `Diagnostic` with category `KnownIssue` | FR-DIA-004 | P1 | |
| Warnings.INotImplementedWarningInfo | `Diagnostic` with category `NotImplemented`; `FeatureNotSupportedException` for requested operations | FR-DIA-004, FR-DIA-113 | P0 | |
| Warnings.IObsoletePresLockingBehaviorWarningInfo | Compile-time `[Obsolete]` warnings; category `Obsolete` with reserved code PS0560 | FR-DIA-004 | P3 | PowerSharp has no obsolete locking option |
| Warnings.IPresentationSignedWarningInfo | `Diagnostic` with category `Signature`; the code is allocated by chapter 32 | FR-DIA-004 | P1 | Raised when saving invalidates signatures |

## 12. AI surface

This chapter adds no document operations and no `ElementRef` steps.

### 12.1 DeckView

| Level | Field | Content |
|---|---|---|
| `Full` | `loadDiagnostics` | Array of `{ code, severity, count, message, ref }` from the load summary, sorted by severity then code |
| any | `limits` (in tool and MCP session info, not in `DeckView`) | Name of the preset in effect |

### 12.2 Operation errors

| Code | Meaning | `expected` | `found` | `hint` |
|---|---|---|---|---|
| PSA0501 | An operation would exceed a resource limit | limit name and value | observed value | "Split the work or ask the host to raise the limit" |
| PSA0502 | The batch was cancelled and rolled back | — | — | "Retry the batch" |
| PSA0503 | An external resource was denied by the resolver or sandbox | allowed roots or schemes | target | "Use an embedded image or a path inside the allowed roots" |
| PSA0504 | An external resource was not found | — | target | "Check the path" |
| PSA0505 | An external resource is too large | byte limit | size | "Use a smaller file" |
| PSA0506 | An external resource has an unacceptable media type | accepted media types | detected type | "Use a supported format" |
| PSA0507 | The operation exceeded its time budget | `MaxDuration` | elapsed time | "Split the batch" |

### 12.3 Lint rules

| Rule | Severity | Package | Checks | Suggested fix |
|---|---|---|---|---|
| PSL0501 | warning | core | A linked picture, media file, OLE object or workbook cannot be resolved by the configured resolver (only with `CheckExternalLinks`) | none; chapter 40's inspector can remove or embed links |
| PSL0502 | info | core | The deck depends on external resources (count and kinds), which limits portability | none |
| PSL0503 | warning | core | A linked resource uses a UNC path, a `file:` URI outside the document folder, or a scheme other than http, https or file | none; chapter 40 sanitization |

Requirements: FR-DIA-310 to FR-DIA-314.

## 13. Open questions

1. D-007: ship the `Microsoft.Extensions.Logging` bridge (`PowerSharp.Extensions.Logging`) in 1.0. It needs `Microsoft.Extensions.Logging.Abstractions` on the allow-list for that package only. Default: ship it as P2 if the owner approves. Decides: owner.
2. Preset values in §8.1 are initial estimates. Default: E05 sets `Server` to ten times the 99th percentile of the corpus and `Untrusted` to the 99th percentile. Decides: E05 with owner review.
3. Whether `AllowedSchemes` should include http and https by default (they are still denied unless a caller resolver handles them). Default: included. Decides: security review in E05.
4. Whether `KeepOpen` (file locked for writing by others while the presentation is open) or `CopyToTemp` should be the default for path sources. Default: `KeepOpen`, as spec 01 states. Decides: API review.
5. Localization of diagnostic messages. Default: English only in 1.0, with stable codes for callers to localize. Decides: owner. Tracked as D-022.
6. Process for assigning overflow blocks 42 to 99. Default: a pull request to the registry approved by the lead. Decides: lead. Tracked as D-113.
7. Default preset of options records (threat model gap G-01). FR-DIA-131 makes `Server` the default of every options record, so a caller who loads an untrusted file without choosing a preset gets a compression ratio of 1,000, 8 GiB of total output and 2 GiB of input; only the MCP server and agent tool sessions default to `Untrusted` (FR-DIA-132, P1). Proposed: keep `Server` as the library default, make FR-DIA-132 P0, name the preset explicitly in the quick start and in every `Load` sample, and add an analyzer or documentation rule (E01 owns the `PSR` analyzers) that warns when a `LoadOptions` that reads from a network stream, an HTTP body or an upload leaves `Limits` unset. Decides: owner. Tracked as D-136.
8. Check-then-open race in the file-system sandbox (threat model gap G-07). FR-DIA-261 to FR-DIA-265 canonicalize a path, check it against the roots and then open it, so on a shared machine another process can replace a path component with a link between the check and the open. Proposed: open with no-follow semantics where the platform has them (`O_NOFOLLOW` with component-wise `openat` traversal on Unix, an open that does not follow reparse points on Windows) and verify the final path of the opened handle against the roots; where a platform lacks such a call, document the residual race. The MCP sandbox (FR-AIS-130, [39](39-ai-services-mcp.md) §10 question 8) uses the same helper. Decides: E05 with a security review.
9. Linked resources on save, found by T05.11.01. §3.5 and FR-DIA-243 do not say which resolver `EmbedResolved` uses when saving; SaveOptions has no resolver and LoadOptions.Resources is the only one, so T05.11.02 must choose between the resolver kept from load and a new SaveOptions member. FR-DIA-243 speaks of the save options of chapters 21 to 23, but SaveOptions composes format options rather than being inherited by them; the property is on the core SaveOptions.
10. Embedding linked resources at save, found by T05.11.02. Open question 9 is settled by a new SaveOptions.Resources (ResourceResolutionOptions, deny-all by default) as IR-DIA-002 describes, because a presentation keeps no load-time resolver; LoadOptions.Resources is still an IResourceResolver, so the two option types differ. The §8 catalogue has no code for "link embedded"; PS0538 is used with substitute text, and a dedicated info code would be clearer. With no source path remembered, relative links need SaveOptions.Resources.BaseUri. FR-DIA-243 still names "save options of chapters 21 to 23", while the option lives on SaveOptions.
11. External resource inventory, found by T05.16.01. Hyperlinks are listed with kind Other and IsHyperlink, because section 1 and section 4.12 do not say whether ResourceKind gets a member for them. Not listed yet: the link of an SVG blip (its reader must record it or call NoteExternalResourceGap), hyperlinks in the text of table cells, picture bullets, and notes slides until a slide links to its notes. Media, OLE and charts add their own sources. The raw target of an unknown hyperlink action is listed and may be internal.

