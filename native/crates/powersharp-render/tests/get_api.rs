//! Negotiation matrix of `ps_get_api` and the shape of the function table (T26.01.02, FR-NAT-020, FR-NAT-021, FR-NAT-033).

use core::ffi::{CStr, c_char};
use core::mem::size_of;
use core::ptr;

use powersharp_render::abi_types::{
    PS_ERR_ABI_MISMATCH, PS_ERR_INVALID_ARGUMENT, PS_ERR_UNSUPPORTED, PS_OK, PsApi, PsStatus,
};
use powersharp_render::ps_get_api;
use powersharp_render::version::{ABI_MAJOR, ABI_MINOR};

/// An address that is never a valid table: the value `out` must still hold after a refused call.
const SENTINEL: usize = 0x1000;

fn sentinel() -> *const PsApi {
    ptr::without_provenance(SENTINEL)
}

/// Calls `ps_get_api` with a sentinel in `out` and returns the status and what `out` holds afterwards.
fn negotiate(major: u16, min_minor: u16) -> (PsStatus, *const PsApi) {
    let mut out = sentinel();
    // SAFETY: `out` is a valid, aligned local pointer that lives for the call.
    let status = unsafe { ps_get_api(major, min_minor, &mut out) };
    (status, out)
}

fn table() -> &'static PsApi {
    let (status, out) = negotiate(1, 0);
    assert_eq!(status, PS_OK);
    // SAFETY: a successful `ps_get_api` returns a pointer to the immutable `'static` table.
    unsafe { &*out }
}

#[test]
fn major_1_minor_0_succeeds_and_writes_out() {
    let (status, out) = negotiate(1, 0);

    assert_eq!(status, PS_OK);
    assert!(!out.is_null());
    assert_ne!(out, sentinel());
}

#[test]
fn matching_request_returns_the_same_static_table_every_time() {
    let (_, first) = negotiate(ABI_MAJOR, ABI_MINOR);
    let (_, second) = negotiate(ABI_MAJOR, 0);

    assert_eq!(first, second);
}

#[test]
fn other_majors_fail_with_abi_mismatch_and_leave_out_unchanged() {
    for (major, min_minor) in [(0, 0), (2, 0), (u16::MAX, 0), (0, 1), (2, 1)] {
        let (status, out) = negotiate(major, min_minor);

        assert_eq!(
            status, PS_ERR_ABI_MISMATCH,
            "major {major}, min_minor {min_minor}"
        );
        assert_eq!(
            out,
            sentinel(),
            "out was written for major {major}, min_minor {min_minor}"
        );
    }
}

#[test]
fn a_minimum_minor_above_the_library_minor_fails_and_leaves_out_unchanged() {
    for min_minor in [ABI_MINOR + 1, 2, u16::MAX] {
        let (status, out) = negotiate(ABI_MAJOR, min_minor);

        assert_eq!(status, PS_ERR_ABI_MISMATCH, "min_minor {min_minor}");
        assert_eq!(out, sentinel(), "out was written for min_minor {min_minor}");
    }
}

#[test]
fn null_out_is_an_invalid_argument() {
    // SAFETY: a null `out` is the case under test; `ps_get_api` must reject it without dereferencing.
    let status = unsafe { ps_get_api(1, 0, ptr::null_mut()) };

    assert_eq!(status, PS_ERR_INVALID_ARGUMENT);
}

#[test]
fn null_out_with_a_mismatching_version_is_rejected_without_a_crash() {
    // SAFETY: as above; the version is wrong on purpose.
    let status = unsafe { ps_get_api(2, 0, ptr::null_mut()) };

    assert_ne!(status, PS_OK);
}

#[test]
fn table_header_matches_the_header_file_constants() {
    let api = table();

    assert_eq!(api.size as usize, size_of::<PsApi>());
    assert_eq!(api.abi_major, 1);
    assert_eq!(api.abi_minor, 0);
    assert_eq!(api.display_list_major, 1);
    assert_eq!(api.display_list_max_minor, 0);
}

#[test]
fn every_table_entry_is_non_null() {
    let api = table();
    let entries: [(&str, usize); 16] = [
        ("version", api.version as usize),
        ("cpu_features", api.cpu_features as usize),
        ("context_create", api.context_create as usize),
        ("context_destroy", api.context_destroy as usize),
        ("display_list_load", api.display_list_load as usize),
        ("display_list_release", api.display_list_release as usize),
        ("render_page", api.render_page as usize),
        ("render_island", api.render_island as usize),
        ("resample", api.resample as usize),
        ("blur", api.blur as usize),
        ("last_error", api.last_error as usize),
        ("path_sink_move_to", api.path_sink_move_to as usize),
        ("path_sink_line_to", api.path_sink_line_to as usize),
        ("path_sink_quad_to", api.path_sink_quad_to as usize),
        ("path_sink_cubic_to", api.path_sink_cubic_to as usize),
        ("path_sink_close", api.path_sink_close as usize),
    ];

    for (name, address) in entries {
        assert_ne!(address, 0, "{name} is null");
    }
}

#[test]
fn version_is_a_static_nul_terminated_string_of_crate_version_and_abi() {
    let api = table();

    let first: *const c_char = (api.version)();
    let second: *const c_char = (api.version)();
    // SAFETY: `version` returns a pointer to a static, NUL-terminated string.
    let text = unsafe { CStr::from_ptr(first) }.to_str().unwrap();

    assert_eq!(text, format!("{}+abi.1.0", env!("CARGO_PKG_VERSION")));
    assert_eq!(
        first, second,
        "the string is static, so the pointer is stable"
    );
}

#[test]
fn null_render_arguments_are_invalid_and_the_other_entries_are_unsupported_until_implemented() {
    let api = table();

    // SAFETY: null is the argument under test; the render entries refuse a null handle before reading anything else, and the
    // other two do not read their arguments yet.
    let statuses = unsafe {
        [
            (api.render_page)(
                ptr::null_mut(),
                ptr::null(),
                ptr::null(),
                ptr::null(),
                ptr::null_mut(),
                ptr::null_mut(),
            ),
            (api.render_island)(
                ptr::null_mut(),
                ptr::null(),
                ptr::null(),
                ptr::null(),
                ptr::null_mut(),
                ptr::null_mut(),
            ),
            (api.resample)(ptr::null_mut(), ptr::null(), ptr::null_mut(), 0),
            (api.blur)(ptr::null_mut(), ptr::null_mut(), 1.0, 1.0),
        ]
    };

    assert_eq!(
        statuses,
        [
            PS_ERR_INVALID_ARGUMENT,
            PS_ERR_INVALID_ARGUMENT,
            PS_ERR_UNSUPPORTED,
            PS_ERR_UNSUPPORTED
        ]
    );
}

#[test]
fn destroy_release_and_path_sink_entries_accept_null() {
    let api = table();

    // SAFETY: destroy and release accept null by contract (FR-NAT-024); the path-sink entries ignore the sink for now.
    unsafe {
        (api.context_destroy)(ptr::null_mut());
        (api.display_list_release)(ptr::null_mut());
        (api.path_sink_move_to)(ptr::null_mut(), 0.0, 0.0);
        (api.path_sink_line_to)(ptr::null_mut(), 1.0, 1.0);
        (api.path_sink_quad_to)(ptr::null_mut(), 0.0, 0.0, 1.0, 1.0);
        (api.path_sink_cubic_to)(ptr::null_mut(), 0.0, 0.0, 1.0, 1.0, 2.0, 2.0);
        (api.path_sink_close)(ptr::null_mut());
    }
}

#[test]
fn last_error_with_a_null_context_reports_the_fixed_text_and_a_null_buffer_only_its_length() {
    let api = table();
    let mut buffer = [0x7f as c_char; 16];

    // SAFETY: `buffer` has 16 writable bytes and the capacity says so; a null context is accepted.
    let length = unsafe { (api.last_error)(ptr::null(), buffer.as_mut_ptr(), buffer.len()) };
    // SAFETY: a null buffer with capacity 0 must write nothing.
    let none = unsafe { (api.last_error)(ptr::null(), ptr::null_mut(), 0) };

    assert_eq!(length, "no context".len());
    // SAFETY: the library wrote a NUL-terminated string into `buffer`.
    let text = unsafe { CStr::from_ptr(buffer.as_ptr()) };
    assert_eq!(text.to_str(), Ok("no context"));
    assert_eq!(none, "no context".len());
}

#[test]
fn cpu_features_reports_the_baseline_bits_of_the_target() {
    let bits = (table().cpu_features)();

    #[cfg(target_arch = "x86_64")]
    assert_ne!(
        bits & powersharp_render::abi_types::PS_CPU_SSE2,
        0,
        "SSE2 is part of the x86-64 baseline"
    );
    #[cfg(target_arch = "aarch64")]
    assert_ne!(
        bits & powersharp_render::abi_types::PS_CPU_NEON,
        0,
        "NEON is part of the AArch64 baseline"
    );
    let _ = bits;
}
