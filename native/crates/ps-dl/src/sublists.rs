//! `PAGE`, `SUBLISTS` and the sub-list graph (docs/formats/psdl.md sections 5.1, 5.2 and 9.3).

use crate::DecodeLimits;
use crate::alloc::Memory;
use crate::error::{Error, ErrorKind, LimitInfo};
use crate::header::{Layout, SectionKind};
use crate::model::{Page, Range, StreamRange};
use crate::reader::Reader;
use crate::strings::Strings;

pub(crate) fn read_page(
    layout: &Layout<'_>,
    limits: &DecodeLimits,
    strings: &mut Strings<'_>,
) -> Result<Page, Error> {
    const SIZE: &str = "the page size is not a finite number of at least 0";
    let section = layout.section(SectionKind::Page);
    if section.count != 1 {
        return Err(section.malformed("the PAGE section does not have exactly 1 record"));
    }
    let record = section.record(0)?;
    let background = if record.flag(24)? {
        Some(record.color(8, "the page background is not finite")?)
    } else {
        record.zero(8, 16, "the background of a page without one is not 0")?;
        None
    };
    record.zero(26, 2, "a reserved field is not 0")?;
    record.zero(52, 4, "a reserved field is not 0")?;
    strings.required(&record, 32)?;
    strings.optional(&record, 36)?;
    strings.optional(&record, 40)?;
    let count = record.u32(48)?;
    if count > layout.count(SectionKind::Commands) {
        return Err(record.malformed(48, "the page stream runs past the end of COMMANDS"));
    }
    Ok(Page {
        width: record.non_negative(0, SIZE)?,
        height: record.non_negative(4, SIZE)?,
        background,
        kind: record.member(25)?,
        index: record.int31(28)?,
        stream: StreamRange {
            bytes: Range { first: 0, count },
            commands: command_count(&record, 44, limits)?,
        },
    })
}

pub(crate) fn read_sub_lists(
    layout: &Layout<'_>,
    limits: &DecodeLimits,
    page: &Page,
    memory: &mut Memory,
) -> Result<Vec<StreamRange>, Error> {
    let section = layout.section(SectionKind::SubLists);
    let commands = layout.section(SectionKind::Commands);
    let mut cursor = page.stream.bytes.count;
    let mut streams = memory.vec(section.count, &section)?;
    for record in section.iter() {
        let record = record?;
        let first = record.u32(0)?;
        if first != cursor {
            return Err(
                record.malformed(0, "the stream does not start where the previous one ends")
            );
        }
        let count = record.u32(8)?;
        cursor = first
            .checked_add(count)
            .filter(|end| *end <= commands.count)
            .ok_or_else(|| record.malformed(8, "the stream runs past the end of COMMANDS"))?;
        streams.push(StreamRange {
            bytes: Range { first, count },
            commands: command_count(&record, 4, limits)?,
        });
    }
    if cursor == commands.count {
        Ok(streams)
    } else {
        Err(commands.malformed("the command streams do not cover the whole section"))
    }
}

fn command_count(record: &Reader<'_>, at: usize, limits: &DecodeLimits) -> Result<u32, Error> {
    let count = record.u32(at)?;
    if count <= limits.max_commands {
        return Ok(count);
    }
    Err(Error::over_limit(
        record.place(),
        record.position(at),
        "the stream has too many commands",
        LimitInfo {
            token: "max_display_list_commands",
            requested: u64::from(count),
            allowed: u64::from(limits.max_commands),
        },
    ))
}

/// A node of the reference graph.
#[derive(Debug, Clone, Copy)]
pub(crate) enum Node {
    SubList(u32),
    Paint(u32),
    Image(u32),
}

#[derive(Debug, Clone, Copy)]
struct Edge {
    from: u32,
    to: u32,
}

/// The references between sub-lists, paints and images. The page is not a node: nothing refers to it.
#[derive(Debug)]
pub(crate) struct Graph {
    sub_lists: u32,
    paints: u32,
    images: u32,
    edges: Vec<Edge>,
}

impl Graph {
    pub(crate) fn new(layout: &Layout<'_>) -> Self {
        Self {
            sub_lists: layout.count(SectionKind::SubLists),
            paints: layout.count(SectionKind::Paints),
            images: layout.count(SectionKind::Images),
            edges: Vec::new(),
        }
    }

    const fn id(&self, node: Node) -> u32 {
        match node {
            Node::SubList(index) => index,
            Node::Paint(index) => self.sub_lists.saturating_add(index),
            Node::Image(index) => self
                .sub_lists
                .saturating_add(self.paints)
                .saturating_add(index),
        }
    }

    /// Adds a reference that `record` makes.
    pub(crate) fn add(
        &mut self,
        from: Node,
        to: Node,
        memory: &mut Memory,
        record: &Reader<'_>,
    ) -> Result<(), Error> {
        let edge = Edge {
            from: self.id(from),
            to: self.id(to),
        };
        memory.push(&mut self.edges, edge, record.place(), record.position(0))
    }

    /// Rejects a cycle and a nesting above the limit. A node is finished when every node it refers to is, so the nodes that
    /// are never finished are those on a cycle or above one; no recursion and no revisit, whatever the graph.
    pub(crate) fn check(
        mut self,
        layout: &Layout<'_>,
        limits: &DecodeLimits,
        memory: &mut Memory,
    ) -> Result<(), Error> {
        if self.edges.is_empty() {
            return Ok(());
        }
        let section = layout.section(SectionKind::SubLists);
        let nodes = self.id(Node::Image(self.images));
        let mut open: Vec<u32> = memory.filled(nodes, 0, &section)?;
        let mut depths: Vec<u32> = memory.filled(nodes, 0, &section)?;
        let mut finished: Vec<u32> = memory.vec(nodes, &section)?;
        for edge in &self.edges {
            if let Some(open) = entry(&mut open, edge.from) {
                *open = open.saturating_add(1);
            }
        }
        self.edges.sort_unstable_by_key(|edge| edge.to);
        finished.extend(
            open.iter()
                .zip(0_u32..)
                .filter_map(|(open, node)| (*open == 0).then_some(node)),
        );

        let mut cursor = 0_usize;
        while let Some(node) = finished.get(cursor).copied() {
            cursor = cursor.saturating_add(1);
            let mut depth = entry(&mut depths, node).map_or(0, |depth| *depth);
            if node < self.sub_lists {
                depth = depth.saturating_add(1);
                if depth > limits.max_sub_list_depth {
                    return Err(Error::over_limit(
                        section.place(),
                        section.record_offset(node),
                        "the sub-lists are nested too deep",
                        LimitInfo {
                            token: "max_sub_list_depth",
                            requested: u64::from(depth),
                            allowed: u64::from(limits.max_sub_list_depth),
                        },
                    ));
                }
            }
            let first = self.edges.partition_point(|edge| edge.to < node);
            let users = self.edges.get(first..).unwrap_or_default();
            for edge in users.iter().take_while(|edge| edge.to == node) {
                if let Some(user) = entry(&mut depths, edge.from) {
                    *user = depth.max(*user);
                }
                if let Some(open) = entry(&mut open, edge.from) {
                    *open = open.saturating_sub(1);
                    if *open == 0 {
                        finished.push(edge.from);
                    }
                }
            }
        }
        match open.iter().zip(0_u32..).find(|(open, _)| **open != 0) {
            Some((_, node)) => Err(self.cycle(node, layout)),
            None => Ok(()),
        }
    }

    fn cycle(&self, node: u32, layout: &Layout<'_>) -> Error {
        let paints = self.id(Node::Paint(0));
        let images = self.id(Node::Image(0));
        let (kind, index) = if node < paints {
            (SectionKind::SubLists, node)
        } else if node < images {
            (SectionKind::Paints, node.saturating_sub(paints))
        } else {
            (SectionKind::Images, node.saturating_sub(images))
        };
        let section = layout.section(kind);
        Error::new(
            ErrorKind::Decode,
            section.place(),
            section.record_offset(index),
            "the references between sub-lists, paints and images form a cycle",
        )
    }
}

fn entry(values: &mut [u32], node: u32) -> Option<&mut u32> {
    values.get_mut(usize::try_from(node).ok()?)
}
