//! What the CPU can do, asked once per process (FR-NAT-150, FR-NAT-033).

use std::sync::OnceLock;

/// SSE2, the baseline of x86-64.
pub const SSE2: u64 = 1 << 0;
/// SSE4.1.
pub const SSE41: u64 = 1 << 1;
/// AVX2.
pub const AVX2: u64 = 1 << 2;
/// AVX-512 with F, BW and VL.
pub const AVX512: u64 = 1 << 3;
/// NEON (Advanced SIMD), the baseline of `AArch64`.
pub const NEON: u64 = 1 << 16;
/// WebAssembly `simd128`, a property of the build.
pub const SIMD128: u64 = 1 << 24;

/// The instruction sets of the CPU as a sum of the bits of this module.
#[must_use]
pub fn features() -> u64 {
    static FEATURES: OnceLock<u64> = OnceLock::new();
    *FEATURES.get_or_init(detect)
}

/// Miri runs the scalar kernels (T26.14.05): it interprets only some of the instructions of the others.
#[cfg(miri)]
const fn detect() -> u64 {
    0
}

#[cfg(all(target_arch = "x86_64", not(miri)))]
fn detect() -> u64 {
    let bit = |bit: u64, is_there: bool| if is_there { bit } else { 0 };
    bit(SSE2, std::is_x86_feature_detected!("sse2"))
        | bit(SSE41, std::is_x86_feature_detected!("sse4.1"))
        | bit(AVX2, std::is_x86_feature_detected!("avx2"))
        | bit(
            AVX512,
            std::is_x86_feature_detected!("avx512f")
                && std::is_x86_feature_detected!("avx512bw")
                && std::is_x86_feature_detected!("avx512vl"),
        )
}

#[cfg(all(target_arch = "aarch64", not(miri)))]
fn detect() -> u64 {
    if std::arch::is_aarch64_feature_detected!("neon") {
        NEON
    } else {
        0
    }
}

#[cfg(not(any(target_arch = "x86_64", target_arch = "aarch64", miri)))]
const fn detect() -> u64 {
    if cfg!(target_feature = "simd128") {
        SIMD128
    } else {
        0
    }
}
