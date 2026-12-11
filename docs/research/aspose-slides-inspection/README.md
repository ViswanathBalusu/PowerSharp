# Aspose.Slides 26.11 inspection report

Date: 2026-11-07. Inputs: the Aspose.Slides for .NET 26.11.0.0 distribution in `E:\CodeBase\PowerSharp\Aspose.Slides` (five managed builds plus the native drawing engine of the cross-platform build).

This folder is research input for the PowerSharp spec. It records what the product exposes and depends on. It is not a design for PowerSharp and not an implementation reference. See [Clean-room rules](#clean-room-rules).

## How the inspection was done

| Step | Tool | What it read | Evidence |
|---|---|---|---|
| Assembly identity, references, resources, attributes | REA 6.8.0 `inspect_managed_artifact` (static, no code loaded) | All five `Aspose.Slides.dll` builds | `ev_…` IDs in the scratch evidence; summarized in [dependencies-and-resources.md](dependencies-and-resources.md) |
| Type inventory (19,118 TypeDefs, flags, nesting) | REA 6.8.0 `inspect_managed_members` | `net6.0/crossplatform` build | Complete type rows; member rows were not returned (see limits below) |
| Public member signatures, enum values, P/Invoke names | `System.Reflection.Metadata` reader (metadata tables only) | `net6.0/crossplatform` build | [api-surface.json](api-surface.json), [api-catalog/](api-catalog/README.md), [enums.md](enums.md) |
| Native engine exports | REA `inspect_native_exports` | `aspose.slides.drawing.capi_vc14x64.dll`, `libaspose.slides.drawing.capi_x86_64_libstdcpp_libc2.23.so` | [native-boundary.md](native-boundary.md) |
| Native engine imports | REA `inspect_pe_imports` | `aspose.slides.drawing.capi_vc14x64.dll` | [native-boundary.md](native-boundary.md) |

Limits:

- REA's managed member decoder stops at a hard-coded 64 MiB representation budget (`ManagedDecodeBudget.js`, `MAX_METADATA_REPRESENTATION_BYTES`). Aspose's metadata (137,720 methods, 116,308 parameters, 52,695 fields) exceeds it, so REA returned the complete type inventory but no member rows, even for a two-type selection. Member signatures therefore come from a `System.Reflection.Metadata` reader that reads the same metadata tables. Both tools agree on 19,118 TypeDefs and 1,193 exposed types.
- No IL method bodies were read, nothing was decompiled, and no Aspose code was executed. REA's `call_edges`, `field_accesses` and `user_strings` collections were not used.
- macOS `.dylib` engines were not inspected (REA's export reader covers PE and ELF). The Linux build exports the same 500 functions as Windows plus loader symbols.

## Findings

### Shipped builds

| Build | Target | Rendering dependency | Notes |
|---|---|---|---|
| `net20` | .NET Framework 2.0 | `System.Drawing` (GDI+) | Also references `System.Windows.Forms`, `System.Web` |
| `net462` | .NET Framework 4.6.2 | `System.Drawing` (GDI+) | |
| `netstandard2.0` | .NET Standard 2.0 | `System.Drawing.Common` 4.0 | |
| `net6.0/default` | .NET 6+ | `System.Drawing.Common` 6.0 | GDI+ is Windows-only from .NET 7 |
| `net6.0/crossplatform` | .NET 6+ | Proprietary C++ engine via 503 P/Invokes into `capi` | Only `System.Drawing.Primitives` from System.Drawing |

All builds embed the same 194 resources and expose the same public surface (19,118 TypeDefs in the cross-platform build; 18,876 to 18,989 in the others).

### Dependencies (cross-platform build)

Besides the shared framework, the modern builds use these Microsoft packages: `System.Text.Json`, `System.Security.Cryptography.Xml`, `System.Text.Encoding.CodePages` and `Microsoft.Win32.Registry`. They also reference APIs PowerSharp must avoid:

| Reference | Likely purpose | PowerSharp position |
|---|---|---|
| `System.Reflection.Emit.ILGeneration` / `.Lightweight` | Runtime code generation | Forbidden: breaks NativeAOT and trimming |
| `System.Net.Http`, `System.Net.WebClient`, `System.Net.Requests` | Fetching linked resources, AI web clients | No network I/O in the core; resource loading goes through a caller-supplied resolver |
| `System.Diagnostics.Process` | Launching external processes | Forbidden in the core |
| `Microsoft.Win32.Registry` | Windows font and settings lookup | Not used; font discovery is file-system based and pluggable |
| `gdi32.dll`, `gdiplus.dll`, `ncrypt.dll` P/Invokes | Metafile conversion, font resource cleanup, CNG encryption | Not used; all equivalents are managed |

### Public API surface

| Measure | Count |
|---|---|
| TypeDefs (all) | 19,118 |
| Exposed public types | 1,193 (518 interfaces, 199 enums, ~470 classes, 2 static classes) |
| Internal or obfuscated types | 17,925 |
| Public constructors / methods / properties / events / fields | 281 / 2,319 / 4,099 / 4 / 2,476 |
| Namespaces | 21 |

Types per namespace: `Aspose.Slides` 517, `Charts` 138, `MathText` 101, `Export` 90, `Effects` 83, `Animation` 74, `SlideShow` 47, `Theme` 45, `Vba` 17, `SmartArt` 14, `LowCode` 12, `Export.Web` 10, `Ink` 9, `AI` 8, `Warnings` 8, `Import` 6, `Excel` 4, `Spreadsheet` 4, `Export.Xaml` 3, `Util` 2, `DOM.Ole` 1.

The surface follows an interface-per-class pattern (`IShape`/`Shape`) with `*EffectiveData` interfaces for resolved, inherited formatting. That split between declared and effective values is a real requirement; the interface-per-class pattern is not, and PowerSharp does not copy it (see ADR-0001).

### Feature vocabulary (selected enums)

| Area | Enum | Values |
|---|---|---|
| Load formats | `LoadFormat` | 15: PPT, PPT95, PPS, POT, PPTX, PPTM, PPSX, PPSM, POTX, POTM, ODP, OTP, FODP, Auto, Unknown |
| Save formats | `SaveFormat` | 21: PPT, PPS, POT, PPTX, PPTM, PPSX, PPSM, POTX, POTM, ODP, OTP, FODP, PDF, XPS, TIFF, GIF, HTML, HTML5, Markdown, XML (flat OPC), SWF |
| OOXML conformance | `Conformance` | ECMA-376 2006, ISO 29500 Transitional, ISO 29500 Strict |
| PDF compliance | `PdfCompliance` | PDF 1.5/1.6/1.7, PDF/A-1a/1b/2a/2b/2u/3a/3b, PDF/UA |
| Shapes | `ShapeType` | 189 (ECMA-376 preset geometries) |
| Text warps | `TextShapeType` | 43 (`prstTxWarp`) |
| Charts | `ChartType` | 82 (classic + chartex: treemap, sunburst, histogram, Pareto, box and whisker, waterfall, funnel, map) |
| Animation | `EffectType` / `EffectSubtype` | 157 / 52 |
| Transitions | `TransitionType` | 57 (incl. Morph) |
| SmartArt | `SmartArtLayoutType` / colors / quick styles | 136 / 38 / 14 |
| Fills | `PatternStyle` / `PresetColor` | 56 / 141 |
| 3D | `CameraPresetType` / `LightRigPresetType` / `MaterialPresetType` / `BevelPresetType` | 63 / 28 / 16 / 13 |
| Tables | `TableStylePreset` | 76 |
| Markdown | `Flavor` | 24 dialects |

The full list is in [enums.md](enums.md).

### Embedded resources

194 resources, the largest being: a 3.36 MB unnamed blob, an SWF viewer (972 KB), 112 DOM resources (blank PPT/PPTX templates, placeholder and OLE icons, audio frame images; 783 KB), an XSD schema archive (458 KB), ECMA-376 preset shape definitions (398 KB), XAML/Xamarin export assets, XHTML DTDs and entity files, and hatch pattern masks. PowerSharp needs its own equivalents for: preset shape and text-warp definitions (from the ECMA-376 supplementary files), the 56 hatch patterns, a default theme/master/layout set authored by the PowerSharp team, and placeholder icons authored by the team. See [dependencies-and-resources.md](dependencies-and-resources.md).

### Native rendering engine (cross-platform build)

The `capi` engine re-implements the GDI+ object model in C++: Graphics (draw, fill, clip, transforms, containers, text measuring), GraphicsPath (figures, curves, flatten, widen), Pen and line caps, brushes (solid, hatch, texture, linear and path gradients), Matrix, Region, Bitmap/Metafile/Palette, Font/FontFamily/PrivateFontCollection and StringFormat. It exports 501 functions on Windows x64, embeds ICU 59 data (`icudt59_dat`), links only the C/C++ runtime and OS DLLs (`KERNEL32`, `ADVAPI32`, `USER32`, `WS2_32`), and is about 36–40 MB per platform (Windows x86/x64, Linux x64/arm64 glibc, macOS x64/arm64).

What this means for PowerSharp: a GDI+-shaped imperative API is not required. PowerSharp renders through a backend-neutral display list (spec chapter 03). A native core only needs to accelerate rasterization, compositing, filters and codecs. Text shaping and Unicode algorithms stay in managed code, so output does not depend on whether the native core is present.

## Clean-room rules

These rules apply to everyone implementing PowerSharp, human or agent:

1. Implementation comes from the PowerSharp spec and the public standards it cites (ECMA-376/ISO 29500, [MS-PPT], [MS-ODRAW], [MS-CFB], [MS-OFFCRYPTO], [MS-OVBA], [MS-EMF], [MS-EMFPLUS], [MS-WMF], [MS-OI29500], [MS-PPTX], ODF 1.3, ISO 32000, ECMA-388, SVG, Unicode UAX/UTS, OpenType). Use Microsoft's open specifications for Office behaviour.
2. Do not open, decompile, disassemble, debug or execute Aspose binaries while implementing. Do not copy text from Aspose documentation or XML doc comments.
3. This folder's catalogs may be used only to check feature coverage (does PowerSharp cover feature X?). They are not an API to copy.
4. The `Aspose.Slides/` folder must stay out of version control. It is proprietary and listed in `.gitignore`.
5. Built-in content that Office does not publish in a standard (SmartArt layout definitions, animation preset templates, default themes, icons) is authored from scratch by the PowerSharp team. Its behaviour can be checked by observing files the team creates with PowerPoint or LibreOffice.
6. Have counsel review the Aspose EULA's reverse-engineering clause before relying on this research, and before shipping any API-compatibility layer (spec chapter 37).

## Files

| File | Contents |
|---|---|
| [api-catalog/](api-catalog/README.md) | Per-namespace catalog: types, kinds, members with signatures, enum values |
| [enums.md](enums.md) | All 199 public enums with values |
| [api-surface.json](api-surface.json) | Machine-readable public surface (types, members, P/Invoke modules and entry points) |
| [native-boundary.md](native-boundary.md) | Native engine exports by subsystem, imports, other P/Invokes |
| [dependencies-and-resources.md](dependencies-and-resources.md) | References per build, embedded resources with sizes |
