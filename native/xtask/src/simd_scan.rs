//! Rejects the instructions that would make a SIMD path differ from the scalar one: fused multiply-add and the approximate
//! reciprocals (spec 26 FR-NAT-151, T26.11.04).

use std::path::Path;

use crate::source;

/// Parts of the names of intrinsics that round once where the scalar path rounds twice, or that only approximate. The NEON
/// ones are families: `vfma` covers `vfmaq_f32`, `vfmaq_laneq_f32` and the like.
const BANNED: [&str; 11] = [
    "vfma", "vfms", "vrecpe", "vrsqrte", "fmadd", "fmsub", "fnmadd", "fnmsub", "_rcp", "_rsqrt",
    "mul_add",
];

/// The banned names in a source with their 1-based lines. Comments and strings do not count.
#[must_use]
pub fn banned_names(text: &str) -> Vec<(usize, String)> {
    let mut found = Vec::new();
    for (index, line) in source::code_only(text).lines().enumerate() {
        let words = line.split(|letter: char| !letter.is_ascii_alphanumeric() && letter != '_');
        for word in words {
            if BANNED.iter().any(|banned| word.contains(banned)) {
                found.push((index + 1, word.to_owned()));
            }
        }
    }
    found
}

/// One message per banned name in the sources of `ps-simd`.
///
/// # Errors
///
/// Returns a message when a file cannot be read.
pub fn scan(root: &Path) -> Result<Vec<String>, String> {
    let mut problems = Vec::new();
    for path in source::core_sources(root)? {
        let shown = source::shown(&path, root);
        if !shown.starts_with("crates/ps-simd/") {
            continue;
        }
        for (line, name) in banned_names(&source::read(&path)?) {
            problems.push(format!(
                "{shown}:{line}: `{name}` does not give the bits of the scalar path (FR-NAT-151)"
            ));
        }
    }
    Ok(problems)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn fused_and_approximate_instructions_are_found() {
        let text = "\
// vfmaq_f32 in a comment
let a = vfmaq_f32(x, y, z);
let b = _mm256_fmadd_ps(x, y, z); let c = _mm_rcp_ps(x);
let d = \"vrecpeq_f32\";
let e = vrecpeq_f32(x) + core::arch::aarch64::vrsqrteq_f32(y);
let f = _mm256_fnmsub_ps(x, y, z);
let g = x.mul_add(y, z);
let h = _mm512_rsqrt14_ps(x);
";
        let names = banned_names(text);
        let expected = [
            (2, "vfmaq_f32"),
            (3, "_mm256_fmadd_ps"),
            (3, "_mm_rcp_ps"),
            (5, "vrecpeq_f32"),
            (5, "vrsqrteq_f32"),
            (6, "_mm256_fnmsub_ps"),
            (7, "mul_add"),
            (8, "_mm512_rsqrt14_ps"),
        ]
        .map(|(line, name)| (line, name.to_owned()));
        assert_eq!(names, expected);
    }

    #[test]
    fn separate_multiplications_and_additions_pass() {
        let text = "let a = vaddq_f32(vmulq_f32(x, y), z);\nlet b = vmlal_u8(sum, x, y);\n";
        assert!(banned_names(text).is_empty());
    }

    #[test]
    fn the_committed_kernels_pass() {
        assert_eq!(
            scan(&crate::tool::native_root()).unwrap(),
            Vec::<String>::new()
        );
    }
}
