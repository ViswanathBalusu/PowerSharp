//! The function-level conformance suite (T26.17.02, TR-NAT-001, FR-NAT-020, FR-NAT-021, FR-NAT-023, FR-NAT-024).
//!
//! `native/tests/c-harness/cases.h` lists the cases with their statuses. The tests here run them from Rust, and
//! `conformance.c` runs the same list from C.

#![allow(
    clippy::disallowed_methods,
    clippy::disallowed_types,
    clippy::indexing_slicing,
    clippy::panic,
    clippy::unwrap_used,
    reason = "a test reads its files"
)]

use core::ffi::{CStr, c_char, c_int, c_void};
use core::mem::size_of;
use core::ptr;
use std::path::Path;

use powersharp_render::abi_types::{
    PS_ERR_ABI_MISMATCH, PS_ERR_DECODE, PS_ERR_INVALID_ARGUMENT, PS_ERR_UNSUPPORTED,
    PS_FORMAT_RGBA8_PREMUL, PS_OK, PsApi, PsCallbacks, PsContext, PsContextOptions, PsDisplayList,
    PsImageDesc, PsIslandParams, PsPathSink, PsRenderParams, PsRenderResult, PsStatus,
    PsSurfaceDesc,
};
use powersharp_render::ps_get_api;

const CASES: &str = include_str!("../../../tests/c-harness/cases.h");
const LIST: &str = "../../../tests/fixtures/psdl/fill-star-evenodd.psdl";
const SIDE: u32 = 16;
const STRIDE: usize = 64;

// SAFETY: `ps_conformance_run` is defined in conformance.c, which build.rs compiles into the archive; it reads `length`
// bytes and returns the number of failed checks.
#[link(name = "ps_c_harness", kind = "static")]
unsafe extern "C" {
    fn ps_conformance_run(data: *const u8, length: usize) -> c_int;
}

/// A struct and bytes behind it that a 1.0 library must not look at.
#[repr(C)]
struct Larger<T> {
    base: T,
    trailing: [u8; 40],
}

impl<T> Larger<T> {
    fn new(base: T) -> Self {
        Self {
            base,
            trailing: [0xAB; 40],
        }
    }

    /// The `size` that a case name asks for: `size_zero`, `size_short` or `size_long`.
    fn size(name: &str) -> u32 {
        let size = match name.split_once("size_").unwrap().1 {
            "zero" => 0,
            "short" => size_of::<T>() - 1,
            "long" => size_of::<Self>(),
            other => panic!("unknown size {other}"),
        };
        u32::try_from(size).unwrap()
    }
}

struct Fixture {
    api: &'static PsApi,
    bytes: Vec<u8>,
    ctx: *mut PsContext,
    list: *mut PsDisplayList,
}

unsafe extern "C" fn get_image(
    _: *mut c_void,
    _: u32,
    _: u32,
    _: u32,
    _: *mut PsImageDesc,
) -> PsStatus {
    PS_ERR_UNSUPPORTED
}

unsafe extern "C" fn release_image(_: *mut c_void, _: u32, _: *const PsImageDesc) {}

unsafe extern "C" fn get_glyph_outline(_: *mut c_void, _: u32, _: *mut PsPathSink) -> PsStatus {
    PS_ERR_UNSUPPORTED
}

fn list_bytes() -> Vec<u8> {
    std::fs::read(Path::new(env!("CARGO_MANIFEST_DIR")).join(LIST)).unwrap()
}

fn surface(pixels: &mut [u8]) -> PsSurfaceDesc {
    PsSurfaceDesc {
        pixels: pixels.as_mut_ptr(),
        width: SIDE,
        height: SIDE,
        stride: STRIDE,
        format: PS_FORMAT_RGBA8_PREMUL,
    }
}

/// `value`, or null when a case asks for it.
fn unless<T>(is_null: bool, value: *const T) -> *const T {
    if is_null { ptr::null() } else { value }
}

impl Fixture {
    fn new() -> Self {
        let mut api: *const PsApi = ptr::null();
        // SAFETY: `api` is a local, and a table that was given is static.
        let api = unsafe {
            assert_eq!(ps_get_api(1, 0, &mut api), PS_OK);
            &*api
        };
        let bytes = list_bytes();
        let (mut ctx, mut list) = (ptr::null_mut(), ptr::null_mut());
        // SAFETY: every pointer is to a live local or a live handle.
        unsafe {
            assert_eq!(
                (api.context_create)(&PsContextOptions::DEFAULT, &mut ctx),
                PS_OK
            );
            let status = (api.display_list_load)(ctx, bytes.as_ptr(), bytes.len(), &mut list);
            assert_eq!(status, PS_OK);
        }
        Self {
            api,
            bytes,
            ctx,
            list,
        }
    }

    /// The context of a case.
    fn context(&self, name: &str) -> *mut PsContext {
        match name {
            "null_context" => ptr::null_mut(),
            "wrong_kind" | "wrong_kind_context" => self.list.cast(),
            _ => self.ctx,
        }
    }

    fn last_error(&self, ctx: *const PsContext) -> String {
        let mut buffer = [0 as c_char; 512];
        // SAFETY: the context is live or null, and the buffer has the capacity that is stated.
        unsafe {
            (self.api.last_error)(ctx, buffer.as_mut_ptr(), buffer.len());
            CStr::from_ptr(buffer.as_ptr()).to_str().unwrap().to_owned()
        }
    }

    fn context_create(&self, name: &str) -> PsStatus {
        let mut options = Larger::new(PsContextOptions::DEFAULT);
        match name {
            "too_many_threads" => options.base.max_threads = 65,
            "negative_radius" => options.base.max_effect_radius_px = -1.0,
            "nan_radius" => options.base.max_effect_radius_px = f32::NAN,
            "scalar_kernels" => options.base.simd_override = 1,
            "unknown_kernels" => options.base.simd_override = 6,
            "valid" | "null_options" | "null_out" => {}
            size => options.base.size = Larger::<PsContextOptions>::size(size),
        }
        let mut ctx = ptr::null_mut();
        let out: *mut *mut PsContext = &mut ctx;
        let out = if name == "null_out" {
            ptr::null_mut()
        } else {
            out
        };
        let options = unless(name == "null_options", (&raw const options).cast());
        // SAFETY: the options have as many bytes as their size says, and `out` is null or a local.
        let status = unsafe { (self.api.context_create)(options, out) };
        assert_eq!(status == PS_OK, !ctx.is_null());
        // SAFETY: the context is null or live, and nothing else has it.
        unsafe { (self.api.context_destroy)(ctx) };
        status
    }

    fn display_list_load(&self, name: &str) -> PsStatus {
        let length = match name {
            "no_bytes" => 0,
            "half_the_bytes" => self.bytes.len() / 2,
            "valid" | "null_context" | "wrong_kind" | "null_data" | "null_out" => self.bytes.len(),
            other => panic!("unknown case {other}"),
        };
        let mut list = ptr::null_mut();
        let out: *mut *mut PsDisplayList = &mut list;
        let out = if name == "null_out" {
            ptr::null_mut()
        } else {
            out
        };
        let data = unless(name == "null_data", self.bytes.as_ptr());
        // SAFETY: the data is null or has the bytes that are stated, and `out` is null or a local.
        let status = unsafe { (self.api.display_list_load)(self.context(name), data, length, out) };
        assert_eq!(status == PS_OK, !list.is_null());
        // SAFETY: the list is null or live, and nothing else has it.
        unsafe { (self.api.display_list_release)(list) };
        status
    }

    fn render(&self, name: &str, is_island: bool) -> PsStatus {
        let transform = [1.0, 0.0, 0.0, 1.0, 0.0, 0.0];
        let mut page = Larger::new(PsRenderParams {
            size: size_of::<PsRenderParams>() as u32,
            flags: 0,
            device_transform: transform,
            interpolation_override: 0,
        });
        let mut island = Larger::new(PsIslandParams {
            size: size_of::<PsIslandParams>() as u32,
            flags: 0,
            layer_command_index: -1,
            device_transform: transform,
        });
        let mut callbacks = Larger::new(PsCallbacks {
            size: size_of::<PsCallbacks>() as u32,
            user: ptr::null_mut(),
            get_image: Some(get_image),
            release_image: Some(release_image),
            get_glyph_outline: Some(get_glyph_outline),
            cancel_flag: ptr::null(),
        });
        let mut result = Larger::new(PsRenderResult {
            size: size_of::<PsRenderResult>() as u32,
            degraded_flags: 0,
        });
        let mut pixels = vec![0; STRIDE * SIDE as usize];
        let mut target = surface(&mut pixels);
        match name {
            "null_pixels" => target.pixels = ptr::null_mut(),
            "stride_short" => target.stride = STRIDE - 1,
            "unknown_format" => target.format = 99,
            "no_such_layer" if is_island => island.base.layer_command_index = i32::MAX,
            _ if name.starts_with("params_") => {
                page.base.size = Larger::<PsRenderParams>::size(name);
                island.base.size = Larger::<PsIslandParams>::size(name);
            }
            _ if name.starts_with("callbacks_") => {
                callbacks.base.size = Larger::<PsCallbacks>::size(name);
            }
            _ if name.starts_with("result_") => {
                result.base.size = Larger::<PsRenderResult>::size(name);
            }
            "valid" | "null_context" | "wrong_kind_context" | "null_list" | "wrong_kind_list"
            | "null_params" | "null_callbacks" | "null_target" | "null_result" => {}
            other => panic!("unknown case {other}"),
        }
        let ctx = self.context(name);
        let list = match name {
            "null_list" => ptr::null(),
            "wrong_kind_list" => self.ctx.cast_const().cast(),
            _ => self.list.cast_const(),
        };
        let callbacks = unless(name == "null_callbacks", (&raw const callbacks).cast());
        let target = unless(name == "null_target", &raw const target).cast_mut();
        let result: *const PsRenderResult = (&raw const result).cast();
        let result = unless(name == "null_result", result).cast_mut();
        let has_params = name != "null_params";
        // SAFETY: every struct has as many bytes as its size says, the target covers its stride times its height, and the
        // handles are live or null.
        unsafe {
            if is_island {
                let params = unless(!has_params, (&raw const island).cast());
                (self.api.render_island)(ctx, list, params, callbacks, target, result)
            } else {
                let params = unless(!has_params, (&raw const page).cast());
                (self.api.render_page)(ctx, list, params, callbacks, target, result)
            }
        }
    }

    fn resample(&self, name: &str) -> PsStatus {
        let source_pixels = vec![0_u8; STRIDE * SIDE as usize];
        let mut pixels = source_pixels.clone();
        let mut target = surface(&mut pixels);
        let mut source = PsImageDesc {
            pixels: source_pixels.as_ptr(),
            width: SIDE,
            height: SIDE,
            stride: STRIDE,
            format: PS_FORMAT_RGBA8_PREMUL,
        };
        let mut filter = 0;
        match name {
            "null_source_pixels" => source.pixels = ptr::null(),
            "source_stride_short" => source.stride = STRIDE - 1,
            "null_target_pixels" => target.pixels = ptr::null_mut(),
            "target_stride_short" => target.stride = STRIDE - 1,
            "unknown_filter" => filter = 99,
            "valid" | "null_context" | "wrong_kind" | "null_source" | "null_target" => {}
            other => panic!("unknown case {other}"),
        }
        let source = unless(name == "null_source", &raw const source);
        let target = unless(name == "null_target", &raw const target).cast_mut();
        // SAFETY: both descriptions are null or cover their pixels, which live across the call.
        unsafe { (self.api.resample)(self.context(name), source, target, filter) }
    }

    fn blur(&self, name: &str) -> PsStatus {
        let mut pixels = vec![0; STRIDE * SIDE as usize];
        let mut image = surface(&mut pixels);
        let mut sigma = 1.5;
        match name {
            "null_pixels" => image.pixels = ptr::null_mut(),
            "stride_short" => image.stride = STRIDE - 1,
            "negative_sigma" => sigma = -1.0,
            "nan_sigma" => sigma = f32::NAN,
            "infinite_sigma" => sigma = f32::INFINITY,
            "valid" | "null_context" | "wrong_kind" | "null_image" => {}
            other => panic!("unknown case {other}"),
        }
        let image = unless(name == "null_image", &raw const image).cast_mut();
        // SAFETY: the description is null or covers its pixels, which live across the call.
        unsafe { (self.api.blur)(self.context(name), image, sigma, 1.5) }
    }

    /// The functions without a status: they have to return and to leave handles of another kind alone.
    fn without_status(&self, function: &str, name: &str) -> PsStatus {
        let is_null = match name {
            "null" => true,
            "wrong_kind" => false,
            other => panic!("unknown case {other}"),
        };
        let list = unless(is_null, self.list.cast_const()).cast_mut();
        let ctx = unless(is_null, self.ctx.cast_const()).cast_mut();
        // SAFETY: the functions tell the kind of a live handle from its tag and ignore null.
        unsafe {
            match function {
                "context_destroy" => (self.api.context_destroy)(list.cast()),
                "display_list_release" => (self.api.display_list_release)(ctx.cast()),
                "path_sink" => {
                    let sink = ctx.cast();
                    (self.api.path_sink_move_to)(sink, 1.0, 2.0);
                    (self.api.path_sink_line_to)(sink, 1.0, 2.0);
                    (self.api.path_sink_quad_to)(sink, 1.0, 2.0, 3.0, 4.0);
                    (self.api.path_sink_cubic_to)(sink, 1.0, 2.0, 3.0, 4.0, 5.0, 6.0);
                    (self.api.path_sink_close)(sink);
                }
                other => panic!("unknown function {other}"),
            }
        }
        PS_OK
    }

    fn run(&self, function: &str, name: &str) -> PsStatus {
        match function {
            "context_create" => self.context_create(name),
            "display_list_load" => self.display_list_load(name),
            "render_page" => self.render(name, false),
            "render_island" => self.render(name, true),
            "resample" => self.resample(name),
            "blur" => self.blur(name),
            _ => self.without_status(function, name),
        }
    }
}

impl Drop for Fixture {
    fn drop(&mut self) {
        // SAFETY: both handles are live and freed once.
        unsafe {
            (self.api.display_list_release)(self.list);
            (self.api.context_destroy)(self.ctx);
        }
    }
}

/// The function, the name and the status of each case.
fn cases() -> Vec<(&'static str, &'static str, PsStatus)> {
    let cases = CASES.lines().filter_map(|line| {
        let line = line.strip_prefix("PS_CASE(")?.strip_suffix(')').unwrap();
        let parts: Vec<_> = line.split(", ").collect();
        let status = match parts[2] {
            "PS_OK" => PS_OK,
            "PS_ERR_INVALID_ARGUMENT" => PS_ERR_INVALID_ARGUMENT,
            "PS_ERR_DECODE" => PS_ERR_DECODE,
            other => panic!("unknown status {other}"),
        };
        Some((parts[0], parts[1], status))
    });
    cases.collect()
}

#[test]
fn every_case_gives_its_status_and_every_error_a_message() {
    let fixture = Fixture::new();
    let cases = cases();
    assert!(cases.len() >= 80, "{} cases", cases.len());
    let mut wrong = Vec::new();
    for (function, name, expected) in cases {
        let status = fixture.run(function, name);
        if status != expected {
            let message = fixture.last_error(fixture.ctx);
            wrong.push(format!(
                "{function}: {name}: {status} and not {expected}: {message}"
            ));
        }
        let has_context = function != "context_create"
            && !matches!(name, "null_context" | "wrong_kind" | "wrong_kind_context");
        let ctx = unless(!has_context, fixture.ctx.cast_const());
        if status != PS_OK && fixture.last_error(ctx).is_empty() {
            wrong.push(format!("{function}: {name}: no message"));
        }
    }
    assert!(wrong.is_empty(), "{}", wrong.join("\n"));
    // No case may have harmed the handles that it got for another kind.
    assert_eq!(fixture.blur("valid"), PS_OK);
    assert_eq!(fixture.render("valid", false), PS_OK);
}

#[test]
fn last_error_keeps_to_its_capacity() {
    let fixture = Fixture::new();
    assert_eq!(fixture.blur("null_image"), PS_ERR_INVALID_ARGUMENT);
    let message = fixture.last_error(fixture.ctx);
    let at = |capacity: usize| {
        let mut buffer = vec![b'x'; 512];
        // SAFETY: the context is live and the buffer is larger than the capacity.
        let length =
            unsafe { (fixture.api.last_error)(fixture.ctx, buffer.as_mut_ptr().cast(), capacity) };
        assert_eq!(length, message.len());
        assert!(buffer[capacity..].iter().all(|&byte| byte == b'x'));
        buffer.truncate(capacity);
        buffer
    };
    assert_eq!(at(0), b"");
    assert_eq!(at(1), b"\0");
    assert_eq!(at(message.len() + 1), format!("{message}\0").as_bytes());
    let cut = at(message.len());
    assert_eq!(cut.last(), Some(&0));
}

#[test]
fn only_the_versions_that_exist_are_given() {
    for major in 0..=2 {
        for minor in 0..=2 {
            let mut api: *const PsApi = ptr::null();
            // SAFETY: `api` is a local.
            let status = unsafe { ps_get_api(major, minor, &mut api) };
            let is_offered = (major, minor) == (1, 0);
            let expected = if is_offered {
                PS_OK
            } else {
                PS_ERR_ABI_MISMATCH
            };
            assert_eq!(status, expected, "{major}.{minor}");
            assert_eq!(!api.is_null(), is_offered, "{major}.{minor}");
        }
    }
}

#[test]
fn the_cases_pass_from_c() {
    // Keeps the exported function in the binary, which only the C code calls.
    assert!(!std::hint::black_box(ps_get_api as *const ()).is_null());
    let bytes = list_bytes();
    // SAFETY: the function reads the bytes that are stated and keeps none of them.
    let failures = unsafe { ps_conformance_run(bytes.as_ptr(), bytes.len()) };
    assert_eq!(failures, 0, "run with --nocapture for the TAP output");
}
