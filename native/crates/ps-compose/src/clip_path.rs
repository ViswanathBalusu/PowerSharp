//! The paths that clips are made of.

use core::array;

use ps_dl::Segments;
use ps_geom::path::{Point, Segment};

/// A path of the list, or the parallelogram of a vector image, which is in no list.
#[derive(Debug, Clone)]
pub(crate) enum ClipPath<'a> {
    List(Segments<'a>),
    Quad(array::IntoIter<Segment, 5>),
}

impl ClipPath<'_> {
    pub(crate) fn quad([a, b, c, d]: [Point; 4]) -> Self {
        let segments = [
            Segment::MoveTo(a),
            Segment::LineTo(b),
            Segment::LineTo(c),
            Segment::LineTo(d),
            Segment::Close,
        ];
        Self::Quad(segments.into_iter())
    }
}

impl Iterator for ClipPath<'_> {
    type Item = Segment;

    fn next(&mut self) -> Option<Segment> {
        match self {
            Self::List(segments) => segments.next(),
            Self::Quad(segments) => segments.next(),
        }
    }
}
