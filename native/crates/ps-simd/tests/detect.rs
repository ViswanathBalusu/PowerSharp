//! The detection of the CPU and the choice of the kernels (T26.11.01).

use ps_simd::detect;
#[cfg(not(miri))]
use ps_simd::detect::{AVX2, AVX512, NEON, SIMD128, SSE2, SSE41};
use ps_simd::{Kernels, Level};

#[test]
#[cfg(miri)]
fn miri_has_only_the_scalar_kernels() {
    assert_eq!(detect::features(), 0);
    assert_eq!(Kernels::best().level, Level::Scalar);
}

#[test]
#[cfg(not(miri))]
fn the_bits_are_those_of_the_standard_detection() {
    let mut expected = 0;
    #[cfg(target_arch = "x86_64")]
    {
        let bits = [
            (SSE2, std::is_x86_feature_detected!("sse2")),
            (SSE41, std::is_x86_feature_detected!("sse4.1")),
            (AVX2, std::is_x86_feature_detected!("avx2")),
            (
                AVX512,
                std::is_x86_feature_detected!("avx512f")
                    && std::is_x86_feature_detected!("avx512bw")
                    && std::is_x86_feature_detected!("avx512vl"),
            ),
        ];
        for (bit, _) in bits.into_iter().filter(|&(_, is_there)| is_there) {
            expected |= bit;
        }
    }
    #[cfg(target_arch = "aarch64")]
    if std::arch::is_aarch64_feature_detected!("neon") {
        expected |= NEON;
    }
    if cfg!(target_feature = "simd128") {
        expected |= SIMD128;
    }

    assert_eq!(detect::features(), expected);
    assert_eq!(detect::features(), expected, "the second answer");
    assert_eq!(
        [SSE2, SSE41, AVX2, AVX512, NEON, SIMD128].map(u64::trailing_zeros),
        [0, 1, 2, 3, 16, 24]
    );
}

#[test]
fn the_highest_level_that_there_is_is_chosen() {
    let highest = Level::ALL
        .into_iter()
        .filter(|&level| Kernels::of(level).is_some())
        .max();
    assert_eq!(Some(Kernels::best().level), highest);
    if cfg!(all(target_arch = "aarch64", not(miri))) {
        assert_eq!(highest, Some(Level::Neon));
    }
}

#[test]
fn a_level_gives_its_own_kernels_or_none() {
    for level in Level::ALL {
        if let Some(kernels) = Kernels::of(level) {
            assert_eq!(kernels.level, level);
        }
    }
    let scalar = Kernels::of(Level::Scalar).map(|kernels| kernels.level);
    assert_eq!(scalar, Some(Level::Scalar), "always there");
    if !cfg!(target_arch = "aarch64") {
        assert!(Kernels::of(Level::Neon).is_none());
    }
    if !cfg!(target_arch = "x86_64") {
        assert!(Kernels::of(Level::Avx2).is_none());
    }
}
