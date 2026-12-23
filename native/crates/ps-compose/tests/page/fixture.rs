//! The pages of a kernel fixture: lines with a display list in its binary form and the checksum of the managed pixels.

use ps_compose::Scratch;
use ps_dl::DecodeLimits;
use ps_geom::matrix::Matrix;

use crate::kernels::{cases, fixture, sum_pixels};
use crate::page::draw;

/// The side of the pages in pixels.
const SIDE: u32 = 48;

/// Draws the pages of the lines that begin with `kind` and compares the checksums; the number of pages.
pub fn check(file: &str, kind: &str) -> usize {
    let text = fixture(file);
    let mut scratch = Scratch::new();
    let mut failures = Vec::new();
    let pages = cases(&text, kind);
    for (fields, expected) in &pages {
        let digits = fields[1].as_bytes();
        let bytes: Vec<u8> = digits
            .chunks(2)
            .map(|pair| u8::from_str_radix(core::str::from_utf8(pair).unwrap(), 16).unwrap())
            .collect();
        let list = ps_dl::decode(&bytes, &DecodeLimits::default()).unwrap();
        let pixels = draw(&list, Matrix::IDENTITY, SIDE, &mut scratch, None, None).unwrap();
        if sum_pixels(&pixels) != *expected {
            failures.push(fields[0]);
        }
    }
    assert!(
        failures.is_empty(),
        "{} pages differ: {failures:?}",
        failures.len()
    );
    pages.len()
}
