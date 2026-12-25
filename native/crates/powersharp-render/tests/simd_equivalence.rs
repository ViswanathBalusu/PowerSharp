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
    PS_ERR_UNSUPPORTED, PS_OK, PsContextOptions,
};

/// The values of `simd_override` above the scalar path, each with the feature that it needs.
const LEVELS: [(u32, u64); 4] = [
    (2, PS_CPU_SSE41),
    (3, PS_CPU_AVX2),
    (4, PS_CPU_AVX512),
    (5, PS_CPU_NEON),
];

fn forced(simd_override: u32) -> PsContextOptions {
    PsContextOptions {
        simd_override,
        ..options(1)
    }
}

#[test]
fn a_level_without_kernels_or_cpu_is_refused() {
    let features = (table().cpu_features)();
    for (level, bit) in LEVELS {
        let refused = Context::try_new(&forced(level)).err();
        if features & bit == 0 {
            assert_eq!(refused, Some(PS_ERR_UNSUPPORTED), "level {level}");
        }
        assert!(matches!(refused, None | Some(PS_ERR_UNSUPPORTED)));
    }
    assert!(Context::try_new(&forced(0)).is_ok());
    assert!(Context::try_new(&forced(1)).is_ok());
    let unknown = Context::try_new(&forced(6)).err();
    assert_eq!(unknown, Some(PS_ERR_INVALID_ARGUMENT));
}

#[test]
#[cfg(target_arch = "aarch64")]
fn the_neon_path_exists() {
    assert!(Context::try_new(&forced(5)).is_ok());
}

#[test]
fn golden_pages_and_islands_are_the_same_for_every_level() {
    // The choice of the library, and each level that it accepts.
    let levels: Vec<(u32, Context)> = [0, 2, 3, 4, 5]
        .into_iter()
        .filter_map(|level| Some((level, Context::try_new(&forced(level)).ok()?)))
        .collect();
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
            let layers = std::iter::once(-1).chain(page.layers());
            let draw = |context: &Context| {
                let list = context.load(&page.bytes);
                let mut images = vec![context.page(&list, size, scale)];
                for layer in layers.clone() {
                    images.push(context.island(&list, size, scale, (layer, 0)));
                }
                images
            };
            let expected = draw(&scalar);
            assert!(expected.iter().all(|(status, _)| *status == PS_OK));
            for (level, context) in &levels {
                let images = draw(context);
                for (index, (image, expected)) in images.iter().zip(&expected).enumerate() {
                    let difference = image.1.iter().zip(&expected.1).position(|(a, b)| a != b);
                    let name = &page.name;
                    assert_eq!(
                        (image.0, difference),
                        (PS_OK, None),
                        "{name}, image {index}, level {level}"
                    );
                }
            }
        }
    }
}
