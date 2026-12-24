//! The `#[repr(C)]` types of the C ABI (spec 26 section 3.2, FR-NAT-021).
//!
//! Every struct a caller fills in begins with a `size` field (FR-NAT-021), and so does [`PsApi`]. The field order and
//! the types mirror `native/include/powersharp_render.h` (T26.01.05 adds the header and the layout baselines that check
//! them). A change to a struct is an ABI change and follows the minor/major rule stated in [`crate::api`].
//!
//! The status codes of spec 26 section 6.2 live in [`crate::status`] and are re-exported here, so that callers can keep
//! using `abi_types::PS_OK` and its siblings.

use core::ffi::{c_char, c_void};
use ps_raster::simd::detect;

pub use crate::context::PsContext;
pub use crate::display_list::PsDisplayList;
pub use crate::path_sink::PsPathSink;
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
pub const PS_CPU_SSE2: u64 = detect::SSE2;
/// `cpu_features()` bit: SSE4.1.
pub const PS_CPU_SSE41: u64 = detect::SSE41;
/// `cpu_features()` bit: AVX2.
pub const PS_CPU_AVX2: u64 = detect::AVX2;
/// `cpu_features()` bit: AVX-512 F, BW and VL.
pub const PS_CPU_AVX512: u64 = detect::AVX512;
/// `cpu_features()` bit: Arm NEON.
pub const PS_CPU_NEON: u64 = detect::NEON;
/// `cpu_features()` bit: WebAssembly SIMD128.
pub const PS_CPU_SIMD128: u64 = detect::SIMD128;

// `PsContext` and `PsDisplayList` live in `crate::context` and `crate::display_list` and are re-exported above: they are
// opaque to callers, so only their names belong to the ABI, but their first field is the handle tag of `crate::handles`.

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

/// Callbacks and the cancellation flag of one render call (FR-NAT-027..030). A null function pointer is
/// `PS_ERR_INVALID_ARGUMENT`; only `cancel_flag` may be null.
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct PsCallbacks {
    /// `sizeof(PsCallbacks)` as compiled by the caller.
    pub size: u32,
    pub user: *mut c_void,
    pub get_image: Option<GetImageFn>,
    pub release_image: Option<ReleaseImageFn>,
    pub get_glyph_outline: Option<GetGlyphOutlineFn>,
    /// Non-zero requests cancellation; read with a relaxed atomic load.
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
    /// Commands of the page and of each sub-list that `display_list_load` accepts.
    pub max_display_list_commands: u32,
    /// Points of all paths and glyph outlines.
    pub max_display_list_path_points: u32,
    /// Entries of each resource table.
    pub max_display_list_resources_per_kind: u32,
    /// Levels of sub-list references.
    pub max_sub_list_depth: u32,
}

impl PsContextOptions {
    /// The options that select every default.
    pub const DEFAULT: Self = Self {
        size: size_of::<Self>() as u32,
        max_threads: 0,
        max_pixels: 0,
        max_layer_depth: 0,
        max_layer_pixels: 0,
        max_island_pixels: 0,
        memory_budget_bytes: 0,
        max_effect_radius_px: 0.0,
        simd_override: 0,
        max_display_list_commands: 0,
        max_display_list_path_points: 0,
        max_display_list_resources_per_kind: 0,
        max_sub_list_depth: 0,
    };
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
