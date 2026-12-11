//! PowerSharp native rendering core: placeholder crate (T02.07.01).
//!
//! The only export is [`psr_abi_version`]. Story S26.01 replaces this file with the C ABI
//! skeleton described in `docs/spec/26-native-core.md` section 3.2 and owns it from then on.

// Edges of the crate graph declared by T26.01.01; S26.01 and S26.02 replace these lines with real uses.
use ps_compose as _;
use ps_dl as _;

/// ABI major version; mirrors `PS_ABI_MAJOR` in `native/include/powersharp_render.h`.
pub const ABI_MAJOR: u16 = 1;

/// ABI minor version; mirrors `PS_ABI_MINOR` in `native/include/powersharp_render.h`.
pub const ABI_MINOR: u16 = 0;

/// Returns the ABI version as `(major << 16) | minor`.
///
/// This symbol is the stable bootstrap probe: a binding reads it before it asks for the function
/// table, so its name and signature never change across ABI versions.
#[unsafe(no_mangle)]
pub extern "C" fn psr_abi_version() -> u32 {
    ((ABI_MAJOR as u32) << 16) | (ABI_MINOR as u32)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn abi_version_packs_major_and_minor() {
        let version = psr_abi_version();
        assert_eq!(version >> 16, u32::from(ABI_MAJOR));
        assert_eq!(version & 0xFFFF, u32::from(ABI_MINOR));
        assert_eq!(version, 0x0001_0000);
    }
}
