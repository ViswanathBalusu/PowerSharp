//! Paths as the segments of `ps-geom`.

use ps_geom::path::Segment;

use crate::model::{DisplayList, Path, Point, Verb};

/// The segments of a path. A verb without all its points, which the decoder does not let through, ends them.
#[derive(Debug, Clone, Copy)]
pub struct Segments<'a> {
    verbs: &'a [Verb],
    points: &'a [Point],
}

impl<'a> Segments<'a> {
    /// The segments of verbs with the points that they consume.
    #[must_use]
    pub const fn new(verbs: &'a [Verb], points: &'a [Point]) -> Self {
        Self { verbs, points }
    }

    fn take<const N: usize>(&mut self) -> Option<[Point; N]> {
        let (points, rest) = self.points.split_first_chunk()?;
        self.points = rest;
        Some(*points)
    }
}

impl Iterator for Segments<'_> {
    type Item = Segment;

    fn next(&mut self) -> Option<Segment> {
        let (verb, rest) = self.verbs.split_first()?;
        self.verbs = rest;
        let segment = match verb {
            Verb::MoveTo => self.take().map(|[end]| Segment::MoveTo(end)),
            Verb::LineTo => self.take().map(|[end]| Segment::LineTo(end)),
            Verb::QuadTo => self.take().map(|[p1, end]| Segment::QuadTo(p1, end)),
            Verb::CubicTo => self
                .take()
                .map(|[p1, p2, end]| Segment::CubicTo(p1, p2, end)),
            Verb::Close => Some(Segment::Close),
        };
        if segment.is_none() {
            self.verbs = &[];
        }
        segment
    }
}

impl DisplayList {
    /// The segments of a path of this list.
    #[must_use]
    pub fn segments(&self, path: &Path) -> Segments<'_> {
        Segments::new(path.verbs.of(&self.verbs), path.points.of(&self.points))
    }
}
