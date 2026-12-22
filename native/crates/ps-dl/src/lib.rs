//! The display-list decoder of the PowerSharp rendering core: PSDL major version 1 (docs/formats/psdl.md, spec 26 section 6).
//!
//! [`decode`] turns the bytes that the managed encoder writes into a [`DisplayList`]. The input is hostile: every offset,
//! length, count, index and value is checked before it is used, sizes are computed with checked arithmetic, every buffer is
//! bounded by the length of the input and allocated fallibly, and a violation is an [`Error`] with its class, section,
//! command index and byte offset. The decoder never panics and has no `unsafe` code.

mod alloc;
mod annotations;
mod commands;
mod dump;
mod error;
mod features;
mod glyphs;
mod header;
mod images;
mod layers;
mod model;
mod paints;
mod paths;
mod reader;
mod segments;
mod strings;
mod strokes;
mod sublists;
mod validate;

pub use commands::{Command, Commands, Opcode};
pub use dump::Dump;
pub use error::{Error, ErrorKind, LimitInfo, Place, Stream};
pub use features::FeatureSet;
pub use header::{KNOWN_MINOR, MAJOR, SECTION_KINDS, SectionInfo, SectionKind};
pub use model::*;
pub use segments::Segments;

use alloc::Memory;
use header::Layout;
use strings::Strings;
use sublists::Graph;

/// The limits of docs/formats/psdl.md section 9.4 and the memory a decode may use.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct DecodeLimits {
    /// Commands of the page and of each sub-list.
    pub max_commands: u32,
    /// Points of all paths and glyph outlines.
    pub max_path_points: u32,
    /// Entries of each resource table.
    pub max_resources_per_kind: u32,
    /// Levels of sub-list references.
    pub max_sub_list_depth: u32,
    /// Bytes of the memory budget that are in use before the decode.
    pub memory_used_bytes: u64,
    /// The memory budget.
    pub memory_budget_bytes: u64,
}

impl Default for DecodeLimits {
    /// The display-list limits of the `Server` preset of chapter 05, which the managed decoder uses by default, and no
    /// memory budget.
    fn default() -> Self {
        Self {
            max_commands: 1_000_000,
            max_path_points: 10_000_000,
            max_resources_per_kind: 100_000,
            max_sub_list_depth: 32,
            memory_used_bytes: 0,
            memory_budget_bytes: u64::MAX,
        }
    }
}

/// Decodes a display list.
///
/// # Errors
///
/// The first violation found, in the order of docs/formats/psdl.md section 9.1.
pub fn decode(bytes: &[u8], limits: &DecodeLimits) -> Result<DisplayList, Error> {
    let layout = Layout::read(bytes, limits)?;
    let mut memory = Memory::new(limits.memory_used_bytes, limits.memory_budget_bytes);
    let mut features = FeatureSet::default();
    let mut graph = Graph::new(&layout);

    let mut strings = Strings::read(&layout, &mut memory)?;
    let page = sublists::read_page(&layout, limits, &mut strings)?;
    let sub_lists = sublists::read_sub_lists(&layout, limits, &page, &mut memory)?;
    let geometry = paths::read(&layout, &mut memory)?;
    let (strokes, dashes) = strokes::read(&layout, &mut memory)?;
    let (paints, stops) = paints::read(&layout, &mut memory, &mut graph, &mut features)?;
    let images = images::read(&layout, &mut memory, &mut graph)?;
    let (glyph_runs, glyphs) = glyphs::read(&layout, &mut memory)?;
    let masks = layers::read_masks(&layout, &mut memory, &mut features)?;
    let effects = layers::read_effects(&layout, &mut memory, &mut features)?;
    let layers = layers::read_layers(&layout, &mut memory, &mut features)?;
    annotations::check(&layout, &mut strings)?;
    strings.finish(&mut memory)?;

    let counts = TableCounts {
        paths: layout.count(SectionKind::Paths),
        paints: layout.count(SectionKind::Paints),
        strokes: layout.count(SectionKind::Strokes),
        images: layout.count(SectionKind::Images),
        glyph_runs: layout.count(SectionKind::GlyphRuns),
        sub_lists: layout.count(SectionKind::SubLists),
        layers: layout.count(SectionKind::Layers),
        links: layout.count(SectionKind::Links),
        tags: layout.count(SectionKind::Tags),
        elements: layout.count(SectionKind::Elements),
    };
    let mut list = DisplayList {
        minor: layout.minor,
        sections: layout.infos(),
        page,
        commands: Vec::new(),
        sub_lists,
        paths: geometry.paths,
        verbs: geometry.verbs,
        points: geometry.points,
        strokes,
        dashes,
        paints,
        stops,
        images,
        outlines: geometry.outlines,
        glyph_runs,
        glyphs,
        layers,
        effects,
        masks,
        counts,
        features,
    };
    validate::streams(&layout, &mut list, &mut memory, &mut graph)?;
    graph.check(&layout, limits, &mut memory)?;

    let commands = layout.section(SectionKind::Commands);
    list.commands = memory.vec(commands.count, &commands)?;
    list.commands.extend_from_slice(commands.records);
    Ok(list)
}
