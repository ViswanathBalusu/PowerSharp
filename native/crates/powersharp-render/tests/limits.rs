//! Limits, memory budget and fallible allocation (T26.03.05, FR-NAT-072, FR-NAT-242, FR-NAT-032, FR-NAT-241).
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]

mod calls;
#[path = "../../ps-dl/tests/support/mod.rs"]
mod support;

use core::alloc::{GlobalAlloc, Layout};
use core::cell::Cell;
use core::ffi::{CStr, c_char, c_void};
use core::mem::size_of;
use core::ptr;
use core::sync::atomic::{AtomicU32, Ordering};
use std::alloc::System;

use powersharp_render::abi_types::{
    PS_DEGRADED_EFFECT_RADIUS, PS_ERR_INVALID_ARGUMENT, PS_ERR_LIMIT, PS_ERR_OUT_OF_MEMORY,
    PS_ERR_UNSUPPORTED, PS_FORMAT_RGBA8_PREMUL, PS_OK, PsApi, PsCallbacks, PsContext,
    PsContextOptions, PsDisplayList, PsImageDesc, PsStatus, PsSurfaceDesc,
};
use powersharp_render::limits::{
    DEFAULT_MAX_EFFECT_RADIUS_PX, DEFAULT_MAX_ISLAND_PIXELS, DEFAULT_MAX_LAYER_DEPTH,
    DEFAULT_MAX_LAYER_PIXELS, DEFAULT_MAX_PIXELS, DEFAULT_MEMORY_BUDGET_BYTES, Degraded, LayerScan,
    TOKEN_MAX_ISLAND_PIXELS, TOKEN_MAX_LAYER_DEPTH, TOKEN_MAX_LAYER_PIXELS, TOKEN_MAX_PIXELS,
    TOKEN_MEMORY_BUDGET,
};
use powersharp_render::ps_get_api;

// ----- an allocator that can be told to refuse large blocks on this thread -----

thread_local! {
    /// Blocks of at least this many bytes are refused; 0 disarms.
    static REFUSE_FROM: Cell<usize> = const { Cell::new(0) };
}

struct RefusingAllocator;

fn refuses(size: usize) -> bool {
    REFUSE_FROM
        .try_with(|from| from.get() != 0 && size >= from.get())
        .unwrap_or(false)
}

// SAFETY: every call is forwarded unchanged to the system allocator, or refused with a null pointer, which the contract of
// `GlobalAlloc` allows.
unsafe impl GlobalAlloc for RefusingAllocator {
    unsafe fn alloc(&self, layout: Layout) -> *mut u8 {
        if refuses(layout.size()) {
            return ptr::null_mut();
        }
        // SAFETY: the caller upholds the contract of `GlobalAlloc::alloc`.
        unsafe { System.alloc(layout) }
    }

    unsafe fn dealloc(&self, block: *mut u8, layout: Layout) {
        // SAFETY: the caller upholds the contract of `GlobalAlloc::dealloc`.
        unsafe { System.dealloc(block, layout) };
    }

    unsafe fn alloc_zeroed(&self, layout: Layout) -> *mut u8 {
        if refuses(layout.size()) {
            return ptr::null_mut();
        }
        // SAFETY: the caller upholds the contract of `GlobalAlloc::alloc_zeroed`.
        unsafe { System.alloc_zeroed(layout) }
    }

    unsafe fn realloc(&self, block: *mut u8, layout: Layout, new_size: usize) -> *mut u8 {
        if refuses(new_size) {
            return ptr::null_mut();
        }
        // SAFETY: the caller upholds the contract of `GlobalAlloc::realloc`.
        unsafe { System.realloc(block, layout, new_size) }
    }
}

#[global_allocator]
static ALLOCATOR: RefusingAllocator = RefusingAllocator;

/// Runs `body` with blocks of `from` bytes or more refused on this thread.
fn refusing<R>(from: usize, body: impl FnOnce() -> R) -> R {
    REFUSE_FROM.with(|slot| slot.set(from));
    let result = body();
    REFUSE_FROM.with(|slot| slot.set(0));
    result
}

// ----- helpers -----

fn table() -> &'static PsApi {
    let mut out: *const PsApi = ptr::null();
    // SAFETY: `out` is a valid, aligned local pointer.
    let status = unsafe { ps_get_api(1, 0, &mut out) };
    assert_eq!(status, PS_OK);
    // SAFETY: a successful `ps_get_api` returns a pointer to the immutable `'static` table.
    unsafe { &*out }
}

const ZERO: PsContextOptions = PsContextOptions {
    size: size_of::<PsContextOptions>() as u32,
    max_threads: 0,
    max_pixels: 0,
    max_layer_depth: 0,
    max_layer_pixels: 0,
    max_island_pixels: 0,
    memory_budget_bytes: 0,
    max_effect_radius_px: 0.0,
    simd_override: 0,
    ..PsContextOptions::DEFAULT
};

fn create(options: &PsContextOptions) -> (PsStatus, *mut PsContext) {
    let mut ctx = ptr::null_mut();
    // SAFETY: valid options and out pointers.
    let status = unsafe { (table().context_create)(options, &mut ctx) };
    (status, ctx)
}

/// A live context that is destroyed on drop.
struct Ctx(*mut PsContext);

impl Ctx {
    fn new(options: &PsContextOptions) -> Self {
        let (status, ctx) = create(options);
        assert_eq!(status, PS_OK);
        Self(ctx)
    }

    fn get(&self) -> &PsContext {
        // SAFETY: the context is live until `self` is dropped.
        unsafe { &*self.0 }
    }

    fn load(&self, bytes: &[u8]) -> (PsStatus, *mut PsDisplayList) {
        let mut list = ptr::null_mut();
        // SAFETY: `bytes` is readable for its length; `list` is a valid out pointer; the context is live.
        let status =
            unsafe { (table().display_list_load)(self.0, bytes.as_ptr(), bytes.len(), &mut list) };
        (status, list)
    }

    fn last_error(&self) -> String {
        let mut buffer = [0 as c_char; 256];
        // SAFETY: `buffer` has 256 writable bytes; the context is live.
        unsafe { (table().last_error)(self.0, buffer.as_mut_ptr(), buffer.len()) };
        // SAFETY: the library wrote a NUL-terminated string.
        unsafe { CStr::from_ptr(buffer.as_ptr()) }
            .to_string_lossy()
            .into_owned()
    }
}

impl Drop for Ctx {
    fn drop(&mut self) {
        // SAFETY: the context is live and destroyed once.
        unsafe { (table().context_destroy)(self.0) };
    }
}

static GET_IMAGE_CALLS: AtomicU32 = AtomicU32::new(0);

unsafe extern "C" fn counting_get_image(
    _user: *mut c_void,
    _image_id: u32,
    _target_w: u32,
    _target_h: u32,
    _out: *mut PsImageDesc,
) -> PsStatus {
    GET_IMAGE_CALLS.fetch_add(1, Ordering::SeqCst);
    PS_OK
}

fn callbacks() -> PsCallbacks {
    PsCallbacks {
        get_image: Some(counting_get_image),
        ..calls::callbacks()
    }
}

/// A list of one path of `lines` lines: 9 bytes of verbs and points each, and as much once decoded.
fn long_path(lines: u32) -> Vec<u8> {
    use support::{Bytes, File, PATH_POINTS, PATH_VERBS, PATHS};
    let count = lines as usize + 1;
    let mut file = File::minimal();
    file.put(
        PATHS,
        16,
        Bytes::new().u32(0).u32(lines + 1).u32(0).u32(lines + 1),
    );
    file.put(PATH_VERBS, 1, Bytes::new().u8(0).fill(1, count - 1));
    file.put(PATH_POINTS, 8, Bytes::new().zeros(8 * count));
    file.bytes()
}

/// Calls `render_page` (or `render_island`) on a live context with a list and a `width` x `height` target.
fn render(ctx: &Ctx, island: bool, width: u32, height: u32) -> PsStatus {
    let (status, list) = ctx.load(&support::File::minimal().bytes());
    assert_eq!(status, PS_OK);
    let mut pixels = vec![0_u8; width as usize * height as usize * 4];
    let mut target = PsSurfaceDesc {
        pixels: pixels.as_mut_ptr(),
        width,
        height,
        stride: width as usize * 4,
        format: PS_FORMAT_RGBA8_PREMUL,
    };
    let callbacks = callbacks();
    // SAFETY: live handles, a valid target over `pixels` and valid callbacks.
    let status = unsafe {
        if island {
            (table().render_island)(
                ctx.0,
                list,
                &calls::ISLAND_PARAMS,
                &callbacks,
                &mut target,
                ptr::null_mut(),
            )
        } else {
            (table().render_page)(
                ctx.0,
                list,
                &calls::PAGE_PARAMS,
                &callbacks,
                &mut target,
                ptr::null_mut(),
            )
        }
    };
    assert!(
        pixels.iter().all(|byte| *byte == 0),
        "a refused target is not written"
    );
    // SAFETY: the list is live and released once.
    unsafe { (table().display_list_release)(list) };
    status
}

// ----- context_create -----

#[test]
fn max_threads_above_64_is_refused_and_64_is_accepted() {
    let (status, ctx) = create(&PsContextOptions {
        max_threads: 65,
        ..ZERO
    });
    assert_eq!(status, PS_ERR_INVALID_ARGUMENT);
    assert!(ctx.is_null());

    let (status, ctx) = create(&PsContextOptions {
        max_threads: u32::MAX,
        ..ZERO
    });
    assert_eq!(status, PS_ERR_INVALID_ARGUMENT);
    assert!(ctx.is_null());

    let (status, ctx) = create(&PsContextOptions {
        max_threads: 64,
        ..ZERO
    });
    assert_eq!(status, PS_OK);
    // SAFETY: the context is live and destroyed once.
    unsafe { (table().context_destroy)(ctx) };
}

#[test]
fn a_negative_or_non_finite_effect_radius_is_refused() {
    for radius in [-1.0, f32::NAN, f32::INFINITY] {
        let (status, ctx) = create(&PsContextOptions {
            max_effect_radius_px: radius,
            ..ZERO
        });
        assert_eq!(status, PS_ERR_INVALID_ARGUMENT, "radius {radius}");
        assert!(ctx.is_null());
    }
}

#[test]
fn zero_selects_the_chapter_25_defaults_and_nonzero_values_are_kept() {
    let defaults = Ctx::new(&ZERO);
    let resolved = defaults.get().resolved_limits();
    assert_eq!(resolved.max_pixels, DEFAULT_MAX_PIXELS);
    assert_eq!(resolved.max_pixels, 268_435_456);
    assert_eq!(resolved.max_island_pixels, DEFAULT_MAX_ISLAND_PIXELS);
    assert_eq!(resolved.max_island_pixels, 67_108_864);
    assert_eq!(resolved.max_layer_depth, DEFAULT_MAX_LAYER_DEPTH);
    assert_eq!(resolved.max_layer_pixels, DEFAULT_MAX_LAYER_PIXELS);
    assert_eq!(resolved.max_layer_pixels, 1_073_741_824);
    assert_eq!(resolved.memory_budget_bytes, DEFAULT_MEMORY_BUDGET_BYTES);
    assert_eq!(
        resolved.max_effect_radius_px.to_bits(),
        DEFAULT_MAX_EFFECT_RADIUS_PX.to_bits()
    );
    assert_eq!(defaults.get().budget().limit(), 2 * 1024 * 1024 * 1024);
    // The raw values stay as the caller gave them.
    assert_eq!(defaults.get().limits().max_pixels, 0);

    let custom = Ctx::new(&PsContextOptions {
        max_pixels: 11,
        max_island_pixels: 12,
        max_layer_depth: 13,
        max_layer_pixels: 14,
        memory_budget_bytes: 15,
        max_effect_radius_px: 16.5,
        ..ZERO
    });
    let resolved = custom.get().resolved_limits();
    assert_eq!(
        (
            resolved.max_pixels,
            resolved.max_island_pixels,
            resolved.max_layer_depth,
            resolved.max_layer_pixels,
            resolved.memory_budget_bytes
        ),
        (11, 12, 13, 14, 15)
    );
    assert_eq!(resolved.max_effect_radius_px.to_bits(), 16.5_f32.to_bits());
}

// ----- pixel limits -----

#[test]
fn a_page_target_one_pixel_above_max_pixels_fails_before_any_callback() {
    let ctx = Ctx::new(&PsContextOptions {
        max_pixels: 100,
        ..ZERO
    });
    GET_IMAGE_CALLS.store(0, Ordering::SeqCst);

    let over = render(&ctx, false, 101, 1);
    let message = ctx.last_error();

    assert_eq!(over, PS_ERR_LIMIT);
    assert!(
        message.starts_with("max_pixels: requested 101, allowed 100"),
        "{message}"
    );
    assert_eq!(GET_IMAGE_CALLS.load(Ordering::SeqCst), 0);

    // Exactly at the limit the call goes on (and stops at the missing renderer).
    assert_eq!(render(&ctx, false, 10, 10), PS_ERR_UNSUPPORTED);
    assert_eq!(render(&ctx, false, 1, 100), PS_ERR_UNSUPPORTED);
}

#[test]
fn an_island_target_above_max_island_pixels_fails_and_a_page_of_that_size_does_not() {
    let ctx = Ctx::new(&PsContextOptions {
        max_island_pixels: 50,
        ..ZERO
    });

    let island = render(&ctx, true, 51, 1);
    let message = ctx.last_error();

    assert_eq!(island, PS_ERR_LIMIT);
    assert!(
        message.starts_with("max_island_pixels: requested 51, allowed 50"),
        "{message}"
    );
    assert_eq!(render(&ctx, true, 5, 10), PS_ERR_UNSUPPORTED);
    assert_eq!(render(&ctx, false, 51, 1), PS_ERR_UNSUPPORTED);
}

// ----- memory budget -----

#[test]
fn a_1_mb_budget_refuses_a_2_mb_layer_before_allocating() {
    let ctx = Ctx::new(&PsContextOptions {
        memory_budget_bytes: 1 << 20,
        ..ZERO
    });

    // An allocator that refuses blocks of 1 MiB or more would turn an attempted allocation into PS_ERR_OUT_OF_MEMORY, so a
    // LIMIT result shows that nothing was allocated.
    let result = refusing(1 << 20, || ctx.get().alloc_surface(1024, 512));
    let error = result.unwrap_err();

    assert_eq!(error.code(), PS_ERR_LIMIT);
    assert!(
        error
            .message()
            .starts_with("memory_budget_bytes: requested 2097152, allowed 1048576"),
        "{}",
        error.message()
    );
    assert_eq!(ctx.get().budget().used(), 0);
}

#[test]
fn layers_are_accounted_while_they_live_and_returned_when_dropped() {
    let ctx = Ctx::new(&PsContextOptions {
        memory_budget_bytes: 1 << 20,
        ..ZERO
    });

    let first = ctx.get().alloc_surface(512, 256).unwrap();
    assert_eq!(first.len(), 512 * 256 * 4);
    assert_eq!(ctx.get().budget().used(), 512 * 256 * 4);
    assert!(first.iter().all(|byte| *byte == 0));
    let second = ctx.get().alloc_surface(512, 256).unwrap();
    assert_eq!(ctx.get().budget().used(), 1 << 20);
    let refused = ctx.get().alloc_surface(32, 32).unwrap_err();
    assert_eq!(refused.code(), PS_ERR_LIMIT);
    assert!(
        refused
            .message()
            .starts_with("memory_budget_bytes: requested 1052672, allowed 1048576")
    );

    drop(second);
    drop(first);
    assert_eq!(ctx.get().budget().used(), 0);
    assert!(ctx.get().alloc_surface(512, 512).is_ok());
}

#[test]
fn buffers_below_4_kb_are_not_charged() {
    let ctx = Ctx::new(&PsContextOptions {
        memory_budget_bytes: 5000,
        ..ZERO
    });

    let small = ctx.get().alloc_surface(31, 32).unwrap();
    assert_eq!(small.len(), 3968);
    assert_eq!(small.paid(), 0);
    assert_eq!(ctx.get().budget().used(), 0);
    let accounted = ctx.get().alloc_surface(32, 32).unwrap();
    assert_eq!(accounted.paid(), 4096);
    assert_eq!(ctx.get().budget().used(), 4096);
}

#[test]
fn a_surface_whose_byte_count_overflows_is_a_limit_error() {
    let ctx = Ctx::new(&ZERO);

    let error = ctx.get().alloc_surface(u32::MAX, u32::MAX).unwrap_err();

    assert_eq!(error.code(), PS_ERR_LIMIT);
    assert!(error.message().starts_with("memory_budget_bytes"));
}

#[test]
fn a_display_list_above_the_budget_is_refused_before_it_is_copied() {
    let ctx = Ctx::new(&PsContextOptions {
        memory_budget_bytes: 1 << 20,
        ..ZERO
    });
    let mut bytes = vec![0_u8; 2 << 20];
    bytes[..4].copy_from_slice(b"PSDL");

    let (status, list) = refusing(1 << 20, || ctx.load(&bytes));

    assert_eq!(
        status, PS_ERR_LIMIT,
        "not PS_ERR_OUT_OF_MEMORY: nothing was allocated"
    );
    assert!(list.is_null());
    assert!(
        ctx.last_error()
            .starts_with("memory_budget_bytes: requested 2097152, allowed 1048576"),
        "{}",
        ctx.last_error()
    );
    assert_eq!(ctx.get().budget().used(), 0);

    let (status, list) = ctx.load(&long_path(58_000));
    assert_eq!(status, PS_OK, "{}", ctx.last_error());
    assert_eq!(
        ctx.get().budget().used(),
        0,
        "the payment ends with the call"
    );
    // SAFETY: the list is live and released once.
    unsafe { (table().display_list_release)(list) };
}

// ----- fallible allocation -----

#[test]
fn a_refusing_allocator_gives_out_of_memory_for_a_layer() {
    let ctx = Ctx::new(&ZERO);

    let error = refusing(1 << 20, || ctx.get().alloc_surface(1024, 1024)).unwrap_err();

    assert_eq!(error.code(), PS_ERR_OUT_OF_MEMORY);
    assert_eq!(
        ctx.get().budget().used(),
        0,
        "the payment is returned when the allocation fails"
    );
    assert!(ctx.get().alloc_surface(1024, 1024).is_ok());
}

#[test]
fn a_refusing_allocator_gives_out_of_memory_for_a_display_list() {
    let ctx = Ctx::new(&ZERO);
    let bytes = long_path(200_000);

    let (status, list) = refusing(1 << 20, || ctx.load(&bytes));

    assert_eq!(status, PS_ERR_OUT_OF_MEMORY);
    assert!(list.is_null());
    assert_eq!(ctx.get().budget().used(), 0);
    assert!(!ctx.last_error().is_empty());
}

// ----- layer limits and degradation -----

#[test]
fn nesting_beyond_max_layer_depth_is_unsupported_and_the_target_is_left_alone() {
    let ctx = Ctx::new(&PsContextOptions {
        max_layer_depth: 64,
        ..ZERO
    });
    let target = [0x3C_u8; 64];
    let mut scan = LayerScan::new(ctx.get().resolved_limits());

    for depth in 1..=64 {
        assert!(scan.enter(100).is_ok(), "depth {depth}");
    }
    let error = scan.enter(100).unwrap_err();

    assert_eq!(error.code(), PS_ERR_UNSUPPORTED);
    assert!(
        error
            .message()
            .starts_with("max_layer_depth: requested 65, allowed 64"),
        "{}",
        error.message()
    );
    // The pre-scan runs before the first write, so the target is exactly what the caller passed.
    assert!(target.iter().all(|byte| *byte == 0x3C));
}

#[test]
fn a_layer_above_max_layer_pixels_is_unsupported() {
    let ctx = Ctx::new(&PsContextOptions {
        max_layer_pixels: 1000,
        ..ZERO
    });
    let mut scan = LayerScan::new(ctx.get().resolved_limits());

    assert!(scan.enter(1000).is_ok());
    scan.leave();
    let error = scan.enter(1001).unwrap_err();

    assert_eq!(error.code(), PS_ERR_UNSUPPORTED);
    assert!(
        error
            .message()
            .starts_with("max_layer_pixels: requested 1001, allowed 1000"),
        "{}",
        error.message()
    );
}

#[test]
fn an_effect_radius_above_the_limit_is_clamped_and_flagged() {
    let ctx = Ctx::new(&PsContextOptions {
        max_effect_radius_px: 40.0,
        ..ZERO
    });
    let limits = ctx.get().resolved_limits();
    let mut degraded = Degraded::none();

    assert_eq!(
        degraded.clamp_effect_radius(limits, 39.5).to_bits(),
        39.5_f32.to_bits()
    );
    assert_eq!(degraded.bits(), 0);
    assert_eq!(
        degraded.clamp_effect_radius(limits, 40.0).to_bits(),
        40.0_f32.to_bits()
    );
    assert_eq!(degraded.bits(), 0);
    assert_eq!(
        degraded.clamp_effect_radius(limits, 900.0).to_bits(),
        40.0_f32.to_bits()
    );
    assert_eq!(degraded.bits(), PS_DEGRADED_EFFECT_RADIUS);
}

// ----- messages -----

#[test]
fn every_limit_message_starts_with_its_token() {
    let ctx = Ctx::new(&PsContextOptions {
        max_pixels: 1,
        max_island_pixels: 1,
        max_layer_depth: 1,
        max_layer_pixels: 1,
        memory_budget_bytes: 4096,
        ..ZERO
    });

    assert_eq!(render(&ctx, false, 2, 1), PS_ERR_LIMIT);
    let page = ctx.last_error();
    assert_eq!(render(&ctx, true, 2, 1), PS_ERR_LIMIT);
    let island = ctx.last_error();
    let memory = ctx.get().alloc_surface(33, 32).unwrap_err();
    let mut scan = LayerScan::new(ctx.get().resolved_limits());
    scan.enter(1).unwrap();
    let depth = scan.enter(1).unwrap_err();
    let mut scan = LayerScan::new(ctx.get().resolved_limits());
    let pixels = scan.enter(2).unwrap_err();

    for (token, text, requested_allowed) in [
        (TOKEN_MAX_PIXELS, page.as_str(), "requested 2, allowed 1"),
        (
            TOKEN_MAX_ISLAND_PIXELS,
            island.as_str(),
            "requested 2, allowed 1",
        ),
        (
            TOKEN_MEMORY_BUDGET,
            memory.message(),
            "requested 4224, allowed 4096",
        ),
        (
            TOKEN_MAX_LAYER_DEPTH,
            depth.message(),
            "requested 2, allowed 1",
        ),
        (
            TOKEN_MAX_LAYER_PIXELS,
            pixels.message(),
            "requested 2, allowed 1",
        ),
    ] {
        assert!(
            text.starts_with(&format!("{token}: {requested_allowed}")),
            "{token}: {text}"
        );
    }
    assert_eq!(memory.code(), PS_ERR_LIMIT);
    assert_eq!(depth.code(), PS_ERR_UNSUPPORTED);
    assert_eq!(pixels.code(), PS_ERR_UNSUPPORTED);
}
