# ADR-0003: Managed-first rendering through a display list; Rust core as optional accelerator

Status: Accepted (2026-11-07)

## Context

PowerSharp must run on every .NET 10 platform (including browser-wasm, iOS and Android) with no required native dependency, and may use a Rust core where it improves performance. Aspose's cross-platform build ships a 36–40 MB C++ GDI+ re-implementation per platform; its text stack (ICU) lives in native code.

## Decision

1. All output goes through a backend-neutral display list ([03](../03-display-list.md)).
2. A complete managed rasterizer is the reference implementation and the default everywhere.
3. A Rust core implementing the same raster contract may replace the managed rasterizer, raster islands, image resampling, filters and selected codecs. It never does text shaping, layout or font parsing.
4. The Rust core becomes enabled by default on a RID only when it is at least 1.5× faster than the managed rasterizer on the render benchmark suite ([35](../35-nfr-performance.md)) and passes the parity tolerance ([03](../03-display-list.md#7-parity-between-rasterizers)). Otherwise it stays opt-in. To avoid flipping the default between releases, an enabled RID returns to opt-in only when a release candidate measures below 1.3× or fails parity (NFR-NFR-280, NFR-NFR-282).
5. If the native library is missing, fails to load, or reports an ABI mismatch, PowerSharp falls back to managed and emits a diagnostic.

## Consequences

- Output is the same with or without the native core (within tolerance).
- The managed rasterizer must be fast in its own right (SIMD, tiling).
- Two rasterizers must be kept in parity; the parity corpus is part of CI.

## Alternatives considered

- Native-only rendering (SkiaSharp-like): rejected; violates G4 and the dependency rule.
- Rust for shaping and layout too: rejected; would make text results depend on native availability.
