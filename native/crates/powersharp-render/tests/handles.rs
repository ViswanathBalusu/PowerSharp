//! Handle lifecycle through the function table (T26.01.04, FR-NAT-024, FR-NAT-021, FR-NAT-025).
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]

mod calls;
#[path = "../../ps-dl/tests/support/mod.rs"]
mod support;

use core::alloc::{GlobalAlloc, Layout};
use core::cell::Cell;
use core::ffi::{CStr, c_char};
use core::mem::size_of;
use core::ptr;
use std::alloc::System;

use powersharp_render::abi_types::{
    PS_ERR_DECODE, PS_ERR_INVALID_ARGUMENT, PS_ERR_LIMIT, PS_FORMAT_RGBA8_PREMUL, PS_OK, PsApi,
    PsContext, PsContextOptions, PsDisplayList, PsStatus, PsSurfaceDesc,
};
use powersharp_render::handles::{CONTEXT_TAG, DISPLAY_LIST_TAG};
use powersharp_render::ps_get_api;

// ----- a counting allocator -----
//
// The counter is per thread, so the other tests of this binary, which run on their own threads, cannot disturb a test that
// compares the live bytes before and after. `const` initialisation without a destructor means that reading the counter
// never allocates.

thread_local! {
    static LIVE_BYTES: Cell<i64> = const { Cell::new(0) };
}

struct CountingAllocator;

fn add_live(delta: i64) {
    // `try_with` because a thread that is shutting down must not panic inside the allocator.
    let _ = LIVE_BYTES.try_with(|live| live.set(live.get() + delta));
}

// SAFETY: every call is forwarded unchanged to the system allocator; the counter does not allocate.
unsafe impl GlobalAlloc for CountingAllocator {
    unsafe fn alloc(&self, layout: Layout) -> *mut u8 {
        // SAFETY: the caller upholds the contract of `GlobalAlloc::alloc`.
        let block = unsafe { System.alloc(layout) };
        if !block.is_null() {
            add_live(layout.size() as i64);
        }
        block
    }

    unsafe fn dealloc(&self, block: *mut u8, layout: Layout) {
        add_live(-(layout.size() as i64));
        // SAFETY: the caller upholds the contract of `GlobalAlloc::dealloc`.
        unsafe { System.dealloc(block, layout) };
    }

    unsafe fn alloc_zeroed(&self, layout: Layout) -> *mut u8 {
        // SAFETY: the caller upholds the contract of `GlobalAlloc::alloc_zeroed`.
        let block = unsafe { System.alloc_zeroed(layout) };
        if !block.is_null() {
            add_live(layout.size() as i64);
        }
        block
    }

    unsafe fn realloc(&self, block: *mut u8, layout: Layout, new_size: usize) -> *mut u8 {
        // SAFETY: the caller upholds the contract of `GlobalAlloc::realloc`.
        let moved = unsafe { System.realloc(block, layout, new_size) };
        if !moved.is_null() {
            add_live(new_size as i64 - layout.size() as i64);
        }
        moved
    }
}

#[global_allocator]
static ALLOCATOR: CountingAllocator = CountingAllocator;

fn live_bytes() -> i64 {
    LIVE_BYTES.with(Cell::get)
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

fn options() -> PsContextOptions {
    PsContextOptions {
        size: size_of::<PsContextOptions>() as u32,
        max_threads: 3,
        max_pixels: 1 << 27,
        max_layer_depth: 64,
        max_layer_pixels: 1 << 25,
        max_island_pixels: 1 << 23,
        memory_budget_bytes: 1 << 29,
        max_effect_radius_px: 120.0,
        simd_override: 1,
        ..PsContextOptions::DEFAULT
    }
}

/// The 1.0 options followed by 64 bytes that a later minor version might define; here they hold garbage.
#[repr(C)]
struct LargerOptions {
    head: PsContextOptions,
    trailing: [u8; 64],
}

const SENTINEL: usize = 0x1000;

fn sentinel_context() -> *mut PsContext {
    ptr::without_provenance_mut(SENTINEL)
}

fn sentinel_list() -> *mut PsDisplayList {
    ptr::without_provenance_mut(SENTINEL)
}

fn create_context() -> *mut PsContext {
    let mut ctx = ptr::null_mut();
    // SAFETY: valid options and out pointers.
    let status = unsafe { (table().context_create)(&options(), &mut ctx) };
    assert_eq!(status, PS_OK);
    assert!(!ctx.is_null());
    ctx
}

/// A display list file: an empty page of 100 x 50 points.
fn list_bytes() -> Vec<u8> {
    support::File::minimal().bytes()
}

fn load_list(ctx: *mut PsContext, bytes: &[u8]) -> (PsStatus, *mut PsDisplayList) {
    let mut list = sentinel_list();
    // SAFETY: `bytes` is readable for its length, `list` is a valid out pointer, `ctx` is a live context or the case under test.
    let status =
        unsafe { (table().display_list_load)(ctx, bytes.as_ptr(), bytes.len(), &mut list) };
    (status, list)
}

fn last_error_text(ctx: *const PsContext) -> String {
    let mut buffer = [0 as c_char; 256];
    // SAFETY: `buffer` has 256 writable bytes; `ctx` is a live context.
    let length = unsafe { (table().last_error)(ctx, buffer.as_mut_ptr(), buffer.len()) };
    assert!(length < buffer.len());
    // SAFETY: the library wrote a NUL-terminated string.
    unsafe { CStr::from_ptr(buffer.as_ptr()) }
        .to_string_lossy()
        .into_owned()
}

// ----- create, destroy, release -----

#[test]
fn create_returns_a_context_with_the_limits_of_the_options() {
    let ctx = create_context();

    // SAFETY: `ctx` is live until the destroy below.
    let limits = unsafe { *(*ctx).limits() };
    assert_eq!(limits.max_threads, 3);
    assert_eq!(limits.max_pixels, 1 << 27);
    assert_eq!(limits.max_layer_depth, 64);
    assert_eq!(limits.max_layer_pixels, 1 << 25);
    assert_eq!(limits.max_island_pixels, 1 << 23);
    assert_eq!(limits.memory_budget_bytes, 1 << 29);
    assert_eq!(limits.max_effect_radius_px.to_bits(), 120.0_f32.to_bits());
    assert_eq!(limits.simd_override, 1);
    // SAFETY: `ctx` is live and destroyed once.
    unsafe { (table().context_destroy)(ctx) };
}

#[test]
fn every_handle_starts_with_its_own_64_bit_tag() {
    let ctx = create_context();
    let (status, list) = load_list(ctx, &list_bytes());
    assert_eq!(status, PS_OK);

    // SAFETY: both handles are live and at least eight bytes long.
    let (context_tag, list_tag) = unsafe { (ctx.cast::<u64>().read(), list.cast::<u64>().read()) };

    assert_eq!(context_tag, CONTEXT_TAG);
    assert_eq!(list_tag, DISPLAY_LIST_TAG);
    assert_ne!(context_tag, list_tag);
    // SAFETY: each handle is released once.
    unsafe {
        (table().display_list_release)(list);
        (table().context_destroy)(ctx);
    }
}

#[test]
fn ten_thousand_contexts_and_lists_return_the_allocator_to_zero() {
    let api = table();
    let bytes = list_bytes();
    let before = live_bytes();
    let mut contexts: Vec<*mut PsContext> = Vec::with_capacity(10_000);
    let mut lists: Vec<*mut PsDisplayList> = Vec::with_capacity(10_000);
    let context_reserve = live_bytes();

    for _ in 0..10_000 {
        let ctx = create_context();
        let (status, list) = load_list(ctx, &bytes);
        assert_eq!(status, PS_OK);
        contexts.push(ctx);
        lists.push(list);
    }
    assert!(
        live_bytes() > context_reserve,
        "the counting allocator sees the handles"
    );
    for list in lists.drain(..) {
        // SAFETY: each list was loaded once and is released once.
        unsafe { (api.display_list_release)(list) };
    }
    for ctx in contexts.drain(..) {
        // SAFETY: each context was created once and is destroyed once.
        unsafe { (api.context_destroy)(ctx) };
    }
    drop(contexts);
    drop(lists);

    assert_eq!(live_bytes(), before, "every handle was freed");
}

#[test]
fn create_and_destroy_in_a_loop_returns_the_allocator_to_zero() {
    let bytes = list_bytes();
    let before = live_bytes();

    for round in 0..10_000 {
        let ctx = create_context();
        let (status, list) = load_list(ctx, &bytes);
        assert_eq!(status, PS_OK);
        if round % 100 == 0 {
            // A failure leaves a message in the slot; it is freed with the context.
            let (failed, none) = load_list(ctx, b"nope");
            assert_eq!(failed, PS_ERR_DECODE);
            assert!(none.is_null());
        }
        // SAFETY: each handle is released once.
        unsafe {
            (table().display_list_release)(list);
            (table().context_destroy)(ctx);
        }
    }

    assert_eq!(live_bytes(), before);
}

#[test]
fn null_destroy_and_release_are_no_ops() {
    let before = live_bytes();

    // SAFETY: null is accepted by contract (FR-NAT-024).
    unsafe {
        (table().context_destroy)(ptr::null_mut());
        (table().display_list_release)(ptr::null_mut());
    }

    assert_eq!(live_bytes(), before);
}

// ----- options -----

#[test]
fn a_null_options_or_out_is_an_invalid_argument() {
    let api = table();
    let mut ctx = sentinel_context();
    let valid = options();

    // SAFETY: null arguments are the cases under test; the library must reject them without dereferencing.
    let (null_options, null_out) = unsafe {
        (
            (api.context_create)(ptr::null(), &mut ctx),
            (api.context_create)(&valid, ptr::null_mut()),
        )
    };

    assert_eq!(null_options, PS_ERR_INVALID_ARGUMENT);
    assert_eq!(null_out, PS_ERR_INVALID_ARGUMENT);
    assert!(
        ctx.is_null(),
        "a failed create leaves no stale handle in out"
    );
}

#[test]
fn undersized_options_are_rejected_and_nothing_is_allocated() {
    let before = live_bytes();

    for size in [0, 1, 4, size_of::<PsContextOptions>() as u32 - 1] {
        let mut small = options();
        small.size = size;
        let mut ctx = sentinel_context();

        // SAFETY: valid pointers; only the `size` field is wrong.
        let status = unsafe { (table().context_create)(&small, &mut ctx) };

        assert_eq!(status, PS_ERR_INVALID_ARGUMENT, "size {size}");
        assert!(ctx.is_null(), "size {size}");
    }

    assert_eq!(live_bytes(), before);
}

#[test]
fn an_options_struct_with_only_its_size_field_in_reach_is_never_read_past_the_end() {
    // The buffer is 8 bytes long, aligned like the options struct, and its size field says 8: the library must refuse it
    // after reading the size field, before it reads the 1.0 fields that lie beyond the end of the buffer.
    #[repr(align(8))]
    struct Aligned([u8; 8]);
    let aligned = Aligned([8, 0, 0, 0, 0, 0, 0, 0]);
    assert_eq!(aligned.0.len(), 8);
    let mut ctx = sentinel_context();

    // SAFETY: the library reads the `size` field (four bytes) and stops there because it is below the 1.0 size.
    let status = unsafe { (table().context_create)(ptr::from_ref(&aligned).cast(), &mut ctx) };

    assert_eq!(status, PS_ERR_INVALID_ARGUMENT);
    assert!(ctx.is_null());
}

#[test]
fn an_options_struct_at_a_multiple_of_four_is_accepted_and_at_an_odd_address_is_refused() {
    // The C compiler for 32-bit Windows aligns a local struct with 64-bit fields to 4 bytes only.
    const SIZE: usize = size_of::<PsContextOptions>();
    #[repr(align(8))]
    struct Buffer([u8; SIZE + 8]);
    for (offset, expected) in [
        (0, PS_OK),
        (4, PS_OK),
        (1, PS_ERR_INVALID_ARGUMENT),
        (2, PS_ERR_INVALID_ARGUMENT),
    ] {
        let mut buffer = Buffer([0; SIZE + 8]);
        // SAFETY: the offset leaves room for the struct in the buffer, and the write asks for no alignment.
        let place = unsafe {
            let place = buffer.0.as_mut_ptr().add(offset).cast::<PsContextOptions>();
            place.write_unaligned(options());
            place
        };
        let mut ctx = sentinel_context();

        // SAFETY: `place` holds valid options; only its alignment differs.
        let status = unsafe { (table().context_create)(place, &mut ctx) };

        assert_eq!(status, expected, "offset {offset}");
        assert_eq!(ctx.is_null(), expected != PS_OK, "offset {offset}");
        // SAFETY: `ctx` is null or was created above and is destroyed once.
        unsafe { (table().context_destroy)(ctx) };
    }
}

#[test]
fn an_options_struct_64_bytes_larger_with_non_zero_trailing_bytes_is_accepted() {
    let mut larger = LargerOptions {
        head: options(),
        trailing: [0xFF; 64],
    };
    larger.head.size = size_of::<LargerOptions>() as u32;
    let mut ctx = ptr::null_mut();

    // SAFETY: `larger` is a valid, aligned struct that starts with the 1.0 fields and is `size` bytes long.
    let status = unsafe { (table().context_create)(ptr::from_ref(&larger.head), &mut ctx) };

    assert_eq!(status, PS_OK);
    assert!(!ctx.is_null());
    // SAFETY: `ctx` is live until the destroy below.
    let limits = unsafe { *(*ctx).limits() };
    assert_eq!(limits.max_pixels, 1 << 27);
    assert_eq!(limits.simd_override, 1);
    assert_eq!(
        larger.trailing, [0xFF; 64],
        "the library does not write to the caller's struct"
    );
    // SAFETY: `ctx` is live and destroyed once.
    unsafe { (table().context_destroy)(ctx) };
}

// ----- display_list_load -----

#[test]
fn the_caller_buffer_can_be_overwritten_after_load_without_changing_the_list() {
    let ctx = create_context();
    let mut buffer = list_bytes();

    let (status, list) = load_list(ctx, &buffer);
    assert_eq!(status, PS_OK);
    buffer.fill(0xEE);

    // SAFETY: `list` is live until the release below.
    let page = unsafe { (*list).list() }.page;
    assert_eq!((page.width, page.height), (100.0, 50.0));
    // SAFETY: each handle is released once.
    unsafe {
        (table().display_list_release)(list);
        (table().context_destroy)(ctx);
    }
}

#[test]
fn an_empty_or_short_or_foreign_buffer_is_a_decode_error_recorded_in_the_context() {
    let ctx = create_context();

    for bytes in [&b""[..], b"PSD", b"PSDX1234", b"psdl"] {
        let (status, list) = if bytes.is_empty() {
            // A zero-length buffer still needs a non-null pointer: `data` is what is checked first.
            let mut list = sentinel_list();
            // SAFETY: a dangling, non-null pointer with length 0 is never read.
            let status = unsafe {
                (table().display_list_load)(
                    ctx,
                    ptr::NonNull::<u8>::dangling().as_ptr(),
                    0,
                    &mut list,
                )
            };
            (status, list)
        } else {
            load_list(ctx, bytes)
        };

        assert_eq!(status, PS_ERR_DECODE, "{bytes:?}");
        assert!(list.is_null(), "{bytes:?}");
        assert!(last_error_text(ctx).contains("PSDL"), "{bytes:?}");
    }
    // SAFETY: `ctx` is live and destroyed once.
    unsafe { (table().context_destroy)(ctx) };
}

#[test]
fn load_rejects_null_arguments_with_an_invalid_argument() {
    let api = table();
    let ctx = create_context();
    let mut list = sentinel_list();
    let bytes = list_bytes();

    // SAFETY: null arguments are the cases under test.
    let statuses = unsafe {
        [
            (api.display_list_load)(ctx, ptr::null(), 12, &mut list),
            (api.display_list_load)(ctx, bytes.as_ptr(), bytes.len(), ptr::null_mut()),
            (api.display_list_load)(ptr::null_mut(), bytes.as_ptr(), bytes.len(), &mut list),
        ]
    };

    assert_eq!(statuses, [PS_ERR_INVALID_ARGUMENT; 3]);
    assert!(list.is_null());
    // SAFETY: `ctx` is live and destroyed once.
    unsafe { (api.context_destroy)(ctx) };
}

#[test]
fn a_length_above_isize_max_is_a_limit_error_and_the_data_is_not_read() {
    let ctx = create_context();
    let mut list = sentinel_list();
    let bytes = list_bytes();

    // SAFETY: the library rejects the length before it forms a slice, so only the pointer is inspected.
    let status = unsafe { (table().display_list_load)(ctx, bytes.as_ptr(), usize::MAX, &mut list) };

    assert_eq!(status, PS_ERR_LIMIT);
    assert!(list.is_null());
    // SAFETY: `ctx` is live and destroyed once.
    unsafe { (table().context_destroy)(ctx) };
}

// ----- wrong-kind handles -----

#[test]
fn a_list_passed_as_a_context_is_an_invalid_argument() {
    let api = table();
    let ctx = create_context();
    let (status, list) = load_list(ctx, &list_bytes());
    assert_eq!(status, PS_OK);
    let mut second = sentinel_list();
    let bytes = list_bytes();

    // SAFETY: the list pointer is deliberately passed where a context is expected; the library must check the tag.
    let loaded =
        unsafe { (api.display_list_load)(list.cast(), bytes.as_ptr(), bytes.len(), &mut second) };
    // SAFETY: as above, for the entries that take a context first.
    let rendered = unsafe {
        (api.render_page)(
            list.cast(),
            list,
            ptr::null(),
            ptr::null(),
            ptr::null_mut(),
            ptr::null_mut(),
        )
    };
    // SAFETY: as above.
    let resampled = unsafe { (api.resample)(list.cast(), ptr::null(), ptr::null_mut(), 0) };
    // SAFETY: as above.
    let blurred = unsafe { (api.blur)(list.cast(), ptr::null_mut(), 1.0, 1.0) };

    assert_eq!(loaded, PS_ERR_INVALID_ARGUMENT);
    assert!(second.is_null());
    assert_eq!(rendered, PS_ERR_INVALID_ARGUMENT);
    assert_eq!(resampled, PS_ERR_INVALID_ARGUMENT);
    assert_eq!(blurred, PS_ERR_INVALID_ARGUMENT);
    // SAFETY: each handle is released once.
    unsafe {
        (api.display_list_release)(list);
        (api.context_destroy)(ctx);
    }
}

#[test]
fn a_context_passed_as_a_list_is_an_invalid_argument() {
    let api = table();
    let ctx = create_context();

    // SAFETY: the context pointer is deliberately passed where a list is expected; the library must check the tag.
    let rendered = unsafe {
        (api.render_page)(
            ctx,
            ctx.cast_const().cast::<PsDisplayList>(),
            ptr::null(),
            ptr::null(),
            ptr::null_mut(),
            ptr::null_mut(),
        )
    };
    // SAFETY: as above.
    let island = unsafe {
        (api.render_island)(
            ctx,
            ctx.cast_const().cast::<PsDisplayList>(),
            ptr::null(),
            ptr::null(),
            ptr::null_mut(),
            ptr::null_mut(),
        )
    };

    assert_eq!(rendered, PS_ERR_INVALID_ARGUMENT);
    assert_eq!(island, PS_ERR_INVALID_ARGUMENT);
    assert!(
        last_error_text(ctx).contains("not a display list"),
        "the live context records why the list was refused"
    );
    // SAFETY: `ctx` is live and destroyed once.
    unsafe { (api.context_destroy)(ctx) };
}

#[test]
fn destroy_and_release_ignore_a_handle_of_the_other_kind() {
    let api = table();
    let ctx = create_context();
    let (status, list) = load_list(ctx, &list_bytes());
    assert_eq!(status, PS_OK);
    let before = live_bytes();

    // SAFETY: each pointer is deliberately passed to the function of the other kind, which must leave it alone.
    unsafe {
        (api.context_destroy)(list.cast());
        (api.display_list_release)(ctx.cast());
    }

    assert_eq!(live_bytes(), before, "nothing was freed");
    // SAFETY: both handles are still live (the calls above ignored them) and are freed once, by their own functions.
    unsafe {
        assert_eq!((*list).list().page.width, 100.0);
        assert_eq!((*ctx).limits().max_threads, 3);
        (api.display_list_release)(list);
        (api.context_destroy)(ctx);
    }
}

#[test]
fn a_wrong_kind_or_foreign_context_pointer_never_reaches_the_rendering_stubs() {
    let api = table();
    let foreign = [0x1122_3344_5566_7788_u64; 8];
    let mut list = sentinel_list();
    let bytes = list_bytes();

    // SAFETY: `foreign` is readable for 64 bytes; its first word is not a handle tag.
    let (loaded, rendered) = unsafe {
        (
            (api.display_list_load)(
                foreign.as_ptr().cast_mut().cast(),
                bytes.as_ptr(),
                bytes.len(),
                &mut list,
            ),
            (api.render_page)(
                foreign.as_ptr().cast_mut().cast(),
                ptr::null(),
                ptr::null(),
                ptr::null(),
                ptr::null_mut(),
                ptr::null_mut(),
            ),
        )
    };

    assert_eq!(loaded, PS_ERR_INVALID_ARGUMENT);
    assert!(list.is_null());
    assert_eq!(rendered, PS_ERR_INVALID_ARGUMENT);
}

#[test]
fn an_island_with_valid_handles_is_drawn() {
    let api = table();
    let ctx = create_context();
    let (status, list) = load_list(ctx, &list_bytes());
    assert_eq!(status, PS_OK);

    let mut pixels = [0_u8; 16];
    let mut target = PsSurfaceDesc {
        pixels: pixels.as_mut_ptr(),
        width: 2,
        height: 2,
        stride: 8,
        format: PS_FORMAT_RGBA8_PREMUL,
    };

    // SAFETY: valid handles, parameters and callbacks, and a valid 2 x 2 target.
    let rendered = unsafe {
        (api.render_island)(
            ctx,
            list,
            &calls::ISLAND_PARAMS,
            &calls::callbacks(),
            &mut target,
            ptr::null_mut(),
        )
    };

    assert_eq!(rendered, PS_OK, "{}", last_error_text(ctx));
    // SAFETY: each handle is released once.
    unsafe {
        (api.display_list_release)(list);
        (api.context_destroy)(ctx);
    }
}

#[test]
fn one_list_loads_into_two_contexts_and_outlives_the_first() {
    let api = table();
    let first = create_context();
    let second = create_context();
    let (status, list) = load_list(first, &list_bytes());
    assert_eq!(status, PS_OK);

    // The list owns its bytes, so destroying the context that loaded it does not affect it (FR-NAT-031).
    // SAFETY: each handle is released once and `list` is read while it is live.
    unsafe {
        (api.context_destroy)(first);
        assert_eq!((*list).list().page.width, 100.0);
        (api.display_list_release)(list);
        (api.context_destroy)(second);
    }
}
