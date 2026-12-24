//! ABI and library versions (spec 26 section 3.2, FR-NAT-020).

use core::ffi::c_char;

/// ABI major version; mirrors `PS_ABI_MAJOR` in `native/include/powersharp_render.h`.
///
/// The test-only feature `test-abi-major-2` makes a library that the binding has to refuse (T26.17.04).
pub const ABI_MAJOR: u16 = if cfg!(feature = "test-abi-major-2") {
    2
} else {
    1
};

/// ABI minor version; mirrors `PS_ABI_MINOR` in `native/include/powersharp_render.h`.
pub const ABI_MINOR: u16 = 0;

/// Display-list major version this library reads (03 section 8).
pub const DISPLAY_LIST_MAJOR: u16 = ps_dl::MAJOR;

/// Highest display-list minor version of [`DISPLAY_LIST_MAJOR`] that is fully supported (FR-NAT-075).
pub const DISPLAY_LIST_MAX_MINOR: u16 = ps_dl::KNOWN_MINOR;

/// `"<crate version>+abi.<major>.<minor>"` followed by one NUL byte. `concat!` accepts literals only, so the ABI part is
/// spelled out here and `tests::version_text_names_the_abi_constants` keeps it in step with [`ABI_MAJOR`] and [`ABI_MINOR`].
#[cfg(not(feature = "test-abi-major-2"))]
const VERSION_WITH_NUL: &str = concat!(env!("CARGO_PKG_VERSION"), "+abi.1.0", "\0");
#[cfg(feature = "test-abi-major-2")]
const VERSION_WITH_NUL: &str = concat!(env!("CARGO_PKG_VERSION"), "+abi.2.0", "\0");

/// The version text without the terminating NUL.
pub fn version_text() -> &'static str {
    VERSION_WITH_NUL
        .strip_suffix('\0')
        .unwrap_or(VERSION_WITH_NUL)
}

/// Pointer to the static, NUL-terminated UTF-8 version string; valid for the life of the process.
pub fn version_ptr() -> *const c_char {
    VERSION_WITH_NUL.as_ptr().cast()
}

#[cfg(test)]
mod tests {
    use super::*;
    use core::ffi::CStr;

    #[test]
    fn version_text_names_the_abi_constants() {
        let expected = format!("{}+abi.{ABI_MAJOR}.{ABI_MINOR}", env!("CARGO_PKG_VERSION"));
        assert_eq!(version_text(), expected);
    }

    #[test]
    fn version_pointer_is_a_nul_terminated_utf8_string() {
        // SAFETY: `version_ptr` returns a pointer into a `'static` string that ends with exactly one NUL byte.
        let text = unsafe { CStr::from_ptr(version_ptr()) };
        assert_eq!(text.to_str(), Ok(version_text()));
        assert_eq!(text.to_bytes_with_nul().len(), version_text().len() + 1);
    }
}
