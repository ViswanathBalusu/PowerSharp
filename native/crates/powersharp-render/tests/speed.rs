//! How long golden pages take at 3,840 pixels, by kernels and threads. Nothing is checked, so it runs only when it is asked for:
//! `cargo test --release -p powersharp-render --test speed -- --ignored --nocapture`.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(
    clippy::unwrap_used,
    clippy::indexing_slicing,
    reason = "a helper of a test fails the test"
)]

mod golden;

use std::time::Instant;

use golden::{Context, golden, options};
use powersharp_render::abi_types::PsContextOptions;

const PAGES: [&str; 12] = [
    "fill-shared-edges",
    "paint-solid-alpha",
    "paint-linear-extend-modes",
    "paint-radial-two-circle",
    "paint-pattern-sublist",
    "glyph-gradient-fill",
    "stroke-dash-joins",
    "image-interpolation-quadruple",
    "composite-blend-modes",
    "composite-groups-isolation",
    "effects-outer-shadow",
    "effects-soft-edge",
];

/// The median of seven renders after one that is not counted, in milliseconds.
fn median(context: &Context, page: &golden::Golden) -> f64 {
    let list = context.load(&page.bytes);
    let scale = 3840.0 / page.list.page.width.max(page.list.page.height);
    let mut times: Vec<f64> = (0..8)
        .map(|_| {
            let start = Instant::now();
            let _ = context.page(&list, page.size(scale), scale);
            start.elapsed().as_secs_f64() * 1000.0
        })
        .skip(1)
        .collect();
    times.sort_by(f64::total_cmp);
    times[times.len() / 2]
}

#[test]
#[ignore = "a measurement"]
fn pages_by_kernels_and_threads() {
    let pages = golden();
    println!("{:32}   scalar     auto  2 threads  4 threads", "");
    for name in PAGES {
        let page = pages.iter().find(|page| page.name == name).unwrap();
        let times: Vec<String> = [(1, 1), (0, 1), (0, 2), (0, 4)]
            .map(|(simd_override, threads)| {
                let context = Context::new(&PsContextOptions {
                    simd_override,
                    ..options(threads)
                });
                format!("{:8.2}", median(&context, page))
            })
            .to_vec();
        println!("{name:32} {}", times.join(" "));
    }
}
