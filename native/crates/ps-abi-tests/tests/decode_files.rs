//! Loads every display-list file through the C ABI, from Rust and from C (T26.17.03, TR-NAT-003, SR-NAT-005).
//!
//! The golden files of `tests/fixtures/psdl` load; those of `native/tests/fixtures/psdl-malformed` give the status that
//! `expected.txt` names.

#![allow(
    clippy::disallowed_methods,
    clippy::disallowed_types,
    clippy::panic,
    clippy::unwrap_used,
    reason = "a test reads its files"
)]

use core::ffi::{CStr, c_char, c_int};
use core::ptr;
use std::ffi::CString;
use std::path::{Path, PathBuf};

use powersharp_render::abi_types::{
    PS_ERR_DECODE, PS_ERR_LIMIT, PS_ERR_UNSUPPORTED, PS_ERR_UNSUPPORTED_VERSION, PS_OK, PsApi,
    PsContextOptions, PsStatus,
};
use powersharp_render::ps_get_api;

const GOLDEN: &str = "../../../tests/fixtures/psdl";
const MALFORMED: &str = "../../tests/fixtures/psdl-malformed";

// SAFETY: `ps_decode_file` is defined in decode.c, which build.rs compiles into the archive; it takes a path that ends with 0
// and returns a status.
#[link(name = "ps_c_harness", kind = "static")]
unsafe extern "C" {
    fn ps_decode_file(path: *const c_char) -> c_int;
}

/// Every file with the status that it has to give.
fn files() -> Vec<(PathBuf, PsStatus)> {
    let root = Path::new(env!("CARGO_MANIFEST_DIR"));
    let lists = |folder: &str| {
        let mut files: Vec<_> = std::fs::read_dir(root.join(folder))
            .unwrap()
            .map(|entry| entry.unwrap().path())
            .filter(|path| {
                path.extension()
                    .is_some_and(|extension| extension == "psdl")
            })
            .collect();
        files.sort();
        files
    };
    let golden = lists(GOLDEN);
    assert!(golden.len() >= 70, "{} golden files", golden.len());

    let expected = std::fs::read_to_string(root.join(MALFORMED).join("expected.txt")).unwrap();
    let malformed: Vec<_> = expected
        .lines()
        .filter(|line| !line.starts_with('#') && !line.trim().is_empty())
        .map(|line| {
            let (name, status) = line.split_once(' ').unwrap();
            let status = match status.trim() {
                "PS_ERR_DECODE" => PS_ERR_DECODE,
                "PS_ERR_LIMIT" => PS_ERR_LIMIT,
                "PS_ERR_UNSUPPORTED" => PS_ERR_UNSUPPORTED,
                "PS_ERR_UNSUPPORTED_VERSION" => PS_ERR_UNSUPPORTED_VERSION,
                other => panic!("{name}: {other} is no status of a malformed file"),
            };
            (root.join(MALFORMED).join(name), status)
        })
        .collect();
    let mut listed: Vec<_> = malformed.iter().map(|(path, _)| path.clone()).collect();
    listed.sort();
    assert_eq!(listed, lists(MALFORMED), "expected.txt lists every file");

    let golden = golden.into_iter().map(|path| (path, PS_OK));
    golden.chain(malformed).collect()
}

/// The status of `display_list_load` with the default limits, and the message of a failure.
fn load(bytes: &[u8]) -> (PsStatus, String) {
    let mut api: *const PsApi = ptr::null();
    let (mut ctx, mut list) = (ptr::null_mut(), ptr::null_mut());
    let mut buffer = [0 as c_char; 512];
    // SAFETY: every pointer is to a live local or a live handle, and each handle is freed once.
    unsafe {
        assert_eq!(ps_get_api(1, 0, &mut api), PS_OK);
        let options = &PsContextOptions::DEFAULT;
        assert_eq!(((*api).context_create)(options, &mut ctx), PS_OK);
        let status = ((*api).display_list_load)(ctx, bytes.as_ptr(), bytes.len(), &mut list);
        assert_eq!(list.is_null(), status != PS_OK);
        ((*api).last_error)(ctx, buffer.as_mut_ptr(), buffer.len());
        ((*api).display_list_release)(list);
        ((*api).context_destroy)(ctx);
        let text = CStr::from_ptr(buffer.as_ptr()).to_str().unwrap().to_owned();
        (status, text)
    }
}

#[test]
fn every_file_gives_its_status_from_rust() {
    for (path, expected) in files() {
        let (status, message) = load(&std::fs::read(&path).unwrap());
        assert_eq!(status, expected, "{}: {message}", path.display());
        assert_eq!(message.is_empty(), status == PS_OK, "{}", path.display());
    }
}

#[test]
fn every_file_gives_its_status_from_c() {
    // Keeps the exported function in the binary, which only the C code calls.
    assert!(!std::hint::black_box(ps_get_api as *const ()).is_null());
    for (path, expected) in files() {
        let name = CString::new(path.to_str().unwrap()).unwrap();
        // SAFETY: the path ends with 0 and lives across the call.
        let status = unsafe { ps_decode_file(name.as_ptr()) };
        assert_eq!(status, expected, "{}", path.display());
    }
}
