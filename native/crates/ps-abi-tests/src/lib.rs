//! C ABI conformance tests: Rust tests plus a C harness (spec 26 section 3.1, TR-NAT-001, TR-NAT-002).
//!
//! This crate is test-only and is never shipped. It links the `rlib` target of `powersharp-render` (added by T26.01.02), so
//! that the Rust tests call the same code that `ps_get_api` exposes. The tests live in `tests/`:
//!
//! - `layout.rs` checks the Rust definitions of the ABI structs against the layout baselines in `baseline/` and the
//!   constants of `native/include/powersharp_render.h` against the Rust constants (TR-NAT-002);
//! - `evolution.rs` checks that the current layouts only add to those of the released ABI versions in `baseline/released/`;
//! - `c_harness.rs`, `conformance.rs` and `decode_files.rs` run the C programs of `native/tests/c-harness`, which `build.rs`
//!   compiles with the platform C compiler (TR-NAT-001; see `build.rs` and `native/DEPENDENCIES.md`): the calls of a host,
//!   every function with every argument that it has to refuse, and the malformed display lists.
//!
//! This library holds the parsers those tests share: the baseline file format ([`parse_baseline`]) and the `#define` lines
//! of the header ([`parse_header_constants`]). Both are plain text parsers over `&str`; the tests embed the files with
//! `include_str!`, so nothing here touches the file system.

// Edge of the crate graph; the tests in `tests/` use the crate directly.
use powersharp_render as _;

use std::collections::BTreeMap;

/// The header that the layout and constant tests parse.
pub const HEADER: &str = include_str!("../../../include/powersharp_render.h");

/// The layout baseline for targets with 64-bit pointers.
pub const BASELINE_PTR64: &str = include_str!("../baseline/layout-ptr64.txt");

/// The layout baseline for targets with 32-bit pointers.
pub const BASELINE_PTR32: &str = include_str!("../baseline/layout-ptr32.txt");

/// One line of a layout baseline: a field (`PsApi.version 16 8 8`) or a whole struct (`PsApi 0 144 8`, no dot in the name).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Layout {
    /// Byte offset from the start of the struct; always 0 for a whole struct.
    pub offset: usize,
    /// Size in bytes.
    pub size: usize,
    /// Alignment in bytes.
    pub align: usize,
}

/// Parses a layout baseline: one `name offset size align` line per field or struct, blank lines and `#` comments ignored.
///
/// # Errors
///
/// Returns a message naming the line when a line does not have four columns, a number does not parse, or a name repeats.
pub fn parse_baseline(text: &str) -> Result<BTreeMap<String, Layout>, String> {
    let mut entries = BTreeMap::new();
    for (index, line) in text.lines().enumerate() {
        let line = line.trim();
        if line.is_empty() || line.starts_with('#') {
            continue;
        }
        let number = index + 1;
        let columns: Vec<&str> = line.split_whitespace().collect();
        let &[name, offset, size, align] = columns.as_slice() else {
            return Err(format!(
                "baseline line {number}: expected `name offset size align`, found `{line}`"
            ));
        };
        let parse = |column: &str| {
            column.parse::<usize>().map_err(|error| {
                format!("baseline line {number}: `{column}` is not a number ({error})")
            })
        };
        let layout = Layout {
            offset: parse(offset)?,
            size: parse(size)?,
            align: parse(align)?,
        };
        if entries.insert(name.to_owned(), layout).is_some() {
            return Err(format!("baseline line {number}: `{name}` is listed twice"));
        }
    }
    Ok(entries)
}

/// Evaluates the value of one `#define` of the header: an integer literal with an optional `u` suffix, a parenthesized
/// negative number such as `(-1)`, or a shift such as `(1u << 3)` or `(UINT64_C(1) << 16)`.
fn evaluate(value: &str) -> Option<i128> {
    let value = value.trim();
    if let Some(inner) = value
        .strip_prefix('(')
        .and_then(|rest| rest.strip_suffix(')'))
    {
        if let Some((left, right)) = inner.split_once("<<") {
            let base = evaluate(left)?;
            let shift = u32::try_from(evaluate(right)?).ok()?;
            return base.checked_shl(shift);
        }
        return evaluate(inner);
    }
    if let Some(inner) = value
        .strip_prefix("UINT64_C(")
        .and_then(|rest| rest.strip_suffix(')'))
    {
        return evaluate(inner);
    }
    let (negative, digits) = match value.strip_prefix('-') {
        Some(rest) => (true, rest),
        None => (false, value),
    };
    let digits = digits.strip_suffix(['u', 'U']).unwrap_or(digits);
    let number: i128 = digits.parse().ok()?;
    Some(if negative { -number } else { number })
}

/// The object-like `#define NAME VALUE` lines of the header whose value [`evaluate`] understands, by name.
///
/// A trailing `/* comment */` after the value is ignored. Macros that are not numbers (`PS_EXPORT`, the include guard)
/// are skipped.
#[must_use]
pub fn parse_header_constants(header: &str) -> BTreeMap<String, i128> {
    let mut constants = BTreeMap::new();
    for line in header.lines() {
        let Some(rest) = line.trim_start().strip_prefix("#define ") else {
            continue;
        };
        let rest = rest.split("/*").next().unwrap_or(rest);
        let mut parts = rest.trim().splitn(2, char::is_whitespace);
        let (Some(name), Some(value)) = (parts.next(), parts.next()) else {
            continue;
        };
        if let Some(number) = evaluate(value) {
            constants.insert(name.to_owned(), number);
        }
    }
    constants
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn baseline_parser_reads_fields_structs_and_skips_comments() {
        let parsed = parse_baseline("# note\n\nPsApi 0 144 8\nPsApi.size 0 4 4\n").unwrap();

        assert_eq!(parsed.len(), 2);
        assert_eq!(
            parsed["PsApi"],
            Layout {
                offset: 0,
                size: 144,
                align: 8
            }
        );
        assert_eq!(parsed["PsApi.size"].size, 4);
    }

    #[test]
    fn baseline_parser_rejects_bad_lines() {
        assert!(parse_baseline("PsApi.size 0 4").is_err());
        assert!(parse_baseline("PsApi.size 0 4 four").is_err());
        assert!(parse_baseline("A.b 0 4 4\nA.b 0 4 4").is_err());
    }

    #[test]
    fn both_shipped_baselines_parse() {
        assert!(!parse_baseline(BASELINE_PTR64).unwrap().is_empty());
        assert!(!parse_baseline(BASELINE_PTR32).unwrap().is_empty());
    }

    #[test]
    fn evaluate_understands_every_form_the_header_uses() {
        assert_eq!(evaluate("1"), Some(1));
        assert_eq!(evaluate("1u"), Some(1));
        assert_eq!(evaluate("(-10)"), Some(-10));
        assert_eq!(evaluate("(1u << 2)"), Some(4));
        assert_eq!(evaluate("(UINT64_C(1) << 24)"), Some(1 << 24));
        assert_eq!(evaluate("__declspec(dllimport)"), None);
    }

    #[test]
    fn header_constants_include_versions_status_codes_and_flags() {
        let constants = parse_header_constants(HEADER);

        assert_eq!(constants["PS_ABI_MAJOR"], 1);
        assert_eq!(constants["PS_ERR_INTERNAL"], -10);
        assert_eq!(constants["PS_CPU_NEON"], 1 << 16);
        assert!(!constants.contains_key("PS_EXPORT"));
    }
}
