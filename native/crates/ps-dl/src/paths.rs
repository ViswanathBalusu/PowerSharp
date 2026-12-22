//! `PATHS`, `GLYPH_OUTLINES`, `PATH_VERBS` and `PATH_POINTS` (docs/formats/psdl.md sections 5.4 and 5.8).

use crate::alloc::Memory;
use crate::error::Error;
use crate::header::{Layout, Section, SectionKind};
use crate::model::{GlyphOutline, Path, Point, Range, Verb};
use crate::reader::{Reader, WireEnum};

/// Checks that the ranges of consecutive records tile an array (section 3.2).
#[derive(Debug)]
pub(crate) struct Tiling<'a> {
    array: Section<'a>,
    cursor: u32,
}

impl<'a> Tiling<'a> {
    pub(crate) const fn new(array: Section<'a>) -> Self {
        Self { array, cursor: 0 }
    }

    /// The range whose first and count fields are at `at` and `at + 4`.
    pub(crate) fn next(&mut self, record: &Reader<'_>, at: usize) -> Result<Range, Error> {
        let first = record.u32(at)?;
        if first != self.cursor {
            return Err(
                record.malformed(at, "the range does not start where the previous one ends")
            );
        }
        let count_at = at.saturating_add(4);
        let count = record.u32(count_at)?;
        self.cursor = first
            .checked_add(count)
            .filter(|end| *end <= self.array.count)
            .ok_or_else(|| {
                record.malformed(count_at, "the range runs past the end of its array")
            })?;
        Ok(Range { first, count })
    }

    pub(crate) fn finish(&self) -> Result<(), Error> {
        if self.cursor == self.array.count {
            Ok(())
        } else {
            Err(self
                .array
                .malformed("the ranges of the records do not cover the whole array"))
        }
    }
}

/// The path data of a file.
pub(crate) struct Geometry {
    pub(crate) paths: Vec<Path>,
    pub(crate) outlines: Vec<GlyphOutline>,
    pub(crate) verbs: Vec<Verb>,
    pub(crate) points: Vec<Point>,
}

pub(crate) fn read(layout: &Layout<'_>, memory: &mut Memory) -> Result<Geometry, Error> {
    let path_section = layout.section(SectionKind::Paths);
    let outline_section = layout.section(SectionKind::GlyphOutlines);
    let verb_section = layout.section(SectionKind::PathVerbs);
    let point_section = layout.section(SectionKind::PathPoints);

    let mut points = memory.vec(point_section.count, &point_section)?;
    for record in point_section.iter() {
        points.push(record?.point(0, "a path point is not finite")?);
    }
    let mut verbs = memory.vec(verb_section.count, &verb_section)?;
    for record in verb_section.iter() {
        let record = record?;
        verbs.push(
            Verb::from_wire(record.u8(0)?)
                .ok_or_else(|| record.malformed(0, "the path verb is not defined"))?,
        );
    }

    let mut verb_tiling = Tiling::new(verb_section);
    let mut point_tiling = Tiling::new(point_section);
    let mut path = |record: &Reader<'_>, at: usize| {
        let points_at = at.saturating_add(8);
        let path = Path {
            verbs: verb_tiling.next(record, at)?,
            points: point_tiling.next(record, points_at)?,
        };
        check_verbs(
            &verbs,
            &path,
            &verb_section,
            record,
            points_at.saturating_add(4),
        )?;
        Ok::<_, Error>(path)
    };

    let mut paths = memory.vec(path_section.count, &path_section)?;
    for record in path_section.iter() {
        paths.push(path(&record?, 0)?);
    }
    let mut outlines = memory.vec(outline_section.count, &outline_section)?;
    for record in outline_section.iter() {
        let record = record?;
        let flags = record.u32(0)?;
        if flags > 1 {
            return Err(record.unknown(0, "a glyph outline flag that is not defined is set"));
        }
        record.zero(20, 4, "a reserved field is not 0")?;
        outlines.push(if flags == 1 {
            GlyphOutline::Embedded(path(&record, 4)?)
        } else {
            record.zero(
                4,
                16,
                "a range of a glyph outline that is not embedded is not 0",
            )?;
            GlyphOutline::Requested
        });
    }
    verb_tiling.finish()?;
    point_tiling.finish()?;
    Ok(Geometry {
        paths,
        outlines,
        verbs,
        points,
    })
}

/// Checks that a verb sequence is canonical (FR-DLS-022) and consumes exactly the points of its range.
fn check_verbs(
    verbs: &[Verb],
    path: &Path,
    section: &Section<'_>,
    record: &Reader<'_>,
    point_count_at: usize,
) -> Result<(), Error> {
    #[derive(PartialEq)]
    enum State {
        Closed,
        Moved,
        Drawn,
    }
    let malformed = |index: u32, what| match section.record(index) {
        Ok(verb) => verb.malformed(0, what),
        Err(error) => error,
    };
    let mut state = State::Closed;
    let mut consumed = 0_u64;
    for (verb, index) in path.verbs.of(verbs).iter().zip(path.verbs.first..) {
        let (points, next) = match verb {
            Verb::MoveTo if state == State::Moved => {
                return Err(malformed(index, "a MoveTo follows a MoveTo"));
            }
            Verb::MoveTo => (1, State::Moved),
            _ if state == State::Closed => {
                return Err(malformed(index, "a subpath does not start with a MoveTo"));
            }
            Verb::LineTo => (1, State::Drawn),
            Verb::QuadTo => (2, State::Drawn),
            Verb::CubicTo => (3, State::Drawn),
            Verb::Close => (0, State::Closed),
        };
        state = next;
        consumed = consumed.saturating_add(points);
    }
    if state == State::Moved {
        return Err(record.malformed(
            point_count_at.saturating_sub(8),
            "the path ends with a MoveTo",
        ));
    }
    if consumed == u64::from(path.points.count) {
        Ok(())
    } else {
        Err(record.malformed(
            point_count_at,
            "the points of the path are not the points that its verbs consume",
        ))
    }
}
