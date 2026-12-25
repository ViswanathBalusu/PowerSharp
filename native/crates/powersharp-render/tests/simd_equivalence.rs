//! Every SIMD path gives the bytes of the scalar one (T26.11.05, FR-NAT-151, FR-NAT-152, TR-NAT-010): the golden display lists
//! of `tests/fixtures/psdl` and the islands of their layers, drawn through the C ABI with each path forced.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(
    clippy::unwrap_used,
    clippy::indexing_slicing,
    reason = "a helper of a test fails the test"
)]

mod golden;

use golden::{Context, golden, options, table};
use powersharp_render::abi_types::{
    PS_CPU_AVX2, PS_CPU_AVX512, PS_CPU_NEON, PS_CPU_SSE41, PS_ERR_INVALID_ARGUMENT,
    PS_ERR_UNSUPPORTED, PS_OK, PsContextOptions, PsStatus,
};

/// The values of `simd_override` above the scalar path, each with the feature that it needs.
const SSE41: (u32, u64) = (2, PS_CPU_SSE41);
const AVX2: (u32, u64) = (3, PS_CPU_AVX2);
const AVX512: (u32, u64) = (4, PS_CPU_AVX512);
const NEON: (u32, u64) = (5, PS_CPU_NEON);

fn forced(simd_override: u32) -> PsContextOptions {
    PsContextOptions {
        simd_override,
        ..options(1)
    }
}

fn refusal(simd_override: u32) -> Option<PsStatus> {
    Context::try_new(&forced(simd_override)).err()
}

fn has(bit: u64) -> bool {
    (table().cpu_features)() & bit != 0
}

#[test]
fn a_level_is_there_when_the_cpu_has_it_and_refused_when_not() {
    for (level, bit) in [SSE41, AVX2, NEON] {
        let expected = if has(bit) {
            None
        } else {
            Some(PS_ERR_UNSUPPORTED)
        };
        assert_eq!(refusal(level), expected, "level {level}");
    }
    // No CPU has these kernels yet (T26.11.06).
    assert_eq!(refusal(AVX512.0), Some(PS_ERR_UNSUPPORTED));
    assert_eq!(refusal(0), None);
    assert_eq!(refusal(1), None);
    assert_eq!(refusal(6), Some(PS_ERR_INVALID_ARGUMENT));
    assert_eq!(refusal(u32::MAX), Some(PS_ERR_INVALID_ARGUMENT));
}

/// Draws every golden page and its islands with a level and with the scalar path. A CPU without the level has no kernels for it,
/// which the output of the test says.
fn draws_as_the_scalar_path((level, bit): (u32, u64)) {
    if !has(bit) {
        println!("Not run: this CPU has no level {level}.");
        return;
    }
    let context = Context::new(&forced(level));
    let scalar = Context::new(&forced(1));
    // Miri takes a thousand times as long: some of the pages, and small.
    let (step, sides) = if cfg!(miri) {
        (12, [33.0, 17.0])
    } else {
        (1, [333.0, 61.0])
    };
    for page in golden().into_iter().step_by(step) {
        // A size at which rows are no multiple of a vector, and one below the resolution of the page.
        for side in sides {
            let scale = side / page.list.page.width.max(page.list.page.height);
            let size = page.size(scale);
            let draw = |context: &Context| {
                let list = context.load(&page.bytes);
                let mut images = vec![context.page(&list, size, scale)];
                for layer in std::iter::once(-1).chain(page.layers()) {
                    images.push(context.island(&list, size, scale, (layer, 0)));
                }
                images
            };
            let (expected, images) = (draw(&scalar), draw(&context));
            for (index, (image, expected)) in images.iter().zip(&expected).enumerate() {
                let difference = image.1.iter().zip(&expected.1).position(|(a, b)| a != b);
                let name = &page.name;
                assert_eq!(
                    (expected.0, image.0, difference),
                    (PS_OK, PS_OK, None),
                    "{name}, image {index}, level {level}"
                );
            }
        }
    }
}

/// The path that the core chooses by itself.
#[test]
fn golden_pages_and_islands_are_the_same_without_an_override() {
    draws_as_the_scalar_path((0, u64::MAX));
}

#[test]
#[cfg(target_arch = "x86_64")]
fn golden_pages_and_islands_are_the_same_with_sse41() {
    draws_as_the_scalar_path(SSE41);
}

#[test]
#[cfg(target_arch = "x86_64")]
fn golden_pages_and_islands_are_the_same_with_avx2() {
    draws_as_the_scalar_path(AVX2);
}

#[test]
#[cfg(target_arch = "aarch64")]
fn golden_pages_and_islands_are_the_same_with_neon() {
    draws_as_the_scalar_path(NEON);
}
