//! Drawing in bands (T26.10.03, FR-NAT-068): the pixels do not depend on where a band begins nor on the threads.
#![allow(
    clippy::unwrap_used,
    clippy::indexing_slicing,
    reason = "a helper of a test fails the test"
)]
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]

mod page;

use std::sync::Mutex;
use std::sync::atomic::{AtomicI32, AtomicUsize, Ordering};

use page::{Eager, draw_with};
use ps_compose::Scratch;
use ps_compose::pool::{Pool, Threads};
use ps_dl::{DecodeLimits, DisplayList};
use ps_geom::matrix::Matrix;
use ps_geom::path::{Edge, Point};
use ps_raster::bands::{BAND_ROWS, each_row};
use ps_raster::simd::Kernels;
use ps_raster::{
    Alone, Budget, Cancel, Crew, FillOptions, FillRule, ImageRef, PathCoverage, PixelBox,
    RasterError, SurfaceMut,
};

fn golden(name: &str) -> DisplayList {
    let folder = concat!(env!("CARGO_MANIFEST_DIR"), "/../../../tests/fixtures/psdl/");
    let bytes = std::fs::read(format!("{folder}{name}.psdl")).unwrap();
    ps_dl::decode(&bytes, &DecodeLimits::default()).unwrap()
}

/// Golden pages at each place of the first band, which moves everything on them over all places of the band boundaries.
#[test]
fn content_at_every_row_offset_is_the_same_on_one_and_on_four_threads() {
    let texture: Vec<u8> = (0..32 * 32_u32)
        .flat_map(|index| [index % 200, index / 7 % 200, 90, 200].map(|value| value as u8))
        .collect();
    let image = ImageRef::from_slice(&texture, 32, 32);
    let mut pool = Pool::new(4);
    let threads = Eager(Threads::new(&mut pool, Kernels::best()));
    let mut scratch = Scratch::new();
    for name in [
        "composite-clip-nested",
        "paint-solid-alpha",
        "paint-radial-two-circle",
        "stroke-dash-joins",
        "image-interpolation-quadruple",
        "composite-groups-isolation",
        "effects-outer-shadow",
    ] {
        let list = golden(name);
        for offset in 0..BAND_ROWS {
            let transform = Matrix([1.0, 0.0, 0.0, 1.0, 0.0, offset as f32]);
            let mut draw = |crew: &dyn Crew| {
                draw_with(crew, &list, transform, [96, 160], &mut scratch, image, None).unwrap()
            };
            let alone = draw(&Alone);
            assert!(alone.iter().any(|&value| value != 0), "{name} is empty");
            assert!(draw(&threads) == alone, "{name} at row {offset}");
        }
    }
}

/// A band has its rows of the surface and neither those of another nor the padding.
#[test]
fn a_band_reaches_its_own_rows_only() {
    const STRIDE: usize = 7 * 4 + 5;
    for (first, last) in [
        (0, 200),
        (1, 64),
        (63, 65),
        (64, 128),
        (100, 101),
        (199, 200),
    ] {
        let mut pixels = vec![0; (199 * STRIDE) + 28];
        // SAFETY: the pixels are the extent of 200 rows of 28 bytes at the stride, borrowed for the surface alone.
        let surface = unsafe { SurfaceMut::from_raw_parts(pixels.as_mut_ptr(), 7, 200, STRIDE) };
        let mut next = first;
        for (index, (top, mut band)) in (1_u8..).zip(surface.unwrap().bands_mut(first..last)) {
            assert_eq!(top, next);
            let height = band.height();
            assert_eq!(
                (top + height) % BAND_ROWS * u32::from(top + height != last),
                0
            );
            assert_eq!(band.rows_mut().count(), height as usize);
            assert!(band.row_mut(height).is_none());
            for row in band.rows_mut() {
                assert_eq!(row.len(), 28);
                row.fill(index);
            }
            next = top + height;
        }
        assert_eq!(next, last);
        for (y, row) in pixels.chunks(STRIDE).enumerate() {
            let y = y as u32;
            let expected = if (first..last).contains(&y) {
                (y / BAND_ROWS - first / BAND_ROWS + 1) as u8
            } else {
                0
            };
            assert!(row[..28].iter().all(|&value| value == expected), "{y}");
            assert!(row[28..].iter().all(|&value| value == 0), "padding of {y}");
        }
    }
}

#[test]
fn a_cancelled_step_ends_after_the_band() {
    let flag = AtomicI32::new(0);
    let mut pool = Pool::new(3);
    let threads = Eager(Threads::new(&mut pool, Kernels::best()));
    let rows = AtomicUsize::new(0);
    let mut values = vec![0_u8; 100 * 64];

    let result = each_row(
        (&threads, 1),
        &mut values,
        1,
        0,
        Cancel::new(&flag),
        |_, _| {
            rows.fetch_add(1, Ordering::Relaxed);
            flag.store(1, Ordering::Relaxed);
        },
    );

    assert!(result.is_err());
    // Each thread ends the band that it had begun.
    assert!(rows.load(Ordering::Relaxed) <= 3 * 64);
}

/// Draws a sawtooth with the given memory; the rows that were drawn, or the refusal.
fn comb(crew: &dyn Crew, limit: u64) -> Result<Vec<i32>, RasterError> {
    let budget = Budget::new(limit);
    let mut coverage = PathCoverage::new();
    let point = |x: i32, y: i32| -> Point { [x as f32, y as f32] };
    let mut add = |from, to| coverage.add_edge(Edge { from, to }, &budget);
    for x in 0..100 {
        add(point(4 * x, 0), point(4 * x + 2, 300))?;
        add(point(4 * x + 2, 300), point(4 * x + 4, 0))?;
    }
    let clip = PixelBox {
        left: 0,
        top: 0,
        right: 400,
        bottom: 300,
    };
    let options = FillOptions {
        clip,
        rule: FillRule::NonZero,
        antialias: true,
    };
    let drawn = Mutex::new(Vec::new());
    let result = coverage.draw(
        &options,
        (&budget, Cancel::NEVER),
        (crew, 1),
        |rows| Ok(Some(rows.map(|y| (y..y + 1, ())))),
        |(), y, _| drawn.lock().unwrap().push(y),
    );
    coverage.release(&budget);
    assert_eq!(budget.used(), 0);
    result.map(|()| {
        let mut drawn = drawn.into_inner().unwrap();
        drawn.sort_unstable();
        drawn
    })
}

#[test]
fn the_refusal_of_memory_does_not_depend_on_the_threads() {
    let mut pool = Pool::new(8);
    let threads = Eager(Threads::new(&mut pool, Kernels::best()));
    let (mut done, mut refused) = (0, 0);
    // Miri takes a thousand times as long, so it tries fewer of them.
    let every = if cfg!(miri) { 40 } else { 1 };
    for limit in (0..200).step_by(every).map(|step| step * 20_480) {
        let alone = comb(&Alone, limit);
        assert_eq!(comb(&threads, limit), alone, "{limit} bytes");
        match alone {
            Ok(rows) => {
                assert_eq!(rows, (0..300).collect::<Vec<_>>());
                done += 1;
            }
            Err(_) => refused += 1,
        }
    }
    assert!(done > 0 && refused > 0, "{done} drawn, {refused} refused");
}
