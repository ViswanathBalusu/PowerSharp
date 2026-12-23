//! What the tests of the kernel fixtures share. Other crates include the file too.
#![allow(dead_code)]

use ps_geom::path::Segment;
use ps_geom::stroke::{LineCap, LineJoin, Outline};

/// The start of a checksum.
pub const FNV_OFFSET: u64 = 0xCBF2_9CE4_8422_2325;

/// The text of a kernel fixture.
pub fn fixture(name: &str) -> String {
    let folder = concat!(env!("CARGO_MANIFEST_DIR"), "/../../tests/fixtures/kernels/");
    std::fs::read_to_string(folder.to_owned() + name).unwrap()
}

/// Numbers given as bit patterns.
pub fn floats(fields: &[&str]) -> Vec<f32> {
    fields
        .iter()
        .map(|field| f32::from_bits(u32::from_str_radix(field, 16).unwrap()))
        .collect()
}

/// A path given as its verbs, each before its points.
pub fn path(fields: &[&str]) -> Vec<Segment> {
    let mut segments = Vec::new();
    let mut rest = fields;
    while let Some((&verb, after)) = rest.split_first() {
        let count = match verb {
            "M" | "L" => 1,
            "Q" => 2,
            "C" => 3,
            _ => 0,
        };
        let (points, after) = after.split_at(2 * count);
        let p: Vec<[f32; 2]> = floats(points).chunks(2).map(|p| [p[0], p[1]]).collect();
        segments.push(match verb {
            "M" => Segment::MoveTo(p[0]),
            "L" => Segment::LineTo(p[0]),
            "Q" => Segment::QuadTo(p[0], p[1]),
            "C" => Segment::CubicTo(p[0], p[1], p[2]),
            _ => Segment::Close,
        });
        rest = after;
    }
    segments
}

/// A corner by its managed name.
pub fn join(name: &str) -> LineJoin {
    match name {
        "Miter" => LineJoin::Miter,
        "Round" => LineJoin::Round,
        _ => LineJoin::Bevel,
    }
}

/// An end by its managed name.
pub fn cap(name: &str) -> LineCap {
    match name {
        "Flat" => LineCap::Flat,
        "Square" => LineCap::Square,
        _ => LineCap::Round,
    }
}

/// The offset and the lengths of a dash pattern.
pub fn pattern(field: &str) -> (f32, Vec<f32>) {
    let numbers = floats(&field.split(',').collect::<Vec<_>>());
    (numbers[0], numbers[1..].to_vec())
}

/// The checksum of the coordinates of an outline.
pub fn checksum(outline: &Outline) -> u64 {
    let values = outline.points().iter().flatten();
    values.fold(FNV_OFFSET, |sum, value| {
        let bytes = u64::from(value.to_bits()).to_le_bytes();
        bytes.iter().fold(sum, |sum, &byte| {
            (sum ^ u64::from(byte)).wrapping_mul(0x100_0000_01B3)
        })
    })
}

/// The points of each contour and the checksum of the coordinates.
pub fn describe(outline: &Outline) -> String {
    let counts: Vec<String> = outline.contours().iter().map(u32::to_string).collect();
    let counts = if counts.is_empty() {
        "0".to_owned()
    } else {
        counts.join("+")
    };
    format!("{counts} {:016x}", checksum(outline))
}

/// The input fields and the output of the lines whose id begins with `kind`.
pub fn cases<'a>(text: &'a str, kind: &str) -> Vec<(Vec<&'a str>, &'a str)> {
    let lines = text.lines().filter(|line| line.starts_with(kind));
    lines
        .map(|line| {
            let (input, output) = line.split_once(" => ").unwrap();
            (input.split(' ').collect(), output)
        })
        .collect()
}

/// Whole numbers.
pub fn numbers(fields: &[&str]) -> Vec<u32> {
    fields.iter().map(|field| field.parse().unwrap()).collect()
}

/// The premultiplied pixels that the generator gives images.
pub fn texture(width: u32, height: u32) -> Vec<u8> {
    let mut pixels = Vec::new();
    for y in 0..height {
        for x in 0..width {
            let alpha = 255 - (((x * 37) + (y * 91)) % 160);
            let red = ((x * 53) + (y * 29)) % (alpha + 1);
            let green = ((x * x * 11) + (y * 67)) % (alpha + 1);
            let blue = ((x * y * 19) + 41) % (alpha + 1);
            pixels.extend([red, green, blue, alpha].map(|value| value as u8));
        }
    }
    pixels
}

/// Continues a checksum with values.
pub fn sum_values(sum: u64, values: impl IntoIterator<Item = u64>) -> u64 {
    values.into_iter().fold(sum, |sum, value| {
        value.to_le_bytes().iter().fold(sum, |sum, &byte| {
            (sum ^ u64::from(byte)).wrapping_mul(0x100_0000_01B3)
        })
    })
}

/// The checksum of pixels, each as one value.
pub fn sum_pixels(pixels: &[u8]) -> String {
    let values = pixels.as_chunks().0.iter();
    let values = values.map(|&pixel| u64::from(u32::from_le_bytes(pixel)));
    format!("{:016x}", sum_values(FNV_OFFSET, values))
}
