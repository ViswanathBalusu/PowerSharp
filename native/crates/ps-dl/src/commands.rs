//! The commands and their payloads (docs/formats/psdl.md section 6.1).
//!
//! A stream stays in the compact form of the file, 1 to 50 bytes per command. One function decodes a command: the decoder
//! runs it over every stream, and [`Commands`] runs it again when the stream is drawn.

use crate::error::{Error, Place, Stream};
use crate::model::{
    ArtifactKind, DisplayList, FillRule, ImageInterpolation, Matrix, Rect, StreamRange, TableCounts,
};
use crate::reader::{Reader, WireEnum, wire_enum};

wire_enum! {
    /// The opcodes.
    Opcode {
        PushTransform = 1,
        PopTransform = 2,
        PushClip = 3,
        PushClipGlyphs = 4,
        PopClip = 5,
        PushLayer = 6,
        PopLayer = 7,
        FillPath = 8,
        StrokePath = 9,
        DrawImage = 10,
        DrawGlyphRun = 11,
        DrawList = 12,
        BeginTag = 13,
        EndTag = 14,
        BeginArtifact = 15,
        EndArtifact = 16,
        Link = 17,
        BeginElement = 18,
        EndElement = 19,
    }
}

impl Opcode {
    /// The name in docs/formats/psdl.md.
    #[must_use]
    pub const fn name(self) -> &'static str {
        match self {
            Self::PushTransform => "PushTransform",
            Self::PopTransform => "PopTransform",
            Self::PushClip => "PushClip",
            Self::PushClipGlyphs => "PushClipGlyphs",
            Self::PopClip => "PopClip",
            Self::PushLayer => "PushLayer",
            Self::PopLayer => "PopLayer",
            Self::FillPath => "FillPath",
            Self::StrokePath => "StrokePath",
            Self::DrawImage => "DrawImage",
            Self::DrawGlyphRun => "DrawGlyphRun",
            Self::DrawList => "DrawList",
            Self::BeginTag => "BeginTag",
            Self::EndTag => "EndTag",
            Self::BeginArtifact => "BeginArtifact",
            Self::EndArtifact => "EndArtifact",
            Self::Link => "Link",
            Self::BeginElement => "BeginElement",
            Self::EndElement => "EndElement",
        }
    }

    /// The payload length, which is fixed in major version 1.
    const fn payload_length(self) -> usize {
        match self {
            Self::PushTransform => 24,
            Self::PushClip => 6,
            Self::PushClipGlyphs | Self::PushLayer | Self::BeginTag | Self::BeginElement => 4,
            Self::FillPath => 9,
            Self::StrokePath => 12,
            Self::DrawImage => 49,
            Self::DrawGlyphRun => 16,
            Self::DrawList => 28,
            Self::BeginArtifact => 1,
            Self::Link => 8,
            Self::PopTransform
            | Self::PopClip
            | Self::PopLayer
            | Self::EndTag
            | Self::EndArtifact
            | Self::EndElement => 0,
        }
    }
}

/// A command. Every index names an entry of its table.
#[derive(Debug, Clone, Copy, PartialEq)]
#[allow(
    missing_docs,
    reason = "the fields are those of docs/formats/psdl.md section 6.1"
)]
pub enum Command {
    PushTransform(Matrix),
    PopTransform,
    PushClip {
        path: u32,
        rule: FillRule,
        antialias: bool,
    },
    PushClipGlyphs(u32),
    PopClip,
    PushLayer(u32),
    PopLayer,
    FillPath {
        path: u32,
        paint: u32,
        rule: FillRule,
    },
    StrokePath {
        path: u32,
        stroke: u32,
        paint: u32,
    },
    DrawImage {
        image: u32,
        transform: Matrix,
        source: Rect,
        opacity: f32,
        interpolation: ImageInterpolation,
    },
    DrawGlyphRun {
        run: u32,
        fill: Option<u32>,
        /// The stroke and its paint.
        stroke: Option<(u32, u32)>,
    },
    DrawList {
        sub_list: u32,
        transform: Matrix,
    },
    BeginTag(u32),
    EndTag,
    BeginArtifact(ArtifactKind),
    EndArtifact,
    Link {
        region: u32,
        link: u32,
    },
    BeginElement(u32),
    EndElement,
}

impl Command {
    /// The opcode.
    #[must_use]
    pub const fn opcode(&self) -> Opcode {
        match self {
            Self::PushTransform(_) => Opcode::PushTransform,
            Self::PopTransform => Opcode::PopTransform,
            Self::PushClip { .. } => Opcode::PushClip,
            Self::PushClipGlyphs(_) => Opcode::PushClipGlyphs,
            Self::PopClip => Opcode::PopClip,
            Self::PushLayer(_) => Opcode::PushLayer,
            Self::PopLayer => Opcode::PopLayer,
            Self::FillPath { .. } => Opcode::FillPath,
            Self::StrokePath { .. } => Opcode::StrokePath,
            Self::DrawImage { .. } => Opcode::DrawImage,
            Self::DrawGlyphRun { .. } => Opcode::DrawGlyphRun,
            Self::DrawList { .. } => Opcode::DrawList,
            Self::BeginTag(_) => Opcode::BeginTag,
            Self::EndTag => Opcode::EndTag,
            Self::BeginArtifact(_) => Opcode::BeginArtifact,
            Self::EndArtifact => Opcode::EndArtifact,
            Self::Link { .. } => Opcode::Link,
            Self::BeginElement(_) => Opcode::BeginElement,
            Self::EndElement => Opcode::EndElement,
        }
    }
}

/// Decodes the command at the start of `reader`, the rest of its stream, and returns it with its length in bytes.
pub(crate) fn read_command(
    reader: &Reader<'_>,
    counts: &TableCounts,
) -> Result<(Command, usize), Error> {
    let value = reader.u8(0)?;
    if value == 0 {
        return Err(reader.malformed(0, "opcode 0 is not a command"));
    }
    let opcode =
        Opcode::from_wire(value).ok_or_else(|| reader.unknown(0, "the opcode is not known"))?;
    let length = opcode.payload_length().saturating_add(1);
    if reader.slice(0, length).is_err() {
        return Err(reader.malformed(0, "the payload runs past the end of the stream"));
    }
    // The payload starts at 1, after the opcode.
    let command = match opcode {
        Opcode::PushTransform => {
            Command::PushTransform(reader.matrix(1, "the transform is not finite")?)
        }
        Opcode::PopTransform => Command::PopTransform,
        Opcode::PushClip => Command::PushClip {
            path: reader.index(1, counts.paths)?,
            rule: reader.member(5)?,
            antialias: reader.flag(6)?,
        },
        Opcode::PushClipGlyphs => Command::PushClipGlyphs(reader.index(1, counts.glyph_runs)?),
        Opcode::PopClip => Command::PopClip,
        Opcode::PushLayer => Command::PushLayer(reader.index(1, counts.layers)?),
        Opcode::PopLayer => Command::PopLayer,
        Opcode::FillPath => Command::FillPath {
            path: reader.index(1, counts.paths)?,
            paint: reader.index(5, counts.paints)?,
            rule: reader.member(9)?,
        },
        Opcode::StrokePath => Command::StrokePath {
            path: reader.index(1, counts.paths)?,
            stroke: reader.index(5, counts.strokes)?,
            paint: reader.index(9, counts.paints)?,
        },
        Opcode::DrawImage => Command::DrawImage {
            image: reader.index(1, counts.images)?,
            transform: reader.matrix(5, "the image matrix is not finite")?,
            source: reader
                .sized_rect(29, "the source rect is not finite or has a negative size")?,
            opacity: reader.unit(45, "the image opacity is not in [0, 1]")?,
            interpolation: reader.member(49)?,
        },
        Opcode::DrawGlyphRun => {
            let run = reader.index(1, counts.glyph_runs)?;
            let fill = reader.optional_index(5, counts.paints)?;
            let style = reader.optional_index(9, counts.strokes)?;
            let paint = reader.optional_index(13, counts.paints)?;
            if style.is_some() != paint.is_some() {
                return Err(
                    reader.malformed(9, "a glyph-run stroke has only one of style and paint")
                );
            }
            Command::DrawGlyphRun {
                run,
                fill,
                stroke: style.zip(paint),
            }
        }
        Opcode::DrawList => Command::DrawList {
            sub_list: reader.index(1, counts.sub_lists)?,
            transform: reader.matrix(5, "the sub-list matrix is not finite")?,
        },
        Opcode::BeginTag => Command::BeginTag(reader.index(1, counts.tags)?),
        Opcode::EndTag => Command::EndTag,
        Opcode::BeginArtifact => Command::BeginArtifact(reader.member(1)?),
        Opcode::EndArtifact => Command::EndArtifact,
        Opcode::Link => Command::Link {
            region: reader.index(1, counts.paths)?,
            link: reader.index(5, counts.links)?,
        },
        Opcode::BeginElement => Command::BeginElement(reader.index(1, counts.elements)?),
        Opcode::EndElement => Command::EndElement,
    };
    Ok((command, length))
}

/// The commands of a stream in order.
#[derive(Debug, Clone)]
pub struct Commands<'a> {
    rest: &'a [u8],
    counts: &'a TableCounts,
    minor: u16,
    stream: Stream,
}

impl<'a> Commands<'a> {
    pub(crate) fn new(list: &'a DisplayList, range: StreamRange, stream: Stream) -> Self {
        Self {
            rest: range.bytes.of(&list.commands),
            counts: &list.counts,
            minor: list.minor,
            stream,
        }
    }
}

impl Iterator for Commands<'_> {
    type Item = Command;

    fn next(&mut self) -> Option<Command> {
        if self.rest.is_empty() {
            return None;
        }
        let reader = Reader::new(self.rest, 0, self.minor, Place::Command(self.stream, 0));
        // The decoder ran the same function over the same bytes, so this does not fail.
        let (command, length) = read_command(&reader, self.counts).ok()?;
        self.rest = self.rest.get(length..)?;
        Some(command)
    }
}
