//! What the tests of the paints share.
#![allow(dead_code, unused_imports, clippy::panic)]

#[path = "../../../ps-geom/tests/support/mod.rs"]
mod kernels;

pub use kernels::*;

use ps_geom::bounds::Rect;
use ps_geom::matrix::Matrix;
use ps_paint::extend::Extend;
use ps_paint::lut::{GradientTable, Interpolation, Stop};
use ps_raster::simd::Kernels;
use ps_raster::{Budget, Shader};

/// The stops whose colors tell the index of the table: eight stops in four quarters.
pub fn ruler() -> Vec<Stop> {
    (0..8_u8)
        .map(|index| {
            let (quarter, end) = (f32::from(index / 2), f32::from(index % 2));
            Stop {
                offset: (quarter + end) / 4.0,
                color: [end, quarter / 3.0, 1.0, 1.0],
            }
        })
        .collect()
}

pub fn stops(field: &str) -> Vec<Stop> {
    let numbers = floats(&field.split(',').collect::<Vec<_>>());
    let stops = numbers.as_chunks().0.iter();
    stops
        .map(|&[offset, r, g, b, a]| Stop {
            offset,
            color: [r, g, b, a],
        })
        .collect()
}

pub fn interpolation(space: &str, alpha: &str) -> Interpolation {
    Interpolation {
        linear: space == "LinearSrgb",
        premultiplied: alpha == "Premultiplied",
    }
}

pub fn table(stops: Vec<Stop>, space: &str, alpha: &str, budget: &Budget) -> GradientTable {
    GradientTable::new(stops, interpolation(space, alpha), budget).unwrap()
}

pub fn extend(name: &str) -> Extend {
    match name {
        "Pad" => Extend::Pad,
        "Repeat" => Extend::Repeat,
        "Reflect" => Extend::Reflect,
        _ => panic!("{name}"),
    }
}

pub fn matrix(fields: &[&str]) -> Matrix {
    Matrix(floats(fields).try_into().unwrap())
}

pub fn rect(fields: &[&str]) -> Rect {
    let [x, y, width, height] = floats(fields).try_into().unwrap();
    Rect {
        x,
        y,
        width,
        height,
    }
}

/// The checksum of a square of pixels from (0, 0).
pub fn shade(shader: &impl Shader, side: u32) -> String {
    let mut pixels = Vec::new();
    for y in 0..side as i32 {
        let mut row = vec![[0; 4]; side as usize];
        // In two parts, because a run may begin anywhere.
        let (left, right) = row.split_at_mut(17);
        shader.shade(Kernels::best(), 0, y, left);
        shader.shade(Kernels::best(), 17, y, right);
        pixels.extend(row.concat());
    }
    sum_pixels(&pixels)
}
