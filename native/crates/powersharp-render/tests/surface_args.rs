//! Validation of `PsSurfaceDesc` through `render_page` and `render_island` (T26.03.01, FR-NAT-026, FR-NAT-241).

mod calls;
#[path = "../../ps-dl/tests/support/mod.rs"]
mod support;

use core::ffi::{CStr, c_char};
use core::mem::size_of;
use core::ptr;

use powersharp_render::abi_types::{
    PS_ERR_INVALID_ARGUMENT, PS_ERR_LIMIT, PS_ERR_UNSUPPORTED, PS_FORMAT_RGBA8_PREMUL, PS_OK,
    PsApi, PsContext, PsContextOptions, PsDisplayList, PsStatus, PsSurfaceDesc,
};
use powersharp_render::ps_get_api;

fn table() -> &'static PsApi {
    let mut out: *const PsApi = ptr::null();
    // SAFETY: `out` is a valid, aligned local pointer.
    let status = unsafe { ps_get_api(1, 0, &mut out) };
    assert_eq!(status, PS_OK);
    // SAFETY: a successful `ps_get_api` returns a pointer to the immutable `'static` table.
    unsafe { &*out }
}

/// A context with default limits (every field 0) and a loaded list.
struct Fixture {
    ctx: *mut PsContext,
    list: *mut PsDisplayList,
}

impl Fixture {
    fn new() -> Self {
        let api = table();
        let options = PsContextOptions {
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
        let mut ctx = ptr::null_mut();
        let mut list = ptr::null_mut();
        let bytes = support::File::minimal().bytes();
        // SAFETY: valid options, bytes and out pointers.
        let (created, loaded) = unsafe {
            let created = (api.context_create)(&options, &mut ctx);
            let loaded = (api.display_list_load)(ctx, bytes.as_ptr(), bytes.len(), &mut list);
            (created, loaded)
        };
        assert_eq!((created, loaded), (PS_OK, PS_OK));
        Self { ctx, list }
    }

    fn render_page(&self, target: *mut PsSurfaceDesc) -> PsStatus {
        // SAFETY: live handles; the target is a valid description or the case under test.
        unsafe {
            (table().render_page)(
                self.ctx,
                self.list,
                &calls::PAGE_PARAMS,
                &calls::callbacks(),
                target,
                ptr::null_mut(),
            )
        }
    }

    fn render_island(&self, target: *mut PsSurfaceDesc) -> PsStatus {
        // SAFETY: as for `render_page`.
        unsafe {
            (table().render_island)(
                self.ctx,
                self.list,
                &calls::ISLAND_PARAMS,
                &calls::callbacks(),
                target,
                ptr::null_mut(),
            )
        }
    }

    fn last_error(&self) -> String {
        let mut buffer = [0 as c_char; 256];
        // SAFETY: `buffer` has 256 writable bytes; the context is live.
        unsafe { (table().last_error)(self.ctx, buffer.as_mut_ptr(), buffer.len()) };
        // SAFETY: the library wrote a NUL-terminated string.
        unsafe { CStr::from_ptr(buffer.as_ptr()) }
            .to_string_lossy()
            .into_owned()
    }
}

impl Drop for Fixture {
    fn drop(&mut self) {
        // SAFETY: both handles are live and released once.
        unsafe {
            (table().display_list_release)(self.list);
            (table().context_destroy)(self.ctx);
        }
    }
}

fn desc(pixels: *mut u8, width: u32, height: u32, stride: usize, format: u32) -> PsSurfaceDesc {
    PsSurfaceDesc {
        pixels,
        width,
        height,
        stride,
        format,
    }
}

const NOT_IMPLEMENTED: PsStatus = PS_ERR_UNSUPPORTED;

#[test]
fn a_valid_target_passes_validation_and_is_not_written() {
    let fixture = Fixture::new();
    let mut pixels = [0x7E_u8; 3 * 16 + 12];
    let mut target = desc(pixels.as_mut_ptr(), 3, 4, 16, PS_FORMAT_RGBA8_PREMUL);

    let page = fixture.render_page(&mut target);
    let island = fixture.render_island(&mut target);

    assert_eq!((page, island), (NOT_IMPLEMENTED, NOT_IMPLEMENTED));
    assert!(fixture.last_error().contains("not implemented"));
    assert!(pixels.iter().all(|byte| *byte == 0x7E));
    assert_eq!(target.stride, 16, "the description is not modified");
}

#[test]
fn a_null_target_is_an_invalid_argument() {
    let fixture = Fixture::new();

    assert_eq!(
        fixture.render_page(ptr::null_mut()),
        PS_ERR_INVALID_ARGUMENT
    );
    assert!(fixture.last_error().contains("target is null"));
    assert_eq!(
        fixture.render_island(ptr::null_mut()),
        PS_ERR_INVALID_ARGUMENT
    );
}

#[test]
fn null_pixels_are_refused_unless_width_or_height_is_zero() {
    let fixture = Fixture::new();

    let mut with_pixels = desc(ptr::null_mut(), 2, 2, 8, PS_FORMAT_RGBA8_PREMUL);
    assert_eq!(
        fixture.render_page(&mut with_pixels),
        PS_ERR_INVALID_ARGUMENT
    );
    assert!(fixture.last_error().contains("pixels is null"));
    assert_eq!(
        fixture.render_island(&mut with_pixels),
        PS_ERR_INVALID_ARGUMENT
    );

    for (width, height) in [(0, 5), (5, 0), (0, 0)] {
        let mut empty = desc(ptr::null_mut(), width, height, 20, PS_FORMAT_RGBA8_PREMUL);
        assert_eq!(fixture.render_page(&mut empty), NOT_IMPLEMENTED);
    }
}

#[test]
fn a_stride_below_width_times_four_is_an_invalid_argument() {
    let fixture = Fixture::new();
    let mut pixels = [0_u8; 64];

    let mut one_short = desc(pixels.as_mut_ptr(), 4, 2, 15, PS_FORMAT_RGBA8_PREMUL);
    assert_eq!(fixture.render_page(&mut one_short), PS_ERR_INVALID_ARGUMENT);
    assert!(fixture.last_error().contains("stride 15"));

    let mut exact = desc(pixels.as_mut_ptr(), 4, 2, 16, PS_FORMAT_RGBA8_PREMUL);
    assert_eq!(fixture.render_page(&mut exact), NOT_IMPLEMENTED);
}

#[test]
fn an_unknown_format_is_an_invalid_argument() {
    let fixture = Fixture::new();
    let mut pixels = [0_u8; 64];

    for format in [0, 2, 3, u32::MAX] {
        let mut target = desc(pixels.as_mut_ptr(), 2, 2, 8, format);
        assert_eq!(
            fixture.render_page(&mut target),
            PS_ERR_INVALID_ARGUMENT,
            "format {format}"
        );
        assert!(fixture.last_error().contains("PS_FORMAT_RGBA8_PREMUL"));
    }
}

#[test]
fn an_overflowing_extent_is_a_limit_error() {
    let fixture = Fixture::new();
    let mut pixels = [0_u8; 16];

    // (height - 1) * stride overflows `usize` on every target.
    let mut huge = desc(
        pixels.as_mut_ptr(),
        1,
        u32::MAX,
        usize::MAX / 2,
        PS_FORMAT_RGBA8_PREMUL,
    );
    assert_eq!(fixture.render_page(&mut huge), PS_ERR_LIMIT);
    assert!(fixture.last_error().contains("overflows"));
    assert_eq!(fixture.render_island(&mut huge), PS_ERR_LIMIT);

    // The sum with the last row overflows.
    let mut last_row = desc(
        pixels.as_mut_ptr(),
        2,
        2,
        usize::MAX - 4,
        PS_FORMAT_RGBA8_PREMUL,
    );
    assert_eq!(fixture.render_page(&mut last_row), PS_ERR_LIMIT);
}

#[test]
fn a_wrong_kind_of_handle_is_refused_before_the_target_is_read() {
    let fixture = Fixture::new();

    // SAFETY: the list is passed where a context is expected on purpose; the target is null and must not be read first.
    let status = unsafe {
        (table().render_page)(
            fixture.list.cast(),
            fixture.list,
            ptr::null(),
            ptr::null(),
            ptr::null_mut(),
            ptr::null_mut(),
        )
    };

    assert_eq!(status, PS_ERR_INVALID_ARGUMENT);
}
