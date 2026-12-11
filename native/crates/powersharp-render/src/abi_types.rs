//! The `#[repr(C)]` types of the C ABI (spec 26 section 3.2, FR-NAT-021).
//!
//! Every struct a caller fills in begins with a `size` field (FR-NAT-021), and so does [`PsApi`]. The field order and
//! the types mirror `native/include/powersharp_render.h` (T26.01.05 adds the header and the layout baselines that check
//! them). A change to a struct is an ABI change and follows the minor/major rule stated in [`crate::api`].
//!
//! The status codes of spec 26 section 6.2 live in [`crate::status`] and are re-exported here, so that callers can keep
//! using `abi_types::PS_OK` and its siblings.

use core::ffi::{c_char, c_void};

use crate::error::ErrorSlot;

pub use crate::status::{
    PS_ERR_ABI_MISMATCH, PS_ERR_CALLBACK, PS_ERR_CANCELLED, PS_ERR_DECODE, PS_ERR_INTERNAL,
    PS_ERR_INVALID_ARGUMENT, PS_ERR_LIMIT, PS_ERR_OUT_OF_MEMORY, PS_ERR_UNSUPPORTED,
    PS_ERR_UNSUPPORTED_VERSION, PS_OK, PsStatus,
};

/// Pixel format of [`PsSurfaceDesc`] and [`PsImageDesc`]: premultiplied RGBA, 8 bits per channel (the only 1.0 format).
pub const PS_FORMAT_RGBA8_PREMUL: u32 = 1;

/// [`PsRenderParams::flags`]: render with anti-aliasing.
pub const PS_RENDER_ANTIALIAS: u32 = 1 << 0;
/// [`PsRenderParams::flags`]: start from a transparent target instead of the page background.
pub const PS_RENDER_TRANSPARENT_BACKGROUND: u32 = 1 << 1;

/// [`PsIslandParams::flags`]: first draw the page content that precedes the island layer.
pub const PS_ISLAND_INCLUDE_BACKDROP: u32 = 1 << 0;

/// [`PsRenderResult::degraded_flags`]: the layer-depth limit was reached and deeper layers were flattened.
pub const PS_DEGRADED_LAYER_DEPTH: u32 = 1 << 0;
/// [`PsRenderResult::degraded_flags`]: the layer-pixel limit was reached.
pub const PS_DEGRADED_LAYER_PIXELS: u32 = 1 << 1;
/// [`PsRenderResult::degraded_flags`]: an effect radius was clamped to the limit.
pub const PS_DEGRADED_EFFECT_RADIUS: u32 = 1 << 2;

/// `cpu_features()` bit: SSE2.
pub const PS_CPU_SSE2: u64 = 1 << 0;
/// `cpu_features()` bit: SSE4.1.
pub const PS_CPU_SSE41: u64 = 1 << 1;
/// `cpu_features()` bit: AVX2.
pub const PS_CPU_AVX2: u64 = 1 << 2;
/// `cpu_features()` bit: AVX-512 F and BW.
pub const PS_CPU_AVX512: u64 = 1 << 3;
/// `cpu_features()` bit: Arm NEON.
pub const PS_CPU_NEON: u64 = 1 << 16;
/// `cpu_features()` bit: WebAssembly SIMD128.
pub const PS_CPU_SIMD128: u64 = 1 << 24;

/// Opaque, single-threaded rendering context (FR-NAT-024, FR-NAT-031). It holds the error slot that `last_error` reads
/// (T26.01.03); T26.01.04 adds the limits and the handle tag.
#[repr(C)]
#[derive(Debug, Default)]
pub struct PsContext {
    errors: ErrorSlot,
}

impl PsContext {
    /// A context with an empty error slot.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            errors: ErrorSlot::new(),
        }
    }

    /// The slot that [`crate::ffi::entry`] writes failures to and `last_error` reads from.
    #[must_use]
    pub const fn error_slot(&self) -> &ErrorSlot {
        &self.errors
    }
}

/// Opaque, immutable, shareable display list (FR-NAT-024, FR-NAT-031). T26.01.04 gives it its contents.
#[repr(C)]
#[derive(Debug)]
pub struct PsDisplayList {
    _private: [u8; 0],
}

/// Opaque path sink that the library owns and passes to `get_glyph_outline`; the `path_sink_*` functions fill it.
#[repr(C)]
#[derive(Debug)]
pub struct PsPathSink {
    _private: [u8; 0],
}

/// Caller-owned target pixels, premultiplied RGBA8 (FR-NAT-026).
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct PsSurfaceDesc {
    pub pixels: *mut u8,
    pub width: u32,
    pub height: u32,
    pub stride: usize,
    pub format: u32,
}

/// Borrowed pixels that `get_image` returns (FR-NAT-027).
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct PsImageDesc {
    pub pixels: *const u8,
    pub width: u32,
    pub height: u32,
    pub stride: usize,
    pub format: u32,
}

/// Callback that supplies an image at the requested size; paired with [`ReleaseImageFn`] (FR-NAT-027).
pub type GetImageFn = unsafe extern "C" fn(
    user: *mut c_void,
    image_id: u32,
    target_w: u32,
    target_h: u32,
    out: *mut PsImageDesc,
) -> PsStatus;
/// Callback that returns an image obtained from [`GetImageFn`].
pub type ReleaseImageFn =
    unsafe extern "C" fn(user: *mut c_void, image_id: u32, image: *const PsImageDesc);
/// Callback that delivers a glyph outline through the `path_sink_*` functions (FR-NAT-028).
pub type GetGlyphOutlineFn =
    unsafe extern "C" fn(user: *mut c_void, outline_id: u32, sink: *mut PsPathSink) -> PsStatus;

/// Callbacks and the cancellation flag of one render call (FR-NAT-027..030).
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct PsCallbacks {
    /// `sizeof(PsCallbacks)` as compiled by the caller.
    pub size: u32,
    pub user: *mut c_void,
    pub get_image: Option<GetImageFn>,
    pub release_image: Option<ReleaseImageFn>,
    pub get_glyph_outline: Option<GetGlyphOutlineFn>,
    /// Non-zero requests cancellation; read with a volatile load.
    pub cancel_flag: *const i32,
}

/// Limits and options of a context (FR-NAT-072, FR-NAT-152).
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct PsContextOptions {
    pub size: u32,
    pub max_threads: u32,
    pub max_pixels: u64,
    pub max_layer_depth: u32,
    pub max_layer_pixels: u64,
    pub max_island_pixels: u64,
    pub memory_budget_bytes: u64,
    /// `MaxEffectRadiusPoints` converted to pixels by the binding.
    pub max_effect_radius_px: f32,
    /// 0 auto, 1 scalar, 2 sse41, 3 avx2, 4 avx512, 5 neon (tests only).
    pub simd_override: u32,
}

/// Parameters of one page render; background, sizing and post-processing stay managed.
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct PsRenderParams {
    pub size: u32,
    /// [`PS_RENDER_ANTIALIAS`] and [`PS_RENDER_TRANSPARENT_BACKGROUND`].
    pub flags: u32,
    /// Page points to device pixels, row-vector `Matrix3x2` order.
    pub device_transform: [f32; 6],
    /// 0 = none, else 1 + `ImageInterpolation`.
    pub interpolation_override: u32,
}

/// Parameters of one raster-island render.
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct PsIslandParams {
    pub size: u32,
    /// [`PS_ISLAND_INCLUDE_BACKDROP`].
    pub flags: u32,
    /// Index of the layer command to render; -1 renders the whole page.
    pub layer_command_index: i32,
    /// Island grid: page points to island pixels.
    pub device_transform: [f32; 6],
}

/// Out-parameter of `render_page` and `render_island` (trailing argument since ABI 1.0).
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct PsRenderResult {
    pub size: u32,
    /// `PS_DEGRADED_*` bits, reported by the binding as PS2502.
    pub degraded_flags: u32,
}

/// `version`: static UTF-8, NUL-terminated string.
pub type VersionFn = extern "C" fn() -> *const c_char;
/// `cpu_features`: `PS_CPU_*` bits.
pub type CpuFeaturesFn = extern "C" fn() -> u64;
/// `context_create`.
pub type ContextCreateFn =
    unsafe extern "C" fn(options: *const PsContextOptions, out: *mut *mut PsContext) -> PsStatus;
/// `context_destroy`; accepts null.
pub type ContextDestroyFn = unsafe extern "C" fn(ctx: *mut PsContext);
/// `display_list_load`.
pub type DisplayListLoadFn = unsafe extern "C" fn(
    ctx: *mut PsContext,
    data: *const u8,
    length: usize,
    out: *mut *mut PsDisplayList,
) -> PsStatus;
/// `display_list_release`; accepts null.
pub type DisplayListReleaseFn = unsafe extern "C" fn(list: *mut PsDisplayList);
/// `render_page`.
pub type RenderPageFn = unsafe extern "C" fn(
    ctx: *mut PsContext,
    list: *const PsDisplayList,
    params: *const PsRenderParams,
    callbacks: *const PsCallbacks,
    target: *mut PsSurfaceDesc,
    result: *mut PsRenderResult,
) -> PsStatus;
/// `render_island`.
pub type RenderIslandFn = unsafe extern "C" fn(
    ctx: *mut PsContext,
    list: *const PsDisplayList,
    params: *const PsIslandParams,
    callbacks: *const PsCallbacks,
    target: *mut PsSurfaceDesc,
    result: *mut PsRenderResult,
) -> PsStatus;
/// `resample`.
pub type ResampleFn = unsafe extern "C" fn(
    ctx: *mut PsContext,
    source: *const PsImageDesc,
    target: *mut PsSurfaceDesc,
    filter: u32,
) -> PsStatus;
/// `blur`.
pub type BlurFn = unsafe extern "C" fn(
    ctx: *mut PsContext,
    image: *mut PsSurfaceDesc,
    sigma_x: f32,
    sigma_y: f32,
) -> PsStatus;
/// `last_error`.
pub type LastErrorFn =
    unsafe extern "C" fn(ctx: *const PsContext, buffer: *mut c_char, capacity: usize) -> usize;
/// `path_sink_move_to` and `path_sink_line_to`.
pub type PathSinkPointFn = unsafe extern "C" fn(sink: *mut PsPathSink, x: f32, y: f32);
/// `path_sink_quad_to`.
pub type PathSinkQuadFn =
    unsafe extern "C" fn(sink: *mut PsPathSink, x1: f32, y1: f32, x: f32, y: f32);
/// `path_sink_cubic_to`.
pub type PathSinkCubicFn =
    unsafe extern "C" fn(sink: *mut PsPathSink, x1: f32, y1: f32, x2: f32, y2: f32, x: f32, y: f32);
/// `path_sink_close`.
pub type PathSinkCloseFn = unsafe extern "C" fn(sink: *mut PsPathSink);

/// The function table returned by `ps_get_api` (spec 26 section 3.2).
///
/// `size`, `abi_major` and `abi_minor` describe the table; new functions are only ever appended (FR-NAT-022), so a binding
/// that negotiated version 1.m may read every entry the header of version 1.m declares.
#[repr(C)]
#[derive(Clone, Copy)]
pub struct PsApi {
    /// `sizeof(PsApi)` of this library.
    pub size: u32,
    pub abi_major: u16,
    pub abi_minor: u16,
    pub display_list_major: u16,
    /// Highest 03 section 8 display-list minor version that is fully supported.
    pub display_list_max_minor: u16,
    pub version: VersionFn,
    pub cpu_features: CpuFeaturesFn,
    pub context_create: ContextCreateFn,
    pub context_destroy: ContextDestroyFn,
    pub display_list_load: DisplayListLoadFn,
    pub display_list_release: DisplayListReleaseFn,
    pub render_page: RenderPageFn,
    pub render_island: RenderIslandFn,
    pub resample: ResampleFn,
    pub blur: BlurFn,
    pub last_error: LastErrorFn,
    pub path_sink_move_to: PathSinkPointFn,
    pub path_sink_line_to: PathSinkPointFn,
    pub path_sink_quad_to: PathSinkQuadFn,
    pub path_sink_cubic_to: PathSinkCubicFn,
    pub path_sink_close: PathSinkCloseFn,
}
