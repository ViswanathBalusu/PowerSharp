//! Hand-built PSDL files for the decoder tests, written from the tables of docs/formats/psdl.md.
#![allow(
    dead_code,
    clippy::expect_used,
    clippy::indexing_slicing,
    clippy::panic,
    clippy::unwrap_used,
    reason = "each test file uses a part of the builder, and a helper fails the test"
)]

use ps_dl::{DecodeLimits, DisplayList, Error, ErrorKind};

pub const PAGE: u32 = 1;
pub const COMMANDS: u32 = 2;
pub const SUBLISTS: u32 = 3;
pub const STRING_INDEX: u32 = 4;
pub const STRING_BYTES: u32 = 5;
pub const PATHS: u32 = 6;
pub const PATH_VERBS: u32 = 7;
pub const PATH_POINTS: u32 = 8;
pub const STROKES: u32 = 9;
pub const DASHES: u32 = 10;
pub const PAINTS: u32 = 11;
pub const GRADIENT_STOPS: u32 = 12;
pub const IMAGES: u32 = 13;
pub const IMAGE_EFFECTS: u32 = 14;
pub const GLYPH_OUTLINES: u32 = 15;
pub const GLYPH_RUNS: u32 = 16;
pub const GLYPHS: u32 = 17;
pub const LAYERS: u32 = 18;
pub const EFFECTS: u32 = 19;
pub const MASKS: u32 = 20;
pub const LINKS: u32 = 21;
pub const TAGS: u32 = 22;
pub const ELEMENTS: u32 = 23;
pub const RUN_INFO: u32 = 25;

pub const NONE: u32 = u32::MAX;

/// Little-endian bytes in the order of the fields.
#[derive(Clone, Default)]
pub struct Bytes(pub Vec<u8>);

impl Bytes {
    pub fn new() -> Self {
        Self::default()
    }
    pub fn u8(mut self, value: u8) -> Self {
        self.0.push(value);
        self
    }
    pub fn u16(mut self, value: u16) -> Self {
        self.0.extend(value.to_le_bytes());
        self
    }
    pub fn u32(mut self, value: u32) -> Self {
        self.0.extend(value.to_le_bytes());
        self
    }
    pub fn u64(mut self, value: u64) -> Self {
        self.0.extend(value.to_le_bytes());
        self
    }
    pub fn f32(mut self, values: &[f32]) -> Self {
        for value in values {
            self.0.extend(value.to_le_bytes());
        }
        self
    }
    pub fn zeros(mut self, count: usize) -> Self {
        self.0.resize(self.0.len() + count, 0);
        self
    }
    pub fn fill(mut self, value: u8, count: usize) -> Self {
        self.0.resize(self.0.len() + count, value);
        self
    }
}

#[derive(Clone)]
struct Section {
    kind: u32,
    flags: u32,
    stride: u32,
    records: Vec<u8>,
}

/// A file as its sections; `bytes` lays them out by the rules of section 2.3.
#[derive(Clone)]
pub struct File {
    pub minor: u16,
    sections: Vec<Section>,
}

impl File {
    /// A page of 100 x 50 without commands, with one empty string.
    pub fn minimal() -> Self {
        let mut file = Self {
            minor: 0,
            sections: Vec::new(),
        };
        let page = Bytes::new()
            .f32(&[100.0, 50.0, 0.0, 0.0, 0.0, 0.0])
            .zeros(4)
            .u32(0)
            .u32(0)
            .u32(NONE)
            .u32(NONE)
            .zeros(12);
        file.put(PAGE, 56, page);
        file.put(STRING_INDEX, 8, Bytes::new().u32(0).u32(0));
        file
    }

    /// One entry in every table that a command can name.
    pub fn full() -> Self {
        let mut file = Self::minimal();
        file.put(PATHS, 16, Bytes::new().u32(0).u32(4).u32(0).u32(3));
        file.put(PATH_VERBS, 1, Bytes(vec![0, 1, 1, 4]));
        file.put(
            PATH_POINTS,
            8,
            Bytes::new().f32(&[0.0, 0.0, 9.0, 0.0, 9.0, 9.0]),
        );
        file.put(STROKES, 24, stroke(0, 0));
        file.put(PAINTS, 80, solid([1.0, 0.0, 0.0, 1.0]));
        file.put(IMAGES, 128, raster_image(7));
        file.put(
            GLYPH_OUTLINES,
            24,
            Bytes::new().u32(1).u32(4).u32(0).u32(3).u32(0).u32(0),
        );
        file.put(GLYPH_RUNS, 24, glyph_run(0, 1));
        file.put(GLYPHS, 32, glyph(0));
        file.put(LAYERS, 40, layer(NONE, NONE, 0, 0));
        file.put(LINKS, 16, Bytes::new().u8(1).zeros(3).u32(2).zeros(8));
        file.put(TAGS, 48, tag());
        file.put(STRING_INDEX, 8, Bytes::new().u32(0).u32(0).u32(0).u32(2));
        file.put(STRING_BYTES, 1, Bytes(b"e1".to_vec()));
        file.put(ELEMENTS, 4, Bytes::new().u32(1));
        file.streams(&[], &[&[]]);
        file
    }

    /// Replaces or adds a section with the required bit of its kind.
    pub fn put(&mut self, kind: u32, stride: u32, records: Bytes) {
        self.put_flagged(kind, u32::from(kind < 24), stride, records);
    }

    pub fn put_flagged(&mut self, kind: u32, flags: u32, stride: u32, records: Bytes) {
        self.sections.retain(|section| section.kind != kind);
        self.sections.push(Section {
            kind,
            flags,
            stride,
            records: records.0,
        });
        self.sections.sort_by_key(|section| section.kind);
    }

    /// Appends records to a section that exists.
    pub fn append(&mut self, kind: u32, records: Bytes) {
        let section = self
            .sections
            .iter_mut()
            .find(|section| section.kind == kind)
            .unwrap();
        section.records.extend(records.0);
    }

    /// Overwrites bytes at an offset from the first record of a section.
    pub fn patch(&mut self, kind: u32, at: usize, bytes: Bytes) {
        let section = self
            .sections
            .iter_mut()
            .find(|section| section.kind == kind)
            .unwrap();
        section.records[at..at + bytes.0.len()].copy_from_slice(&bytes.0);
    }

    /// Writes the streams of the page and of the sub-lists; each command is the bytes of one command.
    pub fn streams(&mut self, page: &[Bytes], sub_lists: &[&[Bytes]]) {
        let mut commands = Bytes::new();
        let mut append = |stream: &[Bytes]| {
            let first = commands.0.len() as u32;
            stream
                .iter()
                .for_each(|command| commands.0.extend(&command.0));
            (first, stream.len() as u32, commands.0.len() as u32 - first)
        };
        let (_, count, length) = append(page);
        let mut records = Bytes::new();
        for stream in sub_lists {
            let (first, count, length) = append(stream);
            records = records.u32(first).u32(count).u32(length);
        }
        self.patch(PAGE, 44, Bytes::new().u32(count).u32(length));
        self.put(COMMANDS, 1, commands);
        if sub_lists.is_empty() {
            self.sections.retain(|section| section.kind != SUBLISTS);
        } else {
            self.put(SUBLISTS, 12, records);
        }
    }

    /// The absolute offset of the array header of a section.
    pub fn offset(&self, kind: u32) -> u64 {
        let mut offset = 16 + 24 * self.sections.len();
        for section in &self.sections {
            if section.kind == kind {
                return offset as u64;
            }
            offset += (8 + section.records.len()).next_multiple_of(8);
        }
        panic!("the file has no section {kind}");
    }

    pub fn bytes(&self) -> Vec<u8> {
        let mut table = Bytes(b"PSDL".to_vec())
            .u16(1)
            .u16(self.minor)
            .u32(0)
            .u32(self.sections.len() as u32);
        let mut body = Bytes::new();
        for section in &self.sections {
            table = table
                .u32(section.kind)
                .u32(section.flags)
                .u64(self.offset(section.kind))
                .u64(8 + section.records.len() as u64);
            body = body
                .u32(section.records.len() as u32 / section.stride)
                .u32(section.stride);
            body.0.extend(&section.records);
            body.0.resize(body.0.len().next_multiple_of(8), 0);
        }
        table.0.extend(body.0);
        table.0
    }

    pub fn decode(&self) -> Result<DisplayList, Error> {
        ps_dl::decode(&self.bytes(), &DecodeLimits::default())
    }

    /// Asserts the class of the error and its offset, counted from the first record of a section.
    #[track_caller]
    pub fn assert_error(&self, kind: ErrorKind, section: u32, at: u64) {
        let error = self.decode().expect_err("the file is invalid");
        let expected = self.offset(section) + 8 + at;
        assert_eq!((error.kind, error.offset), (kind, expected), "{error}");
    }
}

/// A stroke of width 1 with a slice of `DASHES`.
pub fn stroke(first: u32, count: u32) -> Bytes {
    Bytes::new()
        .f32(&[1.0, 10.0, 0.0])
        .u32(first)
        .u32(count)
        .zeros(4)
}

pub fn solid(color: [f32; 4]) -> Bytes {
    Bytes::new().zeros(48).f32(&color).zeros(16)
}

/// A paint record with an identity transform.
pub fn paint(
    kind: u8,
    modes: [u8; 6],
    stops: (u32, u32),
    reference: u32,
    geometry: [f32; 8],
) -> Bytes {
    let mut paint = Bytes::new().u8(kind);
    paint.0.extend(modes);
    paint
        .u8(0)
        .u32(stops.0)
        .u32(stops.1)
        .u32(reference)
        .u32(0)
        .f32(&[1.0, 0.0, 0.0, 1.0, 0.0, 0.0])
        .f32(&geometry)
}

pub fn stop(offset: f32) -> Bytes {
    Bytes::new().f32(&[offset, 0.25, 0.5, 0.75, 1.0])
}

/// A PNG of 40 x 20 pixels without effects.
pub fn raster_image(handle: u32) -> Bytes {
    Bytes::new()
        .zeros(4)
        .u32(handle)
        .u32(40)
        .u32(20)
        .f32(&[96.0, 96.0, 0.0, 0.0, 1.0, 1.0])
        .zeros(8)
        .u32(NONE)
        .zeros(12)
        .fill(0xab, 32)
        .zeros(32)
}

/// An SVG of 30 x 15 points drawn by a sub-list.
pub fn vector_image(handle: u32, sub_list: u32) -> Bytes {
    Bytes::new()
        .u8(8)
        .u8(0)
        .u8(1)
        .u8(0)
        .u32(handle)
        .zeros(16)
        .f32(&[0.0, 0.0, 1.0, 1.0])
        .zeros(8)
        .u32(sub_list)
        .f32(&[30.0, 15.0])
        .zeros(4)
        .fill(0xcd, 32)
        .zeros(32)
}

pub fn glyph_run(first: u32, count: u32) -> Bytes {
    Bytes::new()
        .u32(first)
        .u32(count)
        .f32(&[12.0, 0.0, 0.0])
        .zeros(4)
}

pub fn glyph(outline: u32) -> Bytes {
    Bytes::new()
        .u32(outline)
        .f32(&[12.0, 0.0, 0.0, -12.0, 5.0, 6.0])
        .zeros(4)
}

pub fn layer(clip: u32, mask: u32, first: u32, count: u32) -> Bytes {
    Bytes::new()
        .f32(&[0.5])
        .zeros(4)
        .u32(clip)
        .u32(mask)
        .u32(first)
        .u32(count)
        .zeros(16)
}

pub fn alpha_mask(sub_list: u32) -> Bytes {
    Bytes::new().zeros(4).u32(sub_list).zeros(280)
}

pub fn tag() -> Bytes {
    Bytes::new()
        .zeros(4)
        .u32(NONE)
        .u32(NONE)
        .u32(NONE)
        .u32(NONE)
        .zeros(28)
}

const IDENTITY: [f32; 6] = [1.0, 0.0, 0.0, 1.0, 0.0, 0.0];

pub fn op(opcode: u8) -> Bytes {
    Bytes::new().u8(opcode)
}

pub fn fill_path(path: u32, paint: u32) -> Bytes {
    op(8).u32(path).u32(paint).u8(0)
}

pub fn draw_image(image: u32) -> Bytes {
    op(10)
        .u32(image)
        .f32(&IDENTITY)
        .f32(&[0.0, 0.0, 1.0, 1.0, 1.0])
        .u8(0)
}

pub fn draw_list(sub_list: u32) -> Bytes {
    op(12).u32(sub_list).f32(&IDENTITY)
}
