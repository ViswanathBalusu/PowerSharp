//! The file header, the section table and the array headers (docs/formats/psdl.md sections 2 and 4).

use crate::DecodeLimits;
use crate::error::{Error, ErrorKind, LimitInfo, Place};
use crate::reader::{Reader, WireEnum, first_non_zero, wire_enum};

/// The major version this decoder reads.
pub const MAJOR: u16 = 1;
/// The highest minor version whose additions this decoder knows (section 11).
pub const KNOWN_MINOR: u16 = 2;
/// The number of section kinds.
pub const SECTION_KINDS: usize = 29;

const HEADER_LENGTH: usize = 16;
const ENTRY_LENGTH: usize = 24;
const ARRAY_HEADER_LENGTH: u64 = 8;
/// The size of a `LAYERS` record of minor version 0, which has no composite operator.
pub(crate) const LAYER_RECORD_1_0: u32 = 40;
/// The size of a `LINKS` record before minor version 2, which added the screen tip.
pub(crate) const LINK_RECORD_1_0: u32 = 16;
/// The size of a `TAGS` record before minor version 2, which added the attributes of table cells and lists.
pub(crate) const TAG_RECORD_1_0: u32 = 48;

wire_enum! {
    /// The section kinds of section 4.
    SectionKind {
        Page = 1,
        Commands = 2,
        SubLists = 3,
        StringIndex = 4,
        StringBytes = 5,
        Paths = 6,
        PathVerbs = 7,
        PathPoints = 8,
        Strokes = 9,
        Dashes = 10,
        Paints = 11,
        GradientStops = 12,
        Images = 13,
        ImageEffects = 14,
        GlyphOutlines = 15,
        GlyphRuns = 16,
        Glyphs = 17,
        Layers = 18,
        Effects = 19,
        Masks = 20,
        Links = 21,
        Tags = 22,
        Elements = 23,
        Bounds = 24,
        RunInfo = 25,
        GlyphInfo = 26,
        RunText = 27,
        AssociatedContent = 28,
        ContentBytes = 29,
    }
}

impl SectionKind {
    const FIRST_OPTIONAL: u8 = 24;

    fn all() -> impl Iterator<Item = Self> {
        (1..=u8::MAX).map_while(Self::from_wire)
    }

    /// The name in docs/formats/psdl.md.
    #[must_use]
    pub const fn name(self) -> &'static str {
        match self {
            Self::Page => "PAGE",
            Self::Commands => "COMMANDS",
            Self::SubLists => "SUBLISTS",
            Self::StringIndex => "STRING_INDEX",
            Self::StringBytes => "STRING_BYTES",
            Self::Paths => "PATHS",
            Self::PathVerbs => "PATH_VERBS",
            Self::PathPoints => "PATH_POINTS",
            Self::Strokes => "STROKES",
            Self::Dashes => "DASHES",
            Self::Paints => "PAINTS",
            Self::GradientStops => "GRADIENT_STOPS",
            Self::Images => "IMAGES",
            Self::ImageEffects => "IMAGE_EFFECTS",
            Self::GlyphOutlines => "GLYPH_OUTLINES",
            Self::GlyphRuns => "GLYPH_RUNS",
            Self::Glyphs => "GLYPHS",
            Self::Layers => "LAYERS",
            Self::Effects => "EFFECTS",
            Self::Masks => "MASKS",
            Self::Links => "LINKS",
            Self::Tags => "TAGS",
            Self::Elements => "ELEMENTS",
            Self::Bounds => "BOUNDS",
            Self::RunInfo => "RUN_INFO",
            Self::GlyphInfo => "GLYPH_INFO",
            Self::RunText => "RUN_TEXT",
            Self::AssociatedContent => "ASSOCIATED_CONTENT",
            Self::ContentBytes => "CONTENT_BYTES",
        }
    }

    /// Whether the format gives the kind the required bit. The optional kinds hold nothing the core draws, so their
    /// records are skipped.
    #[must_use]
    pub const fn is_required(self) -> bool {
        self.value() < Self::FIRST_OPTIONAL
    }

    /// The record size this decoder knows.
    const fn record_size(self) -> u32 {
        match self {
            Self::Page | Self::Effects => 56,
            Self::Commands | Self::StringBytes | Self::PathVerbs | Self::ContentBytes => 1,
            Self::SubLists => 12,
            Self::StringIndex | Self::PathPoints => 8,
            Self::Paths | Self::Bounds | Self::AssociatedContent => 16,
            Self::Strokes | Self::GlyphOutlines | Self::GlyphRuns | Self::GlyphInfo => 24,
            Self::Dashes | Self::Elements => 4,
            Self::Paints => 80,
            Self::GradientStops | Self::Links => 20,
            Self::Images => 128,
            Self::ImageEffects => 48,
            Self::Tags => 60,
            Self::Glyphs => 32,
            Self::Layers => 44,
            Self::Masks => 288,
            Self::RunInfo => 72,
            Self::RunText => 2,
        }
    }

    /// The smallest record size of major version 1: that of minor version 0.
    const fn first_record_size(self) -> u32 {
        match self {
            Self::Layers => LAYER_RECORD_1_0,
            Self::Links => LINK_RECORD_1_0,
            Self::Tags => TAG_RECORD_1_0,
            _ => self.record_size(),
        }
    }

    /// Whether the stride is fixed by the kind; the records of the other kinds can grow in a newer minor version.
    const fn has_fixed_stride(self) -> bool {
        matches!(
            self,
            Self::Commands
                | Self::StringBytes
                | Self::PathVerbs
                | Self::PathPoints
                | Self::Dashes
                | Self::Elements
                | Self::Bounds
                | Self::RunText
                | Self::ContentBytes
        )
    }
}

/// A section as an array of records; an absent section is an empty array.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Section<'a> {
    pub(crate) kind: SectionKind,
    pub(crate) present: bool,
    /// The absolute offset of the array header.
    pub(crate) offset: u64,
    pub(crate) count: u32,
    pub(crate) stride: u32,
    /// The bytes of the records.
    pub(crate) records: &'a [u8],
    pub(crate) minor: u16,
}

impl<'a> Section<'a> {
    const fn absent(kind: SectionKind, minor: u16) -> Self {
        Self {
            kind,
            present: false,
            offset: 0,
            count: 0,
            stride: kind.record_size(),
            records: &[],
            minor,
        }
    }

    pub(crate) const fn place(&self) -> Place {
        Place::Section(self.kind)
    }

    /// The error for an array that is inconsistent as a whole.
    pub(crate) const fn malformed(&self, what: &'static str) -> Error {
        Error::new(ErrorKind::Decode, self.place(), self.offset, what)
    }

    /// The absolute offset of a record.
    pub(crate) fn record_offset(&self, index: u32) -> u64 {
        self.offset
            .saturating_add(ARRAY_HEADER_LENGTH)
            .saturating_add(u64::from(index).saturating_mul(u64::from(self.stride)))
    }

    /// The record with an index below `count`.
    pub(crate) fn record(&self, index: u32) -> Result<Reader<'a>, Error> {
        let bytes = usize::try_from(index)
            .ok()
            .zip(usize::try_from(self.stride).ok())
            .and_then(|(index, stride)| {
                let start = index.checked_mul(stride)?;
                self.records.get(start..start.checked_add(stride)?)
            })
            .ok_or_else(|| self.malformed("a record lies outside its section"))?;
        Ok(Reader::new(
            bytes,
            self.record_offset(index),
            self.minor,
            self.place(),
        ))
    }

    /// Every record in order.
    pub(crate) fn iter(self) -> impl Iterator<Item = Result<Reader<'a>, Error>> {
        (0..self.count).map(move |index| self.record(index))
    }
}

/// What the section table and an array header say about one section.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct SectionInfo {
    /// The kind.
    pub kind: SectionKind,
    /// The number of records.
    pub count: u32,
    /// The bytes of one record.
    pub stride: u32,
}

/// The validated layout of a file.
#[derive(Debug)]
pub(crate) struct Layout<'a> {
    pub(crate) minor: u16,
    sections: [Option<Section<'a>>; SECTION_KINDS],
}

fn slot(kind: SectionKind) -> usize {
    usize::from(kind.value()).saturating_sub(1)
}

impl<'a> Layout<'a> {
    /// The section of a kind, empty when the file has none.
    pub(crate) fn section(&self, kind: SectionKind) -> Section<'a> {
        self.sections
            .get(slot(kind))
            .copied()
            .flatten()
            .unwrap_or(Section::absent(kind, self.minor))
    }

    pub(crate) fn count(&self, kind: SectionKind) -> u32 {
        self.section(kind).count
    }

    /// The sections of the file in kind order.
    pub(crate) fn infos(&self) -> [Option<SectionInfo>; SECTION_KINDS] {
        self.sections.map(|section| {
            section.map(|section| SectionInfo {
                kind: section.kind,
                count: section.count,
                stride: section.stride,
            })
        })
    }

    /// Checks sections 2.1 to 2.4, the appended fields and the count limits, in the order of section 9.1.
    pub(crate) fn read(bytes: &'a [u8], limits: &DecodeLimits) -> Result<Self, Error> {
        let version = Reader::new(bytes, 0, 0, Place::File);
        if bytes.first_chunk::<4>() != Some(b"PSDL") {
            return Err(version.malformed(0, "the data does not start with the magic PSDL"));
        }
        if bytes.len() < HEADER_LENGTH {
            return Err(version.malformed(bytes.len(), "the data ends inside the PSDL file header"));
        }
        if version.u16(4)? != MAJOR {
            return Err(Error::new(
                ErrorKind::UnsupportedVersion,
                Place::File,
                4,
                "the PSDL major version is not 1",
            ));
        }
        let minor = version.u16(6)?;
        let header = Reader::new(bytes, 0, minor, Place::File);
        if header.u32(8)? != 0 {
            return Err(header.unknown(8, "a header flag that is not defined is set"));
        }

        let entry_count = header.u32(12)?;
        let table_end = usize::try_from(entry_count)
            .ok()
            .and_then(|count| count.checked_mul(ENTRY_LENGTH))
            .and_then(|length| length.checked_add(HEADER_LENGTH))
            .filter(|end| *end <= bytes.len())
            .ok_or_else(|| {
                header.malformed(12, "the section table runs past the end of the file")
            })?;
        if entry_count == 0 {
            return Err(header.malformed(12, "the file has no sections"));
        }
        let table = Table {
            bytes: bytes
                .get(HEADER_LENGTH..table_end)
                .ok_or_else(|| header.malformed(12, "the section table is outside the file"))?,
            minor,
        };

        let mut layout = Self {
            minor,
            sections: [None; SECTION_KINDS],
        };
        table.check_kinds()?;
        table.check_extents(bytes, table_end)?;
        for entry in table.iter() {
            let kind = entry.u32(0)?;
            let required = entry.u32(4)? & 1 != 0;
            let Some(known) = u8::try_from(kind).ok().and_then(SectionKind::from_wire) else {
                if required {
                    return Err(Error::new(
                        ErrorKind::Unsupported,
                        entry.place(),
                        entry.position(0),
                        "the section kind is unknown and its required bit is set",
                    ));
                }
                continue;
            };
            if required != known.is_required() {
                return Err(entry.malformed(
                    4,
                    "the required bit of the section is not the one the format gives its kind",
                ));
            }
            let section = read_array_header(bytes, &entry, known, minor)?;
            if let Some(place) = layout.sections.get_mut(slot(known)) {
                *place = Some(section);
            }
        }
        if !layout.section(SectionKind::Page).present {
            return Err(header.malformed(HEADER_LENGTH, "the file has no PAGE section"));
        }
        layout.check_appended_fields()?;
        layout.check_limits(limits)?;
        Ok(layout)
    }

    /// The bytes of a record beyond the fields this decoder knows must be 0 (section 11, FR-NAT-075).
    fn check_appended_fields(&self) -> Result<(), Error> {
        for kind in SectionKind::all().filter(|kind| kind.is_required()) {
            let section = self.section(kind);
            let Ok(known) = usize::try_from(kind.record_size()) else {
                continue;
            };
            if section.stride <= kind.record_size() {
                continue;
            }
            for record in section.iter() {
                let record = record?;
                let appended = usize::try_from(section.stride)
                    .unwrap_or(usize::MAX)
                    .saturating_sub(known);
                if let Some(at) = first_non_zero(record.slice(known, appended)?) {
                    return Err(Error::new(
                        ErrorKind::Unsupported,
                        section.place(),
                        record.position(known.saturating_add(at)),
                        "a field that a newer minor version appended to the record is not 0",
                    ));
                }
            }
        }
        Ok(())
    }

    fn check_limits(&self, limits: &DecodeLimits) -> Result<(), Error> {
        const RESOURCES: [SectionKind; 8] = [
            SectionKind::Paths,
            SectionKind::Paints,
            SectionKind::Strokes,
            SectionKind::Images,
            SectionKind::GlyphRuns,
            SectionKind::SubLists,
            SectionKind::Links,
            SectionKind::Tags,
        ];
        for kind in RESOURCES {
            check_count(
                &self.section(kind),
                limits.max_resources_per_kind,
                "max_display_list_resources_per_kind",
            )?;
        }
        check_count(
            &self.section(SectionKind::PathPoints),
            limits.max_path_points,
            "max_display_list_path_points",
        )
    }
}

fn check_count(section: &Section<'_>, allowed: u32, token: &'static str) -> Result<(), Error> {
    if section.count <= allowed {
        return Ok(());
    }
    Err(Error::over_limit(
        section.place(),
        section.offset,
        "the section has too many records",
        LimitInfo {
            token,
            requested: u64::from(section.count),
            allowed: u64::from(allowed),
        },
    ))
}

/// The section table.
struct Table<'a> {
    bytes: &'a [u8],
    minor: u16,
}

impl<'a> Table<'a> {
    fn iter(&self) -> impl Iterator<Item = Reader<'a>> {
        let minor = self.minor;
        let offsets = (16_u64..).step_by(ENTRY_LENGTH);
        self.bytes
            .as_chunks::<ENTRY_LENGTH>()
            .0
            .iter()
            .zip(offsets)
            .zip(0_u32..)
            .map(move |((bytes, offset), index)| {
                Reader::new(bytes, offset, minor, Place::Entry(index))
            })
    }

    /// Rules 3 and 5 of section 2.3: no undefined flag, and strictly ascending kinds.
    fn check_kinds(&self) -> Result<(), Error> {
        for entry in self.iter() {
            if entry.u32(4)? & !1 != 0 {
                return Err(entry.unknown(4, "a section flag that is not defined is set"));
            }
        }
        let mut previous = None;
        for entry in self.iter() {
            let kind = entry.u32(0)?;
            if previous.is_some_and(|previous| kind <= previous) {
                return Err(entry.malformed(0, "the section kinds are not strictly ascending"));
            }
            previous = Some(kind);
        }
        Ok(())
    }

    /// Rules 6 to 8 of section 2.3: the sections follow the table and one another, each padded with zeros to a multiple
    /// of 8, and the file ends with the last one. So every offset is aligned and no two sections overlap.
    fn check_extents(&self, bytes: &[u8], table_end: usize) -> Result<(), Error> {
        let mut expected = table_end;
        for entry in self.iter() {
            let offset = entry.u64(8)?;
            if offset % 8 != 0 {
                return Err(entry.malformed(8, "the section offset is not a multiple of 8"));
            }
            if usize::try_from(offset) != Ok(expected) {
                return Err(entry.malformed(
                    8,
                    "the section does not start where the previous one ends, so it overlaps or leaves a gap",
                ));
            }
            let end = usize::try_from(entry.u64(16)?)
                .ok()
                .and_then(|length| expected.checked_add(length))
                .filter(|end| *end <= bytes.len())
                .ok_or_else(|| entry.malformed(16, "the section runs past the end of the file"))?;
            let aligned = end
                .checked_next_multiple_of(8)
                .filter(|aligned| *aligned <= bytes.len())
                .ok_or_else(|| {
                    entry.malformed(16, "the file ends inside the padding after the section")
                })?;
            let padding = Reader::new(bytes, 0, self.minor, entry.place());
            padding.zero(
                end,
                aligned.saturating_sub(end),
                "a padding byte after the section is not 0",
            )?;
            expected = aligned;
        }
        if expected == bytes.len() {
            Ok(())
        } else {
            Err(Reader::new(bytes, 0, self.minor, Place::File)
                .malformed(expected, "the file has bytes after its last section"))
        }
    }
}

/// Reads the array header of a section whose extent has been checked (section 2.4).
fn read_array_header<'a>(
    bytes: &'a [u8],
    entry: &Reader<'_>,
    kind: SectionKind,
    minor: u16,
) -> Result<Section<'a>, Error> {
    let offset = entry.u64(8)?;
    let length = entry.u64(16)?;
    let body = usize::try_from(offset)
        .ok()
        .zip(usize::try_from(length).ok())
        .and_then(|(start, length)| bytes.get(start..start.checked_add(length)?))
        .ok_or_else(|| entry.malformed(16, "the section runs past the end of the file"))?;
    let header = Reader::new(body, offset, minor, Place::Section(kind));
    if length < ARRAY_HEADER_LENGTH {
        return Err(header.malformed(0, "the section is shorter than its array header"));
    }
    let count = header.u32(0)?;
    let stride = header.u32(4)?;
    let known = kind.record_size();
    if kind.has_fixed_stride() {
        if stride != known {
            return Err(header.malformed(4, "the stride is not the fixed stride of the section"));
        }
    } else if stride < kind.first_record_size() || stride % 4 != 0 {
        return Err(header.malformed(
            4,
            "the stride is below the record size or not a multiple of 4",
        ));
    }
    // A size that a 64-bit signed length cannot hold is a limit error on every target (FR-NAT-241).
    let expected = u64::from(count)
        .checked_mul(u64::from(stride))
        .and_then(|size| size.checked_add(ARRAY_HEADER_LENGTH))
        .filter(|size| i64::try_from(*size).is_ok())
        .ok_or_else(|| {
            Error::new(
                ErrorKind::Limit,
                Place::Section(kind),
                offset,
                "the size count * stride of the section overflows",
            )
        })?;
    if expected != length {
        return Err(header.malformed(
            0,
            "the count and stride do not give the length of the section",
        ));
    }
    let records = body.get(8..).unwrap_or_default();
    Ok(Section {
        kind,
        present: true,
        offset,
        count,
        stride,
        records,
        minor,
    })
}
