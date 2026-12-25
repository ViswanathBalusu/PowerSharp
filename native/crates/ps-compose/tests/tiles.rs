//! Layers and effects that reach over several bands and tiles (T26.10.04, FR-NAT-068, RR-NAT-004): work that is cut up gives the
//! pixels of work in one piece, with any number of threads.
#![allow(
    clippy::unwrap_used,
    clippy::indexing_slicing,
    reason = "a helper of a test fails the test"
)]
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]

mod page;

use page::{Eager, draw_with};
use ps_compose::Scratch;
use ps_compose::pool::{Pool, Threads};
use ps_dl::{DecodeLimits, DisplayList};
use ps_geom::matrix::Matrix;
use ps_raster::simd::Kernels;
use ps_raster::{Alone, Crew, ImageRef};

fn golden(name: &str) -> DisplayList {
    let folder = concat!(env!("CARGO_MANIFEST_DIR"), "/../../../tests/fixtures/psdl/");
    let bytes = std::fs::read(format!("{folder}{name}.psdl")).unwrap();
    ps_dl::decode(&bytes, &DecodeLimits::default()).unwrap()
}

#[test]
fn large_layers_with_effects_are_the_same_on_one_three_and_eight_threads() {
    // More than two tiles of 256 pixels each way, and radii that reach over a boundary of bands from most rows.
    // Miri takes a thousand times as long, so it draws small ones.
    const SIDE: u32 = if cfg!(miri) { 80 } else { 640 };
    let texture = [128; 4 * 4 * 4];
    let image = ImageRef::from_slice(&texture, 4, 4);
    let mut scratch = Scratch::new();
    for name in [
        "effects-blur",
        "effects-glow",
        "effects-outer-shadow",
        "effects-inner-shadow",
        "effects-reflection",
        "effects-soft-edge",
        "effects-fill-overlay",
        "effects-stack",
        "composite-groups-isolation",
        "composite-nested-opacity",
        "composite-blend-modes",
    ] {
        let list = golden(name);
        let scale = SIDE as f32 / list.page.width.min(list.page.height);
        // Off the grid of the bands and tiles.
        let transform = Matrix([scale, 0.0, 0.0, scale, 3.25, -17.5]);
        let mut draw = |crew: &dyn Crew| {
            draw_with(
                crew,
                &list,
                transform,
                [SIDE, SIDE],
                &mut scratch,
                image,
                None,
            )
            .unwrap()
        };
        let whole = draw(&Alone);
        assert!(whole.iter().any(|&value| value != 0), "{name} is empty");
        for count in [1, 3, 8] {
            let mut pool = Pool::new(count);
            let threads = Eager(Threads::new(&mut pool, Kernels::best()));
            assert!(draw(&threads) == whole, "{name} with {count} threads");
        }
    }
}
