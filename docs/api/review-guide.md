# API review guide

Status: draft for E01 · Task: [T01.03.02](../backlog/E01-architecture-skeleton.md) · Spec: [01 §12](../spec/01-architecture.md#12-public-api-rules) (API1–API12), [01 §3 and §7](../spec/01-architecture.md), [38 §3, §5.1, §6.1, §7](../spec/38-ai-agent-interface.md) · Namespace rules: [namespaces.md](namespaces.md) (NS1–NS9) · Requirement: IR-ARC-003

## 1. Scope, who and when

- **When.** Every change to a `PublicAPI.Unshipped.txt` file is reviewed. That includes a new library project, and any change to a `PublicAPI.Shipped.txt` file (which should not happen outside a release). Changes to [namespaces.md](namespaces.md) and to this guide are reviewed the same way.
- **Who.** The author fills in the checklist in the PR. A maintainer other than the author reviews it; nobody signs off their own API. Changes to the namespace table and to the rules in this guide also need the owner (the approver of D-006). The spec does not name the reviewers, so this is the working default.
- **Where it is linked.** The PR template ([.github/pull_request_template.md](../../.github/pull_request_template.md)) has an "API review" section that links here.

## 2. Procedure

1. The author reads the diff of each `PublicAPI.Unshipped.txt` and ticks the checklist items in section 3 that apply. A violation is either fixed or recorded as a deviation (step 4).
2. The reviewer repeats the check for each item. For every item, the reviewer relies on the listed analyzer if there is one, and checks by hand otherwise.
3. The build must pass with `PublicApiAnalyzers` on. RS0016 and RS0017 are errors, so an undeclared member fails the build.
4. A deviation from API1–API12 or NS1–NS9 needs a spec change or an ADR in the same PR, plus a decision entry. It is never accepted silently.
5. The reviewer records the sign-off as described in section 7.

## 3. Checklist

"Enforced by" names the analyzer or test that catches the item automatically. "Manual" means the reviewer must check it. Analyzers marked as planned come from T01.03.03.

| ID | Rule (one line) | How to check | Enforced by |
|---|---|---|---|
| API1 | PascalCase names; no Hungarian prefixes; no abbreviations except Pdf, Xps, Svg, Html, Rgb, Emu. | Read every new name. Interface `I` prefixes and the `Async` suffix are allowed. | Manual; `.editorconfig` naming rules if set (T02.01.04) |
| API2 | Nullable reference types are on, and public API never returns a `null` collection. | Check `<Nullable>` in the project. Check that collection returns are never null. | Compiler nullable warnings; manual for the collection rule |
| API3 | Model types are `sealed` classes; small immutable values are `readonly record struct`. | Each new public type is `sealed`, or is a `readonly record struct` for a value. | PSR001 (non-sealed model without `[ModelHierarchy]`); manual otherwise |
| API4 | Collections are `IReadOnlyList<T>` with explicit `Add…`, `Insert…`, `Remove…`, `Move…` methods. No settable collection property. | No public `set` or `init` on a collection-typed property. No `List<T>`, `IList<T>` or array in a public signature for a collection that the caller owns. | PSR002; manual for the mutation-method shape |
| API5 | Units are explicit in types (`Length`, `Angle`, `Ratio`). New API takes no bare `float` or `double` points. Conversion helpers exist for points, inches, centimeters, millimeters and pixels at a DPI. | Each measurement in the signature uses a unit type. Check that the conversions exist. | PSR003 (`float`/`double` named like a length or angle); manual for the rest |
| API6 | Long-running operations take `CancellationToken` and report `IProgress<T>`. Async overloads only for I/O entry points (load, save, export to a stream). | Each async method takes a `CancellationToken`. No async overload for pure CPU work. | PSR005 (async method without `CancellationToken`); manual for progress and for the I/O-only rule |
| API7 | Binary inputs accept `Stream`, `ReadOnlyMemory<byte>` and a file path. Outputs write to a `Stream` or a path. | Check the parameter types of each load or save method. | Manual |
| API8 | Options are records. A method has at most one options parameter. | Options types are `sealed record`. Count the options parameters per method. | Manual |
| API9 | Every public member has XML documentation with at least `summary`. `remarks` cite the standard clause when the behaviour follows one. | Build with documentation generation on and check each member. See section 5. | Compiler CS1591 when documentation generation is on and treated as an error for libraries (set in T02.01.02); manual for content |
| API10 | Public API is baselined with `PublicApiAnalyzers`. Changes need API review. | Every library project has `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt`. Each new member appears in `Unshipped`. This review is the "changes need API review" step. | RS0016, RS0017 (T01.03.01) |
| API11 | Advanced APIs carry `[EditorBrowsable(EditorBrowsableState.Advanced)]`. Experimental APIs carry `[Experimental("PSEXP###")]` with an ID that is not used elsewhere. | Look for low-level types and members, and for experimental ones. Check the ID is unique and listed in the sign-off. | Manual; ID uniqueness by the reviewer |
| API12 | No public type from `System.Drawing`. Colour interop helpers may live in an optional package. | No `System.Drawing` type in any public signature. | RS0030 through the banned-symbol configuration (T01.02.02); PSR004 |
| NS1 | One namespace, one assembly. No split namespaces. | A new namespace appears in exactly one assembly in [namespaces.md](namespaces.md) §3. | Manual against namespaces.md §3; the layering test (T01.02.01) checks references |
| NS2 | Each assembly other than the document core owns its name as a prefix. | The namespace starts with the owning assembly's name. Sub-namespaces below it are added to §3 in the same change. | Manual against §3 |
| NS3 | A sub-namespace belongs to another assembly only when that assembly is named after it (the carve-outs of NS3). The parent never defines types in a carve-out. | Check each carve-out list entry against the assembly name. | Manual; the layering test for references |
| NS4 | The document core owns `PowerSharp` and only the sub-namespaces listed for it in §3. No wildcard. | A new core namespace has a row in the table and was reviewed. | Manual |
| NS5 | No document-core namespace starts with a first segment owned by another assembly (for example `Text`, `Graphics`, `Imaging`). | Read the first segment after `PowerSharp.` against the NS5 list. | Manual |
| NS6 | A namespace segment never equals a type name in the same parent. | Compare each new namespace segment with the types of its parent. | Manual (not in PSR001–PSR005) |
| NS7 | A higher-layer feature adds core API as extension members in its own namespace. The core gains no namespace for them. | A higher-layer extension method lives in the feature namespace, not in a core namespace. | Manual |
| NS8 | A lower-layer namespace is never re-declared by a higher layer. | Search the new namespace names against the owning assembly. | Manual; the layering test for references |
| NS9 | Non-library projects expose no public library API, except the test kits in namespaces.md §3. | Non-library projects have no public types outside their test kit. They have no `PublicAPI` baseline. | Manual; T01.03.01 limits baselines to libraries |

### Library code rules (PSR006 and PSR007)

Two analyzers run on every library project next to PSR001–PSR005 but check library code, not public API shape. They are errors, so the build fails and the reviewer has nothing to check by hand. A justified exception is a local `#pragma warning disable` with the reason on the same line.

| Rule | What it reports | Requirement | How to fix |
|---|---|---|---|
| PSR006 | A number formatted or parsed with the host culture: `ToString`, `TryFormat`, `Parse` and `TryParse` on numeric types, `Convert.ToString` of numbers and `Convert.To<Number>(string)`, `string.Format` and `StringBuilder.AppendFormat` with numeric arguments, and interpolated strings with numeric holes. A call that passes `CultureInfo.InvariantCulture`, `NumberFormatInfo.InvariantInfo` or `DateTimeFormatInfo.InvariantInfo` is accepted, and so are hexadecimal formats of integers and `Convert` overloads with an explicit base. | FR-CORE-300, TR-CORE-016 | Use `InvariantFormat` or `OoxmlValues`, or pass `CultureInfo.InvariantCulture`. Format an interpolated hole with `InvariantFormat` or build the string with `string.Create(CultureInfo.InvariantCulture, $"...")`. |
| PSR007 | A `Regex` constructor, static `Regex` method or `[GeneratedRegex]` attribute without a finite match timeout (`Regex.InfiniteMatchTimeout` and `Timeout.InfiniteTimeSpan` count as none). | NFR-NFR-173 | Pass `TimeSpan.FromMilliseconds(200)` (the default of NFR-NFR-173) and add `RegexOptions.NonBacktracking` where the pattern has no back-references or look-around. |

How the rules split with the other checks. `eng/BannedSymbols.txt` (RS0030) bans the sources of ambient culture (`CultureInfo.CurrentCulture`, `Thread.CurrentCulture`, `StringComparison.CurrentCulture`, `new StringWriter()`) and the compiler analyzers CA1304 and CA1305 report calls that omit a provider. PSR006 does not repeat those sources. It adds numeric interpolation holes, `Convert.To<Number>(string)`, and the requirement that the provider is provably invariant: CA1305 accepts any non-null provider, such as `new CultureInfo("de-DE")`. A call such as `n.ToString()` is reported by both CA1305 and PSR006.

## 4. AI-first check (AGENTS.md rule 4)

A feature is not done until its operations, `DeckView` fields and lint rules exist (AP9, FR-ARC-091). When a PR adds public API that makes a deck feature available, the reviewer also checks:

- **Operations.** Each capability has an operation with a JSON schema and a validator (spec 38 §6.1, AI1). The operation name is unique across chapters (spec 38 §6, schema export S38.10).
- **DeckView.** Each new element or property is shown in the representation at the right detail level (spec 38 §5.1), and every node carries its `ref` (AI2).
- **Lint.** The feature has the lint rules it needs (spec 38 §7). Each rule has a `PSL` code, a severity and a `suggestedOps` where a fix is mechanical. Operation errors use `PSA` codes (AI5).
- **Safety.** Text that comes from a document stays in data fields and cannot trigger an operation (AI8).

If one of these is missing, the PR either adds it or names the task that will add it. The reviewer does not approve a feature with a missing item silently.

## 5. XML documentation

- Every public and protected member has a `<summary>`. The summary says what the member does and any unit it uses (for example "in points").
- `<remarks>` cite the standard clause the behaviour follows, by document and clause number (for example an ECMA-376 part and clause). Do not paste standard text.
- `<param>`, `<returns>` and `<exception>` are added where the caller needs them. A `<exception>` is listed for each documented exception type.
- Documentation never names or links to Aspose material. This follows the clean-room rule (ADR-0006).

## 6. Naming and shapes

Right and wrong shapes. The snippets show shapes, not final names. Names follow the chapter that owns the type.

**Units (API5).** Wrong: a bare float in a new signature.

```csharp
public void SetWidth(float points);            // wrong: bare float, unit unclear
```

Right: the unit is in the type, and the conversion helper is public.

```csharp
public void SetWidth(Length width);            // right: unit is explicit
// Length.FromPoints(12) converts at the call site (helpers per chapter 04)
```

**Model types (API3).** Wrong: an open model class.

```csharp
public class Shape { /* ... */ }               // wrong: not sealed
```

Right:

```csharp
public sealed class Shape { /* ... */ }        // right: sealed model
public readonly record struct Ratio(double Value); // right: small immutable value
```

**Collections (API4).** Wrong: a settable collection.

```csharp
public List<Slide> Slides { get; set; }        // wrong: mutable, settable, nullable
```

Right: a read-only view and explicit mutators, never null.

```csharp
public IReadOnlyList<Slide> Slides { get; }    // right: read-only view
public Slide AddSlide(SlideLayout layout);     // right: explicit mutation
public void MoveSlide(int from, int to);       // right: explicit mutation
```

**Options (API8).** Wrong: many parameters.

```csharp
public void Save(string path, bool embedFonts, int dpi, bool compress); // wrong
```

Right: one options record, with validation in the record.

```csharp
public sealed record SaveOptions
{
    public bool EmbedFonts { get; init; }
    public int Dpi { get; init; } = 96;
}

public void Save(string path, SaveOptions? options = null);            // right
```

**Async (API6).** Right: a cancellation token and progress on an I/O entry point.

```csharp
public Task SaveAsync(
    Stream destination,
    SaveOptions? options = null,
    IProgress<ProgressInfo>? progress = null,
    CancellationToken cancellationToken = default);                     // right
```

**Experimental and advanced (API11).** Right: the attributes, with an ID that is unique.

```csharp
[Experimental("PSEXP001")]
public sealed class PreviewLayout { /* ... */ }                         // right

[EditorBrowsable(EditorBrowsableState.Advanced)]
public void SetRawPartXml(string partName, string xml);                 // right
```

## 7. Recording the sign-off

The sign-off is a decision entry in [docs/decisions.md](../decisions.md), added to the table as its header describes, with:

- the next free ID: the highest ID in the file plus one (D-135 is the highest at the time of writing, so D-136 is next, but check the file first);
- the source: the task and the PR number, for example `T01.03.02 review of PR #123`;
- the rules checked (API1–API12, NS1–NS9 and the AI-first check) and the result: approved, approved with changes, or rejected;
- any `PSEXP` IDs and any deviations, each with its own decision reference;
- the reviewer and the date.

A sign-off that is not recorded does not count. Changes that touch the namespace table or this guide also record the owner's approval.
