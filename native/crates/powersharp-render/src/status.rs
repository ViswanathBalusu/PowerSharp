//! Status codes of the C ABI (spec 26 section 6.2, FR-NAT-023).
//!
//! Every ABI function that can fail returns a [`PsStatus`]: [`PS_OK`] is 0 and every error is negative. The names and
//! values are part of the ABI and mirror `native/include/powersharp_render.h`; changing one is a major-version change
//! (FR-NAT-022). The column "binding behaviour" of spec 26 section 6.2 says what the .NET binding does with each code.

/// Result of an ABI function: [`PS_OK`] is 0 and every error is negative.
pub type PsStatus = i32;

/// Success.
pub const PS_OK: PsStatus = 0;
/// A pointer or struct argument was null or invalid. A bug in the caller: the binding falls back to the managed backend
/// and reports PS2604.
pub const PS_ERR_INVALID_ARGUMENT: PsStatus = -1;
/// The requested ABI major or minor is not provided by this library. The binding disables the native core (PS2602).
pub const PS_ERR_ABI_MISMATCH: PsStatus = -2;
/// The display-list bytes are malformed. Managed fallback, PS2604.
pub const PS_ERR_DECODE: PsStatus = -3;
/// The display list has a major version this library does not read. The binding disables the native core (PS2602).
pub const PS_ERR_UNSUPPORTED_VERSION: PsStatus = -4;
/// A size computation overflowed or a configured limit was exceeded. The binding throws
/// `ResourceLimitExceededException` with the limit name.
pub const PS_ERR_LIMIT: PsStatus = -5;
/// An allocation failed. Managed fallback, PS2604.
pub const PS_ERR_OUT_OF_MEMORY: PsStatus = -6;
/// The cancel flag was set. The binding throws `OperationCanceledException`.
pub const PS_ERR_CANCELLED: PsStatus = -7;
/// A callback reported a failure. The binding rethrows the managed exception it captured.
pub const PS_ERR_CALLBACK: PsStatus = -8;
/// The command or feature is not implemented. Managed fallback for the page, PS2604 (information).
pub const PS_ERR_UNSUPPORTED: PsStatus = -9;
/// A bug in the library. Managed fallback, PS2604.
pub const PS_ERR_INTERNAL: PsStatus = -10;

/// The name of a status code as the header spells it, or `None` for a value that is not a status of ABI 1.0.
#[must_use]
pub const fn name(status: PsStatus) -> Option<&'static str> {
    Some(match status {
        PS_OK => "PS_OK",
        PS_ERR_INVALID_ARGUMENT => "PS_ERR_INVALID_ARGUMENT",
        PS_ERR_ABI_MISMATCH => "PS_ERR_ABI_MISMATCH",
        PS_ERR_DECODE => "PS_ERR_DECODE",
        PS_ERR_UNSUPPORTED_VERSION => "PS_ERR_UNSUPPORTED_VERSION",
        PS_ERR_LIMIT => "PS_ERR_LIMIT",
        PS_ERR_OUT_OF_MEMORY => "PS_ERR_OUT_OF_MEMORY",
        PS_ERR_CANCELLED => "PS_ERR_CANCELLED",
        PS_ERR_CALLBACK => "PS_ERR_CALLBACK",
        PS_ERR_UNSUPPORTED => "PS_ERR_UNSUPPORTED",
        PS_ERR_INTERNAL => "PS_ERR_INTERNAL",
        _ => return None,
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn values_follow_the_table_of_spec_26_section_6_2() {
        let table = [
            (PS_OK, 0),
            (PS_ERR_INVALID_ARGUMENT, -1),
            (PS_ERR_ABI_MISMATCH, -2),
            (PS_ERR_DECODE, -3),
            (PS_ERR_UNSUPPORTED_VERSION, -4),
            (PS_ERR_LIMIT, -5),
            (PS_ERR_OUT_OF_MEMORY, -6),
            (PS_ERR_CANCELLED, -7),
            (PS_ERR_CALLBACK, -8),
            (PS_ERR_UNSUPPORTED, -9),
            (PS_ERR_INTERNAL, -10),
        ];
        for (constant, value) in table {
            assert_eq!(constant, value);
        }
    }

    #[test]
    fn every_code_has_a_name_and_nothing_else_does() {
        for status in -10..=0 {
            assert!(name(status).is_some(), "status {status}");
        }
        assert_eq!(name(1), None);
        assert_eq!(name(-11), None);
        assert_eq!(name(PS_ERR_CANCELLED), Some("PS_ERR_CANCELLED"));
    }
}
