//! Every number of threads gives the same bytes (T26.10.05, FR-NAT-068, RR-NAT-004, TR-NAT-011): the golden display lists of
//! `tests/fixtures/psdl` and the islands of their layers, drawn through the C ABI.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(
    clippy::unwrap_used,
    clippy::indexing_slicing,
    reason = "a helper of a test fails the test"
)]

mod golden;

use golden::{Context, golden, options};
use powersharp_render::abi_types::PS_OK;

const THREADS: [u32; 4] = [1, 2, 3, 8];

/// The longer side of a page in pixels: many bands, and enough pixels for several threads also in the steps that are light.
const PAGE_SIDE: f32 = if cfg!(miri) { 80.0 } else { 1_500.0 };

/// The same for the pages whose islands are drawn, which are many: enough pixels for several threads in the other steps.
const ISLAND_SIDE: f32 = if cfg!(miri) { 40.0 } else { 500.0 };

/// Miri, which takes a thousand times as long, draws some of the pages, and small.
const PAGE_STEP: usize = if cfg!(miri) { 12 } else { 1 };

/// The first pixel that differs.
fn first_difference(a: &[u8], b: &[u8], width: u32) -> Option<[usize; 2]> {
    let pixel = a.iter().zip(b).position(|(a, b)| a != b)? / 4;
    Some([pixel % width as usize, pixel / width as usize])
}

#[test]
fn golden_pages_and_islands_are_the_same_for_every_number_of_threads() {
    let contexts = THREADS.map(|threads| Context::new(&options(threads)));
    let mut islands = 0;
    for page in golden().into_iter().step_by(PAGE_STEP) {
        let side = page.list.page.width.max(page.list.page.height);
        let (scale, island_scale) = (PAGE_SIDE / side, ISLAND_SIDE / side);
        let (size, island_size) = (page.size(scale), page.size(island_scale));
        let lists = [0, 1, 2, 3].map(|index: usize| contexts[index].load(&page.bytes));
        let same = |what: &str, width: u32, draw: &dyn Fn(usize) -> (i32, Vec<u8>)| {
            let (status, expected) = draw(0);
            assert_eq!(status, PS_OK, "{} {what}", page.name);
            for (index, threads) in THREADS.into_iter().enumerate().skip(1) {
                let (status, pixels) = draw(index);
                assert_eq!(status, PS_OK, "{} {what}", page.name);
                let difference = first_difference(&expected, &pixels, width);
                assert_eq!(difference, None, "{} {what}, {threads} threads", page.name);
            }
        };
        same("page", size[0], &|index| {
            contexts[index].page(&lists[index], size, scale)
        });
        // Without and with the background of the page left out.
        same("island of the page", island_size[0], &|index| {
            contexts[index].island(&lists[index], island_size, island_scale, (-1, 1))
        });
        for layer in page.layers() {
            islands += 1;
            same("island of a layer", island_size[0], &|index| {
                contexts[index].island(&lists[index], island_size, island_scale, (layer, 0))
            });
        }
    }
    assert!(islands >= 20 || cfg!(miri), "{islands} islands");
}
