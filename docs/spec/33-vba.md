# 33. VBA projects

Status: Draft 0.1 · Area code: VBA · Epic: [E33](../backlog/E33-vba.md) · Depends on: [01](01-architecture.md), [05](05-diagnostics-limits-resources.md), [06](06-packaging.md), [07](07-document-model.md), [21](21-pptx-io.md), [22](22-ppt-binary-io.md), [32](32-security.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope: reading, editing and writing embedded Visual Basic for Applications (VBA) projects as data, per [MS-OVBA], for macro-enabled presentations:

- The VBA project model: modules (standard, class, document, designer) with their source text and type, project properties (name, constants, references, code page, version, lock and visibility state), and references of every kind (registered type library, project, control, twiddled control).
- Parsing the project storage: the `dir` stream (compressed records), module streams (compressed source with a `PerformanceCache` prefix), the `PROJECT` and `PROJECTwm` streams, the MS-OVBA compression and decompression algorithm, and code pages for the `MBCS` text.
- Creating new VBA projects for macro-enabled formats; writing source-only streams so PowerPoint recompiles on open; placing `vbaProject.bin` with the right content type and relationship; removing the project with a warning when saving to a macro-free format.
- PPT storage of the VBA project (through [22](22-ppt-binary-io.md)).
- Designer (`UserForm`) storages and project-protection streams, preserved verbatim.
- VBA signatures (legacy, agile and V3 signature streams): recognized and preserved when the project is unchanged, removed with a warning when it changes, signing as P3.
- Macro hyperlinks (`ppaction://macro`) validated against module members.
- A static macro risk report (auto-exec entry points, shell and process calls, downloads, suspicious patterns) as data for agents and scanners, never executing code.
- Size limits, a read-mostly agent surface where destructive operations require approval, and tests.

Out of scope here, with pointers:

- Running or compiling VBA. PowerSharp never executes macros (spec [00](00-overview.md) §3).
- Compound-file containers: [06](06-packaging.md) for OPC `vbaProject.bin`, [22](22-ppt-binary-io.md) for the PPT VBA storage.
- The P-code and `PerformanceCache` compiled streams: discarded on write (PowerPoint recompiles from source), preserved only when the project is copied verbatim.
- OPC package signatures and sensitivity labels: [32](32-security.md). This chapter owns VBA project signatures and reports their validity to [32](32-security.md).
- Security scanning that aggregates risk across a deck: chapter 40, which consumes the macro risk report defined here.

## 2. Normative references

The newest published revision is normative (ADR-0008); E00 records it in `docs/standards/README.md`.

| Reference | Used for |
|---|---|
| [MS-OVBA] Office VBA File Format Structure, latest revision: 2.2 (storage and streams), 2.3.1 (`PROJECT` stream), 2.3.3 (`PROJECTwm` stream), 2.3.4 (`vbaProject.bin`: `dir`, module and `_VBA_PROJECT` streams, `PROJECTlk`, `PROJECTwm`), 2.3.4.1 (`PerformanceCache`), 2.3.4.2 (`dir` record structure), 2.4.1 (compression and decompression), 2.4.2 (MBCS and Unicode strings), digital-signature streams | Project structure, records, compression, code pages, signatures |
| [MS-OSHARED] Office Common Data Types, latest revision: 2.3.2 (digital signature structures `VBASigSerializedCertStore`, `DigSigBlob`, `DigSigInfoSerialized`) | VBA signature parsing |
| [MS-OFFCRYPTO], latest revision: VBA digital-signature agile and V3 schemes | Agile and V3 VBA signatures |
| [MS-CFB] Compound File Binary File Format, latest revision | The project storage (through [06](06-packaging.md)) |
| ECMA-376-1:2016, Part 1; [MS-PPTX]; [MS-OI29500] | `vbaProject.bin` part, content types, relationships, `ppaction://macro` |
| RFC 5652 (CMS), RFC 5280 (X.509) | Signature content (verified by [32](32-security.md) primitives) |
| Windows code pages (via `System.Text.Encoding.CodePages`) | MBCS text decoding |

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| VBA project | The container of modules, references and properties, stored as a compound file (`vbaProject.bin` for OOXML, the `VbaProjectStg` for PPT) |
| Module | A named code unit; kind is standard (procedural), class, document (code-behind the presentation or a slide) or designer (a `UserForm`) |
| `dir` stream | The compressed project information stream: code page, name, constants, references, module list, offsets |
| Module stream | A per-module stream whose source text (compressed, MBCS) starts at the `TextOffset` from the `dir` stream, preceded by the `PerformanceCache` (compiled P-code) |
| `PROJECT` stream | A text stream of `name=value` lines describing modules, protection state and properties, read by the VBA host |
| `PROJECTwm` stream | Module name map: MBCS name and UTF-16 name pairs |
| Compression | The [MS-OVBA] 2.4.1 run-length algorithm over 4096-byte chunks with a chunk header and copy and literal tokens |
| Source-only write | Writing the project with valid source streams but an empty or minimal `PerformanceCache`, so the host recompiles |
| Macro risk report | A static analysis of module source that flags patterns of interest; data only |

### 3.2 Model types (illustrative)

```csharp
namespace PowerSharp.Vba;

public sealed class VbaProject                            // Presentation.VbaProject (null when none)
{
    public string Name { get; set; }                      // VBA identifier rules
    public VbaModuleCollection Modules { get; }
    public VbaReferenceCollection References { get; }
    public int CodePage { get; }                          // from dir; drives MBCS decode and encode
    public VbaProjectVersion Version { get; }
    public string? Description { get; set; }
    public string? HelpFile1 { get; set; }
    public string? HelpFile2 { get; set; }
    public int HelpContextId { get; set; }
    public VbaProjectConstant[] Constants { get; }        // conditional compilation constants
    public bool IsLocked { get; }                         // CMG/DPB/GC protection present (read-only, preserved)
    public bool IsVisible { get; }                        // PROJECT stream visibility
    public VbaSignatureSet Signatures { get; }            // legacy, agile, V3 (read, verify, preserve)
    public MacroRiskReport Analyze(MacroAnalysisOptions? options = null);
    public byte[] ToBinary();                             // the vbaProject.bin bytes
    public static VbaProject FromBinary(ReadOnlyMemory<byte> data, VbaReadOptions? options = null);
}

public abstract class VbaModule                           // sealed subclasses below
{
    public string Name { get; }
    public VbaModuleKind Kind { get; }                    // Standard, Class, Document, Designer
    public string SourceCode { get; set; }                // decoded source; MUST use CRLF line endings
    public int? DocumentModuleCookie { get; }             // document modules
    public bool IsPrivate { get; }                         // class/document attribute
    public PreservedContent? DesignerStorage { get; }     // designer modules: the form storage, preserved
}
public enum VbaModuleKind { Standard, Class, Document, Designer }

public sealed class VbaModuleCollection : IReadOnlyList<VbaModule>
{
    public VbaStandardModule AddStandardModule(string name);
    public VbaClassModule AddClassModule(string name);
    public bool Remove(string name);
    public VbaModule? Find(string name);
}

public abstract class VbaReference { public string Name { get; set; } }
public sealed class VbaRegisteredReference : VbaReference  // Libid, path, major/minor, lcid
{ public string LibId { get; set; } public uint MajorVersion { get; } public uint MinorVersion { get; } public uint Lcid { get; } }
public sealed class VbaProjectReference : VbaReference     // reference to another VBA project (Libid absolute/relative)
{ public string LibIdAbsolute { get; set; } public string LibIdRelative { get; set; } }
public sealed class VbaControlReference : VbaReference     // OLE control (twiddled + extended Libids)
{ public string LibIdTwiddled { get; set; } public string LibIdExtended { get; set; } public Guid OriginalTypeLib { get; } public uint Cookie { get; } }

public sealed class VbaReferenceCollection : IReadOnlyList<VbaReference>
{
    public VbaRegisteredReference AddRegistered(string name, string libId);
    public VbaProjectReference AddProject(string name, string libIdAbsolute, string libIdRelative);
    public bool Remove(VbaReference reference);
}

public sealed record VbaReadOptions(bool AnalyzeOnLoad = false);
public sealed record VbaWriteOptions                       // SaveOptions.Vba
{
    public VbaRemovalPolicy OnMacroFreeFormat { get; init; } = VbaRemovalPolicy.RemoveWithWarning;
    public bool PreserveSignaturesWhenUnchanged { get; init; } = true;
    public VbaSignatureRequest? Signature { get; init; }
}
public sealed record VbaSignatureRequest(X509Certificate2 Certificate)
{
    public HashAlgorithmName Hash { get; init; }            // SHA-256, SHA-384 or SHA-512
}
public enum VbaRemovalPolicy { RemoveWithWarning, Fail }
```

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-VBA-001 | `VbaProject`, `VbaModule` (sealed subclasses per kind), `VbaModuleCollection`, the `VbaReference` hierarchy and `VbaReferenceCollection` MUST exist as in section 3.2, reached through `Presentation.VbaProject`, with `IReadOnlyList<T>` plus explicit mutation methods (API4). | P0 | M5 | A |
| IR-VBA-002 | `VbaModule.SourceCode` MUST be the decoded source with CRLF line endings; setting it MUST accept LF or CRLF and store CRLF. | P0 | M5 | U |
| IR-VBA-003 | `VbaReadOptions` and `VbaWriteOptions` MUST be sealed records validated on construction, composed into `LoadOptions` and `SaveOptions`. | P0 | M5 | U, A |
| IR-VBA-004 | `VbaProject.FromBinary` and `ToBinary` MUST round-trip a project's bytes losslessly when no edits occur (verbatim), and MUST produce source-valid bytes after edits. | P0 | M5 | R |

## 4. Functional requirements

### 4.1 Locating and storing the project

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-VBA-001 | The PPTX reader MUST find the VBA project through the package relationship `http://schemas.microsoft.com/office/2006/relationships/vbaProject` to the part with content type `application/vnd.ms-office.vbaProject`, open its bytes as a compound file, and attach the parsed project to `Presentation.VbaProject`. | P0 | M5 | U |
| FR-VBA-002 | The PPT reader MUST hand the `VbaProjectStg` bytes (located by [22](22-ppt-binary-io.md)) to the same parser. | P0 | M5 | U |
| FR-VBA-003 | A presentation without a VBA project MUST expose `VbaProject` as null; adding modules MUST create a project with a default name and the host code page. | P0 | M5 | U |
| FR-VBA-004 | The VBA project bytes MUST be read lazily from the blob store: the compound file is opened and the `dir` stream parsed on first access to `VbaProject`, and module source on first access to a module. | P0 | M5 | B |
| FR-VBA-005 | Streams and storages inside the project that this chapter does not map (designer storages, `PROJECTlk` lock stream, custom host streams, signature streams) MUST be preserved verbatim with their names and attached to the project or module they belong to. | P0 | M5 | R |
| FR-VBA-006 | A `vbaData.xml` part (the macro customization part) related to the presentation MUST be preserved and re-emitted unchanged. | P1 | M5 | R |

### 4.2 Compression

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-VBA-010 | The reader MUST implement [MS-OVBA] 2.4.1 decompression: a `0x01` signature byte, then compressed chunks each with a 2-byte header (`CompressedChunkSize` − 3 in the low 12 bits, `CompressedChunkFlag` bit 15, signature bits), containing literal and copy tokens whose `CopyToken` bit split depends on the position in the 4096-byte decompressed chunk. | P0 | M5 | U |
| FR-VBA-011 | An uncompressed chunk (flag 0) MUST be copied as exactly 4096 bytes, and the last chunk MUST be allowed to be shorter. | P0 | M5 | U |
| FR-VBA-012 | A `CompressedChunkSize` that overruns the input, a copy token whose offset points before the chunk start, or a decompressed size beyond the limit MUST raise `CorruptDocumentException` with `PS3301`. | P0 | M5 | U, F |
| FR-VBA-013 | The writer MUST implement [MS-OVBA] 2.4.1 compression producing output a conforming decompressor restores exactly; it MAY emit maximally compressed or stored chunks, and output MUST be deterministic. | P0 | M5 | U |
| FR-VBA-014 | Decompression and compression MUST operate on pooled buffers and MUST NOT allocate per token. | P1 | M5 | B |

### 4.3 The `dir` stream

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-VBA-020 | The reader MUST decompress the `dir` stream and parse the `PROJECTINFORMATION` records: `PROJECTSYSKIND`, `PROJECTCOMPATVERSION`, `PROJECTLCID`, `PROJECTLCIDINVOKE`, `PROJECTCODEPAGE`, `PROJECTNAME`, `PROJECTDOCSTRING` (with its Unicode record), `PROJECTHELPFILEPATH` (both paths), `PROJECTHELPCONTEXT`, `PROJECTLIBFLAGS`, `PROJECTVERSION` (`VersionMajor`, `VersionMinor`), `PROJECTCONSTANTS` (with its Unicode record). | P0 | M5 | U |
| FR-VBA-021 | The code page from `PROJECTCODEPAGE` MUST be used to decode every MBCS string in the project through `System.Text.Encoding.CodePages`; an unavailable code page MUST fall back to the system ANSI page with `PS3302`. | P0 | M5 | U |
| FR-VBA-022 | `PROJECTREFERENCES` MUST be parsed: each reference has an optional `REFERENCENAME` (MBCS and Unicode) followed by `REFERENCEREGISTERED`, `REFERENCEPROJECT`, `REFERENCECONTROL` (with its twiddled and extended `Libid`s, `REFERENCEORIGINAL`, name record and cookie) or the original-type-lib form; each MUST map to the matching `VbaReference` subclass. | P0 | M5 | U |
| FR-VBA-023 | `PROJECTMODULES` MUST be parsed: `PROJECTCOOKIE`, the module count, and per module a `MODULENAME` (MBCS), `MODULENAMEUNICODE`, `MODULESTREAMNAME` (MBCS and Unicode), `MODULEDOCSTRING`, `MODULEOFFSET` (`TextOffset`), `MODULEHELPCONTEXT`, `MODULECOOKIE`, the `MODULETYPE` (procedural 0x21 or document/class 0x22), and the optional `MODULEREADONLY` and `MODULEPRIVATE` records. | P0 | M5 | U |
| FR-VBA-024 | The module kind MUST be determined as: document when the `PROJECT` stream lists it under `Document=`, designer when it has a designer storage and `BaseClass=`, class when `MODULETYPE` is 0x22 and the `PROJECT` stream lists it under `Class=`, and standard when `MODULETYPE` is 0x21 under `Module=`. | P0 | M5 | U |
| FR-VBA-025 | Records with an unknown id MUST be skipped using their size field and preserved so the project round-trips; a size that overruns the stream MUST raise `PS3303`. | P0 | M5 | U, F |
| FR-VBA-026 | The reader MUST tolerate the two documented `PROJECTCOMPATVERSION` presence variants and the optional records that older producers omit. | P1 | M5 | U |

### 4.4 Module streams and source

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-VBA-040 | For each module, the reader MUST locate the module stream by its stream name, treat bytes before `TextOffset` as the `PerformanceCache` (kept only for verbatim copy, never parsed), and decompress the source starting at `TextOffset`. | P0 | M5 | U |
| FR-VBA-041 | The decompressed source MUST be decoded with the project code page, line endings normalized to CRLF, and attribute lines (`Attribute VB_Name`, `VB_Base`, `VB_GlobalNameSpace`, `VB_Creatable`, `VB_PredeclaredId`, `VB_Exposed`, `VB_Customizable`, `VB_TemplateDerived`) kept as part of the source. | P0 | M5 | U |
| FR-VBA-042 | `VbaModule.SourceCode` MUST expose the full module text including attribute lines; the module name MUST come from `MODULENAME` and MUST equal the `VB_Name` attribute (a mismatch is repaired to `MODULENAME` with `PS3304`). | P0 | M5 | U |
| FR-VBA-043 | The reader MUST NOT require the `PerformanceCache` to be valid; a module with no source bytes after `TextOffset` MUST yield an empty module. | P0 | M5 | U |
| FR-VBA-044 | Designer module storages (the `UserForm` storage with its `\003VBFrame`, `f` and `o` streams and embedded controls) MUST be preserved verbatim as the module's `DesignerStorage` and re-emitted unchanged. | P0 | M5 | R |
| FR-VBA-045 | Non-ASCII identifiers and string literals in source MUST survive the decode and encode round-trip under the project code page; characters not representable in that code page when writing MUST raise `PS3305` naming the module. | P1 | M5 | U |

### 4.5 The `PROJECT` and `PROJECTwm` streams

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-VBA-060 | The `PROJECT` stream MUST be decoded with the code page and parsed as `name=value` lines: `ID` (the project GUID), `Document`, `Module`, `Class`, `BaseClass`, `Package`, `HelpFile`, `ExeName32`, `Name`, `HelpContextID`, `Description`, `VersionCompatible32`, `CMG`, `DPB`, `GC`, and the `[Host Extender Info]` and `[Workspace]` sections. | P0 | M5 | U |
| FR-VBA-061 | The `CMG`, `DPB` and `GC` values (encrypted project properties, including the lock and visibility state) MUST be preserved verbatim; the project MUST be reported as locked when a non-empty `DPB` is present (`IsLocked` true), and loading a locked project's source MUST still succeed because the source streams are not encrypted. | P0 | M5 | U |
| FR-VBA-062 | The `[Host Extender Info]` and `[Workspace]` sections MUST be preserved verbatim. | P0 | M5 | R |
| FR-VBA-063 | The `PROJECTwm` stream MUST be parsed as MBCS-name and Unicode-name pairs terminated by a pair of empty names, and used to confirm module names; on save it MUST be regenerated from the module names. | P0 | M5 | U |
| FR-VBA-064 | `Document=<name>/&H<cookie>` lines MUST set each document module's cookie, and the presentation's own document module (the one bound to the `ThisPresentation`-style host) MUST be identified for macro resolution. | P1 | M5 | U |

### 4.6 Editing and writing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-VBA-080 | Adding a standard or class module MUST create its stream, `dir` records and `PROJECT` entry, with a valid default attribute header (`Attribute VB_Name = "<name>"`, and for classes `VB_Exposed`, `VB_Creatable`, `VB_PredeclaredId`, `VB_GlobalNameSpace` false). | P0 | M5 | U |
| FR-VBA-081 | Module names MUST be validated as VBA identifiers (letter or allowed lead, then letters, digits or underscore, at most 31 characters, not a reserved word), unique within the project case-insensitively; an invalid or duplicate name MUST throw `ArgumentException`. | P0 | M5 | U |
| FR-VBA-082 | Removing a module MUST remove its stream, `dir` records, `PROJECT` and `PROJECTwm` entries, and MUST refuse to remove a document module (the presentation and slide code-behind) with `InvalidOperationException`. | P0 | M5 | U |
| FR-VBA-083 | Adding or removing references MUST update `PROJECTREFERENCES` and the `PROJECT` stream; a registered reference MUST accept a `Libid` of the documented form, and a malformed `Libid` MUST throw `ArgumentException`. | P1 | M5 | U |
| FR-VBA-084 | The writer MUST produce a compound file with `PROJECT`, `PROJECTwm`, `dir` (compressed), a `VBA` storage holding `_VBA_PROJECT`, `dir` and the module streams, and the preserved designer storages and host streams, with the storage and stream structure [MS-OVBA] requires. | P0 | M5 | U, C |
| FR-VBA-085 | On write, module streams MUST contain the compressed source at `TextOffset` with a minimal `PerformanceCache` (the `_VBA_PROJECT` stream written as the version stub that signals "recompile", `TextOffset` set accordingly), so PowerPoint recompiles P-code on open; the compiled cache MUST NOT be fabricated. | P0 | M5 | U, C |
| FR-VBA-086 | When the project is unchanged since load, the writer MUST copy the original project bytes verbatim (preserving the `PerformanceCache` and signatures); any module, reference or property edit MUST switch that module's project to the source-only write. | P0 | M5 | R |
| FR-VBA-087 | The `dir` stream's `PROJECTCODEPAGE` MUST be kept on edit unless every string is ASCII, in which case the writer MAY keep the loaded code page; new projects MUST use code page 1252 unless the host sets another. | P1 | M5 | U |
| FR-VBA-088 | `ToBinary()` MUST return exactly the bytes the writer would embed, and `FromBinary(ToBinary())` MUST produce an equal project. | P0 | M5 | R |
| FR-VBA-089 | Writing MUST be deterministic (C8): identical project and options produce identical bytes, with no timestamps inside the project. | P0 | M5 | R |
| FR-VBA-090 | The PPTX writer MUST emit the `vbaProject.bin` part with its content type and relationship, change the main part content type to the macro-enabled type (`application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml` for PPTM) and refuse to write a project into a macro-free content type (PPTX) unless the format is macro-enabled. | P0 | M5 | U, C |
| FR-VBA-091 | The PPT writer MUST embed the project as the `VbaProjectStg` persist object ([22](22-ppt-binary-io.md)). | P1 | M5 | U |

### 4.7 Removal on macro-free save

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-VBA-100 | Saving a presentation that has a VBA project to a macro-free format (PPTX, PPSX, POTX, ODP, OTP, FODP) MUST, with `VbaRemovalPolicy.RemoveWithWarning` (the default), drop the project, the `vbaProject.bin` part, the `vbaData.xml` part and macro hyperlinks, and report `PS3306` once; with `Fail`, it MUST raise `FeatureNotSupportedException` before any output. | P0 | M5 | U |
| FR-VBA-101 | Removing the project MUST also reset macro-triggering actions (shape and text `ppaction://macro` hyperlinks, action buttons with macro actions) to no action and report each as part of `PS3306`. | P0 | M5 | U |
| FR-VBA-102 | Saving the same presentation to a macro-enabled format MUST keep the project. | P0 | M5 | U |
| FR-VBA-103 | `Presentation.VbaProject = null` (or a `RemoveVbaProject()` convenience) MUST remove the project in the model and MUST be the explicit way to drop macros while staying in a macro-enabled format. | P1 | M5 | U |

### 4.8 Signatures

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-VBA-120 | The reader MUST recognize the three VBA signature streams: the legacy `_VBA_PROJECT_CUR/PROJECT/\003VBASigSerializedCertStore`-style signature (the `DigSigBlob` in the `_signatures`-equivalent stream named `\001CompObj`-adjacent per [MS-OVBA]), the agile signature stream (`vbaProjectSignatureAgile.bin` for OOXML, the matching storage for binary), and the V3 signature stream (`vbaProjectSignatureV3.bin`). | P0 | M5 | U |
| FR-VBA-121 | For OOXML, the signature parts MUST be found by their relationships (`.../relationships/vbaProjectSignature`, `.../vbaProjectSignatureAgile`, `.../vbaProjectSignatureV3`) and content types, and attached to the project. | P0 | M5 | U |
| FR-VBA-122 | Each signature's certificate and signer MUST be parsed from the serialized certificate store and the CMS content ([MS-OSHARED] 2.3.2), and exposed as a `DigitalSignature` of kind `VbaProject` with validity reported through the verification primitives of [32](32-security.md). | P1 | M5 | U |
| FR-VBA-123 | Verification MUST compute the content hash the scheme defines (the legacy scheme over the normalized source, the agile and V3 schemes over their specified content buffers) and compare it with the signed hash, reporting the digest and signature algorithms and SHA-1 use as weak (`PS3307`). MD5 of the legacy scheme is reported as weak too. [MS-OFFMACRO] and its second part do not describe the layout of the signature parts, so both known forms of the header are read. No scheme covers the compiled code of a project. | P1 | M5 | U |
| FR-VBA-124 | All three signature streams and parts MUST be preserved verbatim and re-emitted when the project is written verbatim (unchanged). | P0 | M5 | R |
| FR-VBA-125 | Any edit to the project MUST invalidate the signatures: the writer MUST drop all signature streams and parts and report `PS3308` (the saved project is unsigned). | P0 | M5 | U |
| FR-VBA-126 | Signing a VBA project MAY be supported (`VbaWriteOptions.Signature`), using caller-supplied certificates and the signing primitives of [32](32-security.md); new signatures MUST use SHA-256 or stronger and write the agile and V3 streams. | P3 | M7 | U |
| FR-VBA-127 | VBA signature validity MUST appear in `Presentation.Security.Signatures` ([32](32-security.md) FR-SEC-174) so one API lists every signature in the deck. | P1 | M5 | U |

### 4.9 Macro hyperlinks and actions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-VBA-140 | A `ppaction://macro?name=<macro>` hyperlink or action MUST be exposed with its macro name; the name MUST be resolvable to a public `Sub` or `Function` in a standard module, and an unresolved name MUST be reported as `PS3309` (warning) without failing the load. | P1 | M5 | U |
| FR-VBA-141 | Removing a module or the project MUST update or clear macro hyperlinks that target it (FR-VBA-101). | P1 | M5 | U |
| FR-VBA-142 | `VbaProject.Macros` MUST enumerate the public procedures of standard modules (name, module, parameter count, whether it matches an auto-run name) by a lightweight source scan, without compiling. | P1 | M5 | U |

### 4.10 Macro risk report

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-VBA-160 | Enhancement: `VbaProject.Analyze` MUST return a `MacroRiskReport` computed by a static, non-executing scan of module source, reporting findings with a category, severity, module, 1-based line, the matched text and a short explanation. | P1 | M5 | U |
| FR-VBA-161 | The scan MUST flag auto-execution entry points: procedures named `Auto_Open`, `Auto_Close`, `Auto_Exec`, `AutoExec`, and the PowerPoint event handlers `OnSlideShowPageChange`, `OnSlideShowTerminate` and document or application event handlers in document and class modules (`Document_Open`, `*_Activate`, `App_*`). | P1 | M5 | U |
| FR-VBA-162 | The scan MUST flag process and shell execution: `Shell`, `CreateObject("WScript.Shell")`, `.Run`, `.Exec`, `CreateObject("Shell.Application")`, `VBA.Interaction.Shell`, and `CreateObject`/`GetObject` of `Scripting.FileSystemObject`, `Outlook.Application`, `Word.Application` and similar automation targets. | P1 | M5 | U |
| FR-VBA-163 | The scan MUST flag network and download patterns: `MSXML2.XMLHTTP`, `WinHttp.WinHttpRequest`, `InternetExplorer.Application`, `URLDownloadToFile`, `ADODB.Stream`, and raw socket or `Declare` of `urlmon`/`wininet`/`ws2_32` functions. | P1 | M5 | U |
| FR-VBA-164 | The scan MUST flag dynamic code and evasion: `Application.Run` with a computed name, `Eval`, `ExecuteExcel4Macro`, `Environ`, `Chr`-heavy string building (a run of many `Chr(` or `ChrW(` calls above a threshold), base64-looking literals above a length threshold, and `VBProject`/`VBComponents` self-modification. | P1 | M5 | U |
| FR-VBA-165 | The scan MUST flag file-system writes and registry access: `Open ... For Output/Append`, `FileSystemObject.CreateTextFile`, `SaveToFile`, `Kill`, and `RegWrite`/`RegRead` through `WScript.Shell`. | P2 | M5 | U |
| FR-VBA-166 | The scan MUST flag `Private Declare`/`Declare PtrSafe` statements, reporting the library and function, because API declarations are how most malicious macros reach the operating system. | P1 | M5 | U |
| FR-VBA-167 | The scan MUST ignore matches inside comments (lines starting with `'` or `Rem`, and trailing comments) and string context where the pattern is clearly data, but MUST NOT attempt full parsing; it is a heuristic and MUST say so. | P2 | M5 | U |
| FR-VBA-168 | The report MUST include a summary (counts per category, highest severity, whether any auto-exec entry point combines with a flagged capability) as structured data for the security scanner of chapter 40 and for agents, and MUST be serializable to JSON and SARIF-ready (chapter 40 owns SARIF output). | P1 | M5 | U |
| FR-VBA-169 | The patterns MUST be data-driven (a versioned rule table with IDs `VBAR001`…), documented, and testable with positive and negative fixtures; PowerSharp MUST NOT claim the report is exhaustive or a malware verdict. | P1 | M5 | U |
| FR-VBA-170 | Analysis MUST never execute, compile or instantiate anything, MUST read only the already-decoded source, and MUST respect the project text limits. | P0 | M5 | A |

## 5. Serialization mapping

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-VBA-001 | `dir` records MUST map to model members as in section 4.3, with each record's id and size written as [MS-OVBA] 2.3.4.2 specifies, in the record order Office writes. | P0 | M5 | U |
| SR-VBA-002 | MBCS strings MUST be encoded and decoded with the project code page; paired Unicode records (`*NAMEUNICODE`, `*DOCSTRINGUNICODE`, `PROJECTCONSTANTSUNICODE`, `PROJECTHELPFILEPATH` second path) MUST be written as UTF-16LE and kept consistent with the MBCS value. | P0 | M5 | U |
| SR-VBA-003 | `MODULETYPE` MUST be written 0x21 for standard modules and 0x22 for class, document and designer modules, with the `PROJECT` stream line (`Module`, `Class`, `BaseClass`, `Document`) distinguishing them. | P0 | M5 | U |
| SR-VBA-004 | `MODULEOFFSET` MUST equal the byte length of the `PerformanceCache` written before the compressed source in that module's stream. | P0 | M5 | U |
| SR-VBA-005 | The `PROJECT` stream MUST be written with CRLF line endings, the sections and keys of section 4.5 in Office's order, preserved `CMG`/`DPB`/`GC` (or omitted for a new unprotected project), and the preserved host-extender and workspace sections. | P0 | M5 | U |
| SR-VBA-006 | The `_VBA_PROJECT` stream MUST be written as the version header [MS-OVBA] 2.3.4.1 defines with a `PerformanceCache` that does not encode compiled state, so the host recompiles; its reserved and version fields MUST match a value PowerPoint accepts (recorded from fixtures). | P0 | M5 | U, C |
| SR-VBA-007 | The OOXML content types MUST be: `application/vnd.ms-office.vbaProject` for `vbaProject.bin`, `application/vnd.ms-word.vbaData+xml`-style `application/vnd.ms-office.vbaProjectSignature` for the legacy signature, and the agile and V3 signature content types; the main document part MUST switch to the macro-enabled media type. | P0 | M5 | U, C |
| SR-VBA-008 | Relationship types MUST be the `vbaProject` relationship from the main part and the signature relationships from `vbaProject.bin`. | P0 | M5 | U |
| SR-VBA-009 | Designer storages and signature streams MUST be written byte-identical to the preserved bytes. | P0 | M5 | R |

## 6. Behaviour and algorithms

### 6.1 Load

1. Open the project compound file from the blob (OOXML part or PPT storage).
2. Decompress and parse `dir`; read `PROJECT` and `PROJECTwm`; build modules, references and properties.
3. Decode each module's source on demand with the code page; preserve designer storages, host streams and signatures.
4. If `AnalyzeOnLoad`, run the risk scan.

### 6.2 Decompression (MS-OVBA 2.4.1)

```
require input[0] == 0x01
while input has a chunk:
    header = read u16 LE; size = (header & 0x0FFF) + 3; flag = (header >> 15) & 1
    if flag == 0: copy next 4096 bytes literally (or fewer for the final chunk)
    else: decode tokens; for each flag byte's 8 tokens:
        literal: copy one byte
        copy: split (length, offset) by the bit count for the current decompressed position; copy length bytes from (pos - offset)
```

Bounds are checked on every read and copy (FR-VBA-012). Compression is the inverse, choosing copy tokens by a hash-chain match within the 4096-byte window and falling back to a stored chunk when that is smaller.

### 6.3 Change tracking and verbatim copy

The project carries an "unchanged since load" flag, cleared by any module, reference or property mutation. On write, an unchanged project is copied verbatim (cache and signatures kept); a changed project is rebuilt source-only and its signatures dropped.

### 6.4 Risk scan

The scan tokenizes each module line into code and comment, then applies the rule table (FR-VBA-161 to FR-VBA-166) with word-boundary and member-access matching, accumulating findings and the summary. It is linear in source length and allocation-light.

## 7. Rendering rules

Not applicable: VBA projects are data and never render. Code-behind never runs during rendering (FR-VBA-170, spec [00](00-overview.md) §3).

## 8. Errors, limits and security

### 8.1 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-VBA-180 | `VbaLimits` MUST bound: project bytes 256 MiB, decompressed stream 128 MiB, decompression expansion ratio 2000:1, modules 10,000, references 10,000, source bytes per module 32 MiB, designer storage 64 MiB, `dir` records 1,000,000, the `PROJECT` and `PROJECTwm` streams 16 MiB each, and all module sources and designer storages of one project together 256 MiB, checked before memory is allocated. The compression reaches about 683:1 at most, so the ratio is a backstop. | P0 | M5 | U |
| FR-VBA-181 | No buffer MUST be allocated from a record size, chunk size or offset before it is validated against the remaining input and the applicable limit. | P0 | M5 | U, F |
| FR-VBA-182 | Loading, editing, writing and analysis MUST never execute, compile, instantiate or JIT VBA, host automation objects or declared native functions. | P0 | M5 | A |
| FR-VBA-183 | Macro source, when surfaced to agents or logs, MUST be treated as untrusted data (section 12); diagnostics MUST NOT include executable context that could be mistaken for instructions. | P0 | M5 | U |
| FR-VBA-184 | Under fuzzing of the compression streams, `dir`, `PROJECT`, `PROJECTwm`, module streams and signature streams, only `CorruptDocumentException`, `ResourceLimitExceededException` or `OperationCanceledException` MUST escape. | P0 | M5 | F |
| FR-VBA-185 | Parsing MUST honour cancellation at least once per module and per 100,000 `dir` records. | P1 | M5 | U |

### 8.2 Diagnostic codes

| Code | Severity | Meaning |
|---|---|---|
| PS3301 | error | VBA compression stream corrupt |
| PS3302 | warning | Project code page unavailable; system ANSI used |
| PS3303 | error | `dir` record overruns the stream |
| PS3304 | warning | Module name and `VB_Name` differ; repaired |
| PS3305 | error | Source contains characters the project code page cannot encode |
| PS3306 | warning | VBA project and macro hyperlinks removed for a macro-free format |
| PS3307 | info | VBA signature uses SHA-1 or MD5 (weak) |
| PS3308 | warning | VBA signatures dropped because the project changed |
| PS3309 | warning | Macro hyperlink targets an unknown procedure |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-VBA-001 | Parsing a 2 MB VBA project (50 modules) MUST take under 40 ms after warm-up, excluding compound-file I/O. | P1 | M5 | B |
| NFR-VBA-002 | Decompression MUST sustain at least 200 MB/s of output on x64 and arm64. | P1 | M5 | B |
| NFR-VBA-003 | Loading a presentation MUST NOT parse the VBA project until `VbaProject` is accessed. | P0 | M5 | B |
| NFR-VBA-004 | The risk scan of a 2 MB project MUST take under 20 ms. | P2 | M5 | B |
| NFR-VBA-005 | All VBA code MUST be NativeAOT and trimming compatible with zero warnings. | P0 | M5 | C |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-VBA-001 | Known-answer tests MUST cover MS-OVBA compression and decompression with the specification's worked examples and random round-trips. | P0 | M5 | U |
| TR-VBA-002 | A corpus of macro-enabled PPTM and PPT fixtures (from PowerPoint, with standard, class, document and designer modules, references of each kind, non-ASCII source, locked projects, and legacy, agile and V3 signatures) MUST round-trip verbatim when unchanged (byte-identical project bytes). | P0 | M5 | R |
| TR-VBA-003 | Edited projects (add, remove and change modules and references) MUST write source-only bytes that PowerPoint opens, recompiles and runs equivalently (manual check on the Windows runner), with signatures dropped. | P0 | M5 | M |
| TR-VBA-004 | Macro-free saves MUST drop the project and macro hyperlinks with `PS3306`, and macro-enabled saves MUST keep them, verified by reload. | P0 | M5 | R |
| TR-VBA-005 | Signature parsing MUST be tested against PowerPoint-signed fixtures for all three schemes, including a tampered copy that verifies as invalid. | P1 | M5 | U |
| TR-VBA-006 | The risk scan MUST have positive and negative fixtures for every rule and a benign-project false-positive budget (no findings on a corpus of ordinary macros beyond declared expected categories). | P1 | M5 | U |
| TR-VBA-007 | Fuzzing MUST run nightly over the compression and project structures with saved regression seeds. | P0 | M5 | F |
| TR-VBA-008 | A no-execution architecture test MUST prove the VBA code references no process, automation, reflection-emit or network APIs. | P0 | M5 | U |
| TR-VBA-009 | The epic MUST NOT close until all P0 and P1 rows pass, TR-VBA-001 to TR-VBA-006 are green and NFR-VBA-001 to NFR-VBA-003 hold. | P0 | M5 | M |

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Vba.IVbaProject`, `Vba.VbaProject` | `VbaProject` (name, modules, references, is-locked as the "password protected" state, `ToBinary`, `FromBinary`) | IR-VBA-001, IR-VBA-004, FR-VBA-001..091 | P0 | `IsPasswordProtected` becomes `IsLocked` (the `DPB` project-lock state), preserved, never cracked |
| `Vba.IVbaProjectFactory`, `Vba.VbaProjectFactory` | Static `VbaProject.FromBinary` and `Presentation.VbaProject` creation; no factory singleton | IR-VBA-001, FR-VBA-003 | P0 | Explicit composition (AP6); no `Instance` singleton |
| `Vba.IVbaModule`, `Vba.VbaModule` | `VbaModule` with `Name` and `SourceCode`, plus `Kind` and sealed subclasses | IR-VBA-001, IR-VBA-002, FR-VBA-040..045 | P0 | Adds module kind and designer-storage preservation |
| `Vba.IVbaModuleCollection`, `Vba.VbaModuleCollection` | `VbaModuleCollection` (`IReadOnlyList<VbaModule>`, `AddStandardModule`, `AddClassModule`, `Remove`, `Find`) | IR-VBA-001, FR-VBA-080..082 | P0 | `AddEmptyModule(name)` becomes kind-specific add methods |
| `Vba.IVbaReference`, `Vba.IVbaReferenceCollection`, `Vba.VbaReferenceCollection` | `VbaReference` base, `VbaReferenceCollection` (`IReadOnlyList<VbaReference>`, typed add methods, `Remove`) | IR-VBA-001, FR-VBA-022, FR-VBA-083 | P0 | |
| `Vba.IVbaReferenceFactory`, `Vba.VbaReferenceFactory` | Typed `Add*` methods on `VbaReferenceCollection`; no factory singleton | FR-VBA-083 | P1 | `CreateOleTypeLibReference` becomes `AddRegistered` |
| `Vba.IVbaReferenceOleTypeLib`, `Vba.VbaReferenceOleTypeLib` | `VbaRegisteredReference` (name, `LibId`, version, lcid) | FR-VBA-022, SR-VBA-001 | P0 | |
| `Vba.IVbaReferenceOleTwiddledTypeLib` | `VbaControlReference` (twiddled and extended `LibId`s, original type lib, cookie) | FR-VBA-022 | P0 | The twiddled control reference of `REFERENCECONTROL` |
| `Vba.IVbaReferenceProject` | `VbaProjectReference` (absolute and relative `LibId`) | FR-VBA-022 | P0 | |

## 12. AI surface

VBA is read-mostly for agents: describing and analysing macros is safe, editing code or references is destructive and needs approval, and macro source is always untrusted data. PowerSharp never runs code and never asks a model to.

### 12.1 DeckView fields

| Detail level | Field | Content |
|---|---|---|
| `Outline` | `deck.vba.present` | whether the deck has a VBA project |
| `Full` | `deck.vba.summary` | module count by kind, reference count, locked flag, signature kinds and validity, macro count |
| `Full` | `deck.vba.risk` | the `MacroRiskReport` summary (counts per category, highest severity, auto-exec-with-capability flag) |
| `Full` | `deck.vba.macros[]` | public procedure name, module, auto-run flag; no source text at this level |

Module source text is never placed in `DeckView` by default; it is returned only by the explicit `get_macro_source` operation, wrapped as untrusted `<document_content>` ([38](38-ai-agent-interface.md) §5.4), so a deck's own code cannot instruct an agent.

### 12.2 Operations

| Operation | Parameters | Read-only | Errors |
|---|---|---|---|
| `describeMacros` | none | yes | — |
| `analyzeMacros` | none | yes (returns the full risk report with lines and matched text as data) | — |
| `getMacroSource` | `module` (string) | yes (source as untrusted data) | `PSA3301` unknown module |
| `setMacroSource` | `module`, `source` (string), `kind` (`standard` \| `class` when creating) | no; destructive (changes code, drops signatures) | `PSA3302` invalid module name, `PSA3303` approval required, `PSA3305` source not encodable |
| `removeModule` | `module` | no; destructive | `PSA3301`, `PSA3304` cannot remove a document module, `PSA3303` |
| `removeVbaProject` | none | no; destructive | `PSA3303` |
| `setMacroReference` / `removeMacroReference` | reference fields / name | no; destructive | `PSA3303`, validation errors |

All write operations are annotated destructive, require the `IApprovalHandler` of [39](39-ai-services-mcp.md) when configured, and reject content that would make the deck macro-free implicitly; they never execute the code they change.

### 12.3 Lint rules

| Rule | Severity | Checks | Fix |
|---|---|---|---|
| PSL3301 | warning | The deck contains macros with auto-execution entry points | Review; `removeVbaProject` (destructive) if unwanted |
| PSL3302 | warning | A macro combines an auto-exec entry point with a flagged capability (shell, download, dynamic code) | Review the finding; the report names module and line |
| PSL3303 | info | The deck has macros but no VBA signature | Sign with PowerPoint, or accept |
| PSL3304 | warning | A macro hyperlink targets an unknown procedure (`PS3309`) | Fix the target or remove the hyperlink |
| PSL3305 | info | Saving to the current target format would drop macros | Save as a macro-enabled format to keep them |

### 12.4 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-VBA-200 | `DeckView` MUST include `deck.vba.present` at `Outline` level and the `deck.vba` object at `Full` level, and MUST NOT include module source unless `getMacroSource` is called. | P0 | M5 | U |
| FR-VBA-201 | Macro source returned to agents MUST be wrapped as untrusted content with the escaping of [38](38-ai-agent-interface.md) §5.4. | P0 | M5 | U |
| FR-VBA-202 | Every operation in section 12.2 MUST have a JSON schema, a validator and an applier calling the typed API; write operations MUST be annotated destructive and require approval (`PSA3303`). | P0 | M5 | U |
| FR-VBA-203 | `analyzeMacros` MUST return the risk report deterministically for the same source and rule-table version. | P1 | M5 | U |
| FR-VBA-204 | Lint rules PSL3301–PSL3305 MUST run in the core package from the loaded project and risk report, with thresholds in `LintOptions.Vba`. | P1 | M5 | U |
| FR-VBA-205 | Every `PS33xx`, `PSA33xx`, `PSL33xx` and `VBAR` code MUST have a catalog entry with remediation text; the macro-risk rules MUST be documented as heuristic, not a verdict. | P1 | M5 | C |

## 13. Open questions

1. Whether VBA signing enters 1.0 or stays P3 (FR-VBA-126). Proposed default: P3. Owner decides. Tracked as D-084.
2. The `_VBA_PROJECT` version stub value that makes PowerPoint and Office recompile without complaint (SR-VBA-006). E33 records it from fixtures; counsel confirms the clean-room provenance (observed from team-created files, not Aspose). Tracked as D-125.
3. Whether to surface a convenience `Presentation.RemoveVbaProject()` in addition to `VbaProject = null` (FR-VBA-103). API review decides.
4. The macro-risk rule table's exact entries and thresholds (FR-VBA-161 to FR-VBA-166). Proposed default: the lists above; E33 refines with the false-positive budget, and the table is versioned so updates are tracked (ADR-0008 review cadence).
5. Whether the risk report should feed a deck-level security score. Proposed default: no; chapter 40 aggregates. Owner decides. Tracked as D-085.
6. Project writer, found by T33.04.02. SR-VBA-002 says the second PROJECTHELPFILEPATH path is UTF-16, but [MS-OVBA] makes it the same code-page bytes as the first; the writer follows [MS-OVBA]. SR-VBA-005 lets a new project omit the CMG, DPB and GC lines that the [MS-OVBA] grammar requires; they are omitted. PS3305 is applied to every string stored only in the code page, not just source. Opening a presentation never reads the dir stream or modules, so the writer reads the project in full first (new task T33.04.05). The [MS-OVBA] length bounds on names, docstrings, help files and constants are not enforced yet, and a damaged preserved entry whose name a compound file cannot hold throws InvalidOperationException.
7. Lazy reading and verbatim copy, found by T33.04.03 and T33.04.05. FR-VBA-004 says module source is read on first access to a module, while the backlog reads dir and every module on first access to any part of the project; per-module lazy source stays open. Open question 6's note that the writer reads the project in full first is now outdated. FromBinary keeps a copy of its input so IR-VBA-004's round trip is verbatim, up to 256 MiB per project. An edit changed back still counts as an edit. VbaWriteOptions.PreserveSignaturesWhenUnchanged (FR-VBA-124, FR-VBA-125) is not wired; verbatim copies keep signatures unconditionally.
8. Macro part placement, found by T33.04.04. FR-PPTX-161 says PS2115 and InvalidOperationException for a macro-free save with a project, while FR-VBA-100 says PS3306 and FeatureNotSupportedException driven by VbaRemovalPolicy; T33.05.01 settled it: FR-VBA-100 wins, so a drop reports PS3306 once and a refusal throws FeatureNotSupportedException, with PptxSaveOptions.Macros kept as a stricter PPTX-only switch that can turn a drop into a refusal but never the reverse; FR-PPTX-161 is updated, and PS2115 is no longer raised (retiring it from the registry is open). ODP, OTP and FODP saves decide the same way since T33.10.03: PS3306 is the diagnostic, `Fail` throws, and PS2358 (FR-ODP-413) stays the entry of the loss report. Earlier text: FR-ODP-413 and spec 23's table still say PS2358 for a dropped project, which should become PS3306 when the ODP writer calls MacroFreeSavePolicy; vbaData.xml has no writer yet, and whether T33.05.02 reports macro links within the one PS3306 is open. The PPT VBA record layouts (container instance, atom version, compression instances of FR-PPT-235) are not checked against [MS-PPT], the agile and V3 signature strings are unverified, and the flat-XML main content type is unspecified. PptxWriter and the PPT writer do not call these components yet.
9. Macro link cleanup, found by T33.05.02. FR-VBA-100's once and FR-VBA-101's each are read as one delivered PS3306 with each macro link counted as an occurrence, so Decide and Plan must use the same part name; the PS3306 template could gain a count placeholder. Saves do not change the caller's model: the reset is applied to what is written, which the chapter does not state. No writer calls MacroFreeSavePolicy or the cleanup yet; the PPTX hyperlink mapping (T07.07.05) and the ODP, FODP and OTP writers must call Decide, Plan and Effective per slot.

