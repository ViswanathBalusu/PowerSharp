//! `ps_get_api` and the function table (spec 26 sections 3.2 and 4.2).
//!
//! # Versioning rule (FR-NAT-022)
//!
//! The ABI version is `major.minor` ([`ABI_MAJOR`], [`ABI_MINOR`]).
//!
//! - An additive change raises the **minor** version: a new function appended at the end of [`PsApi`], or a new field
//!   appended at the end of a struct that begins with `size`. Existing entries and fields keep their position, type and
//!   meaning.
//! - Any other change raises the **major** version: removing, reordering or retyping a function or field, changing the
//!   meaning of a flag or status, or changing the calling convention.
//!
//! A binding asks for `(major, min_minor)`; the library answers when `major` equals its own major and `min_minor` is at
//! most its own minor (FR-NAT-020), and the binding then reads only the entries its header version declares.
//!
//! # State (FR-NAT-033)
//!
//! The statics are [`API_TABLE`] and the constant tables of the kernels, all immutable, and one `OnceLock` with the CPU feature
//! set ([`detect::features`]). There is no `static mut` and no `thread_local!`.
//!
//! # Statuses and messages (FR-NAT-023)
//!
//! Every function that returns a status runs its body through [`ffi::entry`], which maps an [`Error`] to its code of
//! [`crate::status`] and, when a context is passed, records the message in that context for `last_error`. `ps_get_api`
//! and `context_create` have no context and report through their status only; `last_error(NULL, ...)` reports the fixed
//! text "no context".
//!
//! # Handles (FR-NAT-024, FR-NAT-021, FR-NAT-025)
//!
//! `context_create` and `display_list_load` return heap objects that only `context_destroy` and `display_list_release`
//! free; both accept null. Every handle starts with a type tag that each entry checks, so a handle of the wrong kind is
//! `PS_ERR_INVALID_ARGUMENT` (see [`crate::handles`]). Input structs may be larger than the 1.0 version (only the 1.0
//! fields are read) but not smaller, and no pointer to a caller's buffer survives a call.
//!
//! # Panics (FR-NAT-032, D-118)
//!
//! The release profile aborts on panic and the lints deny every panicking shortcut, so no function here can panic. The
//! entries below run no user-controlled code.

use core::ffi::c_char;
use core::mem::size_of;

use ps_dl::{Point, Verb};

use ps_raster::simd::detect;

use crate::abi_types::{
    PsApi, PsCallbacks, PsContext, PsContextOptions, PsDisplayList, PsImageDesc, PsIslandParams,
    PsPathSink, PsRenderParams, PsRenderResult, PsStatus, PsSurfaceDesc,
};
use crate::error::Error;
use crate::handles::HandleKind;
use crate::version::{
    ABI_MAJOR, ABI_MINOR, DISPLAY_LIST_MAJOR, DISPLAY_LIST_MAX_MINOR, version_ptr,
};
use crate::{context, display_list, ffi, handles, kernels, render};

/// The function table handed out by [`ps_get_api`]; the only static of the library (FR-NAT-033).
pub static API_TABLE: PsApi = PsApi {
    // A table of a few hundred bytes always fits in `u32`; the assertion below fails the build if it ever does not.
    size: size_of::<PsApi>() as u32,
    abi_major: ABI_MAJOR,
    abi_minor: ABI_MINOR,
    display_list_major: DISPLAY_LIST_MAJOR,
    display_list_max_minor: DISPLAY_LIST_MAX_MINOR,
    version: entry_version,
    cpu_features: entry_cpu_features,
    context_create: entry_context_create,
    context_destroy: entry_context_destroy,
    display_list_load: entry_display_list_load,
    display_list_release: entry_display_list_release,
    render_page: entry_render_page,
    render_island: entry_render_island,
    resample: entry_resample,
    blur: entry_blur,
    last_error: entry_last_error,
    path_sink_move_to: entry_path_sink_move,
    path_sink_line_to: entry_path_sink_line,
    path_sink_quad_to: entry_path_sink_quad,
    path_sink_cubic_to: entry_path_sink_cubic,
    path_sink_close: entry_path_sink_close,
};

const _: () = assert!(size_of::<PsApi>() <= u32::MAX as usize);

/// Negotiates the ABI and returns the function table (FR-NAT-020).
///
/// Writes `*out` and returns [`PS_OK`] when `major` equals [`ABI_MAJOR`] and `min_minor` is at most [`ABI_MINOR`]. Returns
/// [`PS_ERR_ABI_MISMATCH`] otherwise, and [`PS_ERR_INVALID_ARGUMENT`] when `out` is null; in both cases `*out` is not
/// touched. The table is `'static` and immutable; the caller must not free or write to it.
///
/// # Safety
///
/// `out` must be null or point to memory that is valid for a write of one pointer and suitably aligned.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn ps_get_api(
    major: u16,
    min_minor: u16,
    out: *mut *const PsApi,
) -> PsStatus {
    // No context exists yet, so a failure is reported through the status only.
    ffi::entry(None, || {
        if out.is_null() {
            return Err(Error::invalid_argument("ps_get_api: out is null"));
        }
        if major != ABI_MAJOR || min_minor > ABI_MINOR {
            return Err(Error::abi_mismatch(
                "ps_get_api: the requested ABI version is not provided by this library",
            ));
        }
        // SAFETY: `out` is not null (checked above) and the caller guarantees it is valid and aligned for one pointer write.
        unsafe { out.write(&raw const API_TABLE) };
        Ok(())
    })
}

extern "C" fn entry_version() -> *const c_char {
    version_ptr()
}

extern "C" fn entry_cpu_features() -> u64 {
    detect::features()
}

/// Rejects a non-null handle of the wrong kind with `PS_ERR_INVALID_ARGUMENT`: a display list passed as a context, a
/// context passed as a display list, or a released or foreign pointer (FR-NAT-024). Null passes; what a null handle means
/// is decided by the story that implements the entry.
///
/// # Safety
///
/// `ctx` and `list` must satisfy [`handles::kind_of`].
unsafe fn check_handle_kinds(
    ctx: *const PsContext,
    list: *const PsDisplayList,
) -> Result<(), Error> {
    if !ctx.is_null() {
        // SAFETY: the contract of `kind_of` is part of this function's contract.
        unsafe { handles::context_ref(ctx) }?;
    }
    if !list.is_null() {
        // SAFETY: as above.
        unsafe { handles::list_ref(list) }?;
    }
    Ok(())
}

/// `context_create`: see [`context::create`]. It has no context to hold a message and reports through its status only.
///
/// # Safety
///
/// The arguments are as `powersharp_render.h` asks for `context_create`.
unsafe extern "C" fn entry_context_create(
    options: *const PsContextOptions,
    out: *mut *mut PsContext,
) -> PsStatus {
    // SAFETY: the pointers satisfy the ABI contract of `context_create`: null or valid.
    ffi::entry(None, || unsafe { context::create(options, out) })
}

/// `context_destroy`: see [`context::destroy`]; accepts null.
///
/// # Safety
///
/// The arguments are as `powersharp_render.h` asks for `context_destroy`.
unsafe extern "C" fn entry_context_destroy(ctx: *mut PsContext) {
    // SAFETY: the ABI contract of `context_destroy`: null or a context of this library that no thread uses any more.
    unsafe { context::destroy(ctx) };
}

/// `display_list_load`: see [`display_list::load`].
///
/// # Safety
///
/// The arguments are as `powersharp_render.h` asks for `display_list_load`.
unsafe extern "C" fn entry_display_list_load(
    ctx: *mut PsContext,
    data: *const u8,
    length: usize,
    out: *mut *mut PsDisplayList,
) -> PsStatus {
    // SAFETY: the caller passes null or a live context.
    let slot = unsafe { ffi::error_slot(ctx) };
    // SAFETY: the pointers satisfy the ABI contract of `display_list_load`: null or valid.
    ffi::entry(slot, || unsafe {
        display_list::load(ctx, data, length, out)
    })
}

/// `display_list_release`: see [`display_list::release`]; accepts null.
///
/// # Safety
///
/// The arguments are as `powersharp_render.h` asks for `display_list_release`.
unsafe extern "C" fn entry_display_list_release(list: *mut PsDisplayList) {
    // SAFETY: the ABI contract of `display_list_release`: null or a list of this library that no context uses any more.
    unsafe { display_list::release(list) };
}

/// `render_page`: see [`render`].
///
/// # Safety
///
/// The arguments are as `powersharp_render.h` asks for `render_page`.
unsafe extern "C" fn entry_render_page(
    ctx: *mut PsContext,
    list: *const PsDisplayList,
    params: *const PsRenderParams,
    callbacks: *const PsCallbacks,
    target: *mut PsSurfaceDesc,
    result: *mut PsRenderResult,
) -> PsStatus {
    // SAFETY: the caller passes null or a live context.
    let slot = unsafe { ffi::error_slot(ctx) };
    ffi::entry::<()>(slot, || {
        // SAFETY: the handles are null or handles of this library (the ABI contract).
        unsafe { check_handle_kinds(ctx, list) }?;
        let arguments = render::Arguments {
            ctx,
            list,
            callbacks,
            target,
            result,
        };
        // SAFETY: the ABI contract of `render_page`: live handles, readable structs, a target whose pixels the call owns.
        unsafe { render::render_page(arguments, params) }
    })
}

/// `render_island`: see [`render`].
///
/// # Safety
///
/// The arguments are as `powersharp_render.h` asks for `render_island`.
unsafe extern "C" fn entry_render_island(
    ctx: *mut PsContext,
    list: *const PsDisplayList,
    params: *const PsIslandParams,
    callbacks: *const PsCallbacks,
    target: *mut PsSurfaceDesc,
    result: *mut PsRenderResult,
) -> PsStatus {
    // SAFETY: the caller passes null or a live context.
    let slot = unsafe { ffi::error_slot(ctx) };
    ffi::entry::<()>(slot, || {
        // SAFETY: the handles are null or handles of this library (the ABI contract).
        unsafe { check_handle_kinds(ctx, list) }?;
        let arguments = render::Arguments {
            ctx,
            list,
            callbacks,
            target,
            result,
        };
        // SAFETY: the ABI contract of `render_island`: live handles, readable structs, a target whose pixels the call owns.
        unsafe { render::render_island(arguments, params) }
    })
}

///
/// # Safety
///
/// The arguments are as `powersharp_render.h` asks for `resample`.
unsafe extern "C" fn entry_resample(
    ctx: *mut PsContext,
    source: *const PsImageDesc,
    target: *mut PsSurfaceDesc,
    filter: u32,
) -> PsStatus {
    // SAFETY: the caller passes null or a live context.
    let slot = unsafe { ffi::error_slot(ctx) };
    ffi::entry::<()>(slot, || {
        // SAFETY: the ABI contract of `resample`: a live handle, readable descriptions, pixels that the call may use.
        unsafe { kernels::resample(ctx, source, target, filter) }
    })
}

///
/// # Safety
///
/// The arguments are as `powersharp_render.h` asks for `blur`.
unsafe extern "C" fn entry_blur(
    ctx: *mut PsContext,
    image: *mut PsSurfaceDesc,
    sigma_x: f32,
    sigma_y: f32,
) -> PsStatus {
    // SAFETY: the caller passes null or a live context.
    let slot = unsafe { ffi::error_slot(ctx) };
    ffi::entry::<()>(slot, || {
        // SAFETY: the ABI contract of `blur`: a live handle, a readable description, pixels that the call owns.
        unsafe { kernels::blur(ctx, image, sigma_x, sigma_y) }
    })
}

/// Copies the latest error message of `ctx` into `buffer` and returns its length; see [`ffi::last_error`] for the rules.
///
/// # Safety
///
/// The arguments are as `powersharp_render.h` asks for `last_error`.
unsafe extern "C" fn entry_last_error(
    ctx: *const PsContext,
    buffer: *mut c_char,
    capacity: usize,
) -> usize {
    // SAFETY: the caller passes null or a live context, and null or `capacity` writable bytes (the ABI contract).
    unsafe { ffi::last_error(ctx, buffer, capacity) }
}

/// The sink behind a pointer that a callback passed; null, a misaligned pointer and a handle of another kind are ignored.
///
/// # Safety
///
/// `sink` must be null, the pointer that a `get_glyph_outline` got from a context that is still live, or a pointer that
/// [`handles::kind_of`] may read, and the call must come from the thread that got it.
unsafe fn sink_push(sink: *mut PsPathSink, verb: Verb, points: &[Point]) {
    // SAFETY: the contract of `kind_of` is part of this function's contract.
    if unsafe { handles::kind_of(sink.cast_const().cast()) } != HandleKind::PathSink {
        return;
    }
    // SAFETY: the sink lives as long as its context (this function's contract), and only shared references to it exist.
    unsafe { &*sink }.push(verb, points);
}

///
/// # Safety
///
/// The arguments are as `powersharp_render.h` asks for `path_sink_move`.
unsafe extern "C" fn entry_path_sink_move(sink: *mut PsPathSink, x: f32, y: f32) {
    // SAFETY: the ABI contract of the path-sink functions.
    unsafe { sink_push(sink, Verb::MoveTo, &[[x, y]]) };
}

///
/// # Safety
///
/// The arguments are as `powersharp_render.h` asks for `path_sink_line`.
unsafe extern "C" fn entry_path_sink_line(sink: *mut PsPathSink, x: f32, y: f32) {
    // SAFETY: the ABI contract of the path-sink functions.
    unsafe { sink_push(sink, Verb::LineTo, &[[x, y]]) };
}

///
/// # Safety
///
/// The arguments are as `powersharp_render.h` asks for `path_sink_quad`.
unsafe extern "C" fn entry_path_sink_quad(sink: *mut PsPathSink, x1: f32, y1: f32, x: f32, y: f32) {
    // SAFETY: the ABI contract of the path-sink functions.
    unsafe { sink_push(sink, Verb::QuadTo, &[[x1, y1], [x, y]]) };
}

///
/// # Safety
///
/// The arguments are as `powersharp_render.h` asks for `path_sink_cubic`.
unsafe extern "C" fn entry_path_sink_cubic(
    sink: *mut PsPathSink,
    x1: f32,
    y1: f32,
    x2: f32,
    y2: f32,
    x: f32,
    y: f32,
) {
    // SAFETY: the ABI contract of the path-sink functions.
    unsafe { sink_push(sink, Verb::CubicTo, &[[x1, y1], [x2, y2], [x, y]]) };
}

///
/// # Safety
///
/// The arguments are as `powersharp_render.h` asks for `path_sink_close`.
unsafe extern "C" fn entry_path_sink_close(sink: *mut PsPathSink) {
    // SAFETY: the ABI contract of the path-sink functions.
    unsafe { sink_push(sink, Verb::Close, &[]) };
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::status::PS_OK;
    use core::ptr;

    #[test]
    fn table_size_matches_the_struct() {
        assert_eq!(API_TABLE.size as usize, size_of::<PsApi>());
        assert_eq!(API_TABLE.abi_major, 1);
        assert_eq!(API_TABLE.abi_minor, 0);
    }

    #[test]
    fn ps_get_api_hands_out_the_static_table() {
        let mut out: *const PsApi = ptr::null();
        // SAFETY: `out` is a valid, aligned local pointer.
        let status = unsafe { ps_get_api(1, 0, &mut out) };
        assert_eq!(status, PS_OK);
        assert!(ptr::eq(out, &raw const API_TABLE));
    }
}
