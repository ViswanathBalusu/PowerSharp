//! Dashes of a stroke (FR-DLS-013, FR-DLS-027, T26.06.03), as the managed `Dasher`, bit for bit.
//!
//! The lengths alternate between a dash and a gap, in the units of the path. The pattern starts again at each subpath, at the
//! offset modulo the length of the pattern. A dash goes on through the corners of the path, and on a closed subpath the last
//! one is joined with the first one when both reach the start point. A dash without a length is dropped, except on a subpath
//! that has no length itself.

use crate::budget::{Budget, BudgetError};
use crate::buffer::Buffer;
use crate::dash_clip::{self, DashClip};
use crate::matrix::Matrix;
use crate::path::Point;
use crate::stroke::LineCap;

/// The most dashes of one subpath; one that would have more is drawn solid.
const MAX_DASHES: f64 = 1_000_000.0;

/// The lengths of the dashes and gaps, and where the pattern starts.
#[derive(Debug, Clone, Copy)]
pub struct DashPattern<'a> {
    lengths: &'a [f32],
    period: f64,
    /// The offset modulo the period.
    phase: f64,
}

impl<'a> DashPattern<'a> {
    /// A pattern of an even number of lengths above 0 with a finite sum; `None` when there are no lengths, which means a solid
    /// stroke. A negative offset moves the pattern forward along the path.
    #[must_use]
    pub fn new(lengths: &'a [f32], offset: f32) -> Option<Self> {
        let period: f64 = lengths.iter().copied().map(f64::from).sum();
        if lengths.is_empty() || !(period > 0.0 && period.is_finite() && offset.is_finite()) {
            return None;
        }
        let mut phase = f64::from(offset) % period;
        if phase < 0.0 {
            phase += period;
        }
        if phase >= period {
            phase = 0.0;
        }
        Some(Self {
            lengths,
            period,
            phase,
        })
    }

    fn length(&self, index: usize) -> f64 {
        self.lengths.get(index).copied().map_or(0.0, f64::from)
    }

    /// The entry at the start of a subpath and what is left of it.
    fn start(&self) -> (usize, f64) {
        let mut rest = self.phase;
        for (index, length) in self.lengths.iter().copied().map(f64::from).enumerate() {
            if rest < length {
                return (index, length - rest);
            }
            rest -= length;
        }
        (0, self.length(0))
    }
}

/// A dash: a range of the points of [`Dashes`].
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct DashRun {
    first: usize,
    count: usize,
    /// Whether the dash is a whole closed subpath.
    pub is_closed: bool,
    /// Whether the dash starts where its open subpath does.
    pub starts_subpath: bool,
    /// Whether the dash ends where its open subpath does.
    pub ends_subpath: bool,
}

impl DashRun {
    /// The caps of the start, of the end and of a dash that is one point. Without caps on dashes only the ends of the subpath
    /// have the cap of the style.
    pub(crate) fn caps(&self, cap: LineCap, caps_on_dashes: bool) -> [LineCap; 3] {
        let has_cap = |ends: bool| !self.is_closed && (caps_on_dashes || ends);
        let (start, end) = (has_cap(self.starts_subpath), has_cap(self.ends_subpath));
        [start, end, self.is_closed || start || end]
            .map(|has| if has { cap } else { LineCap::Flat })
    }
}

/// The dashes of a path.
#[derive(Debug, Default)]
pub struct Dashes {
    points: Buffer<Point>,
    runs: Buffer<DashRun>,
    /// The first dash of a closed subpath while the last one, which goes on into it, is not known yet.
    head: Buffer<Point>,
}

impl Dashes {
    /// No dashes.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            points: Buffer::new(),
            runs: Buffer::new(),
            head: Buffer::new(),
        }
    }

    /// Frees the memory.
    pub fn release(&mut self, budget: &Budget) {
        self.points.release(budget);
        self.runs.release(budget);
        self.head.release(budget);
    }

    /// Removes the dashes.
    pub fn clear(&mut self) {
        self.points.clear();
        self.runs.clear();
        self.head.clear();
    }

    /// The dashes in the order of the path, each with its points.
    pub fn iter(&self) -> impl Iterator<Item = (&DashRun, &[Point])> {
        self.runs.iter().map(|run| {
            let points = self.points.get(run.first..).unwrap_or_default();
            (run, points.get(..run.count).unwrap_or(points))
        })
    }

    /// Maps every point.
    pub(crate) fn map(&mut self, matrix: &Matrix) {
        if !matrix.is_identity() {
            for point in self.points.iter_mut() {
                *point = matrix.map(*point);
            }
        }
    }

    /// Adds the dashes of a subpath, given as the points of its lines. Of a subpath with very many dashes those outside `clip` are
    /// left out; whether there were any.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator.
    pub fn add(
        &mut self,
        points: &[Point],
        is_closed: bool,
        pattern: &DashPattern<'_>,
        clip: Option<&DashClip>,
        budget: &Budget,
    ) -> Result<bool, BudgetError> {
        let lengths = lines(points, is_closed).map(|(from, to)| length(from, to));
        let (mut total, mut last_line) = (0.0, None);
        for (index, length) in lengths.enumerate() {
            if length > 0.0 {
                total += length;
                last_line = Some(index);
            }
        }
        let dashes = total / pattern.period * (pattern.lengths.len() as f64 / 2.0);
        if dashes > MAX_DASHES {
            self.add_whole(points, is_closed, true, budget)?;
            return Ok(false);
        }
        let is_on = pattern.start().0.is_multiple_of(2);
        let Some(last_line) = last_line else {
            // Without a length the subpath is a point, which shows when the pattern is in a dash there.
            if let Some(point) = points.first().filter(|_| is_on) {
                self.add_whole(core::slice::from_ref(point), false, true, budget)?;
            }
            return Ok(false);
        };
        let subpath = Subpath {
            points,
            is_closed,
            last_line,
        };
        let mut joins_ends = false;
        if is_closed && is_on {
            // Without an output the walk finds out whether the first dash ends, and whether the last one reaches the start.
            let mut probe = Walker::new(pattern, None, None);
            let is_open_at_end = probe.walk(&subpath, false)?;
            if !probe.has_first_ended {
                self.add_whole(points, true, false, budget)?;
                return Ok(false);
            }
            joins_ends = is_open_at_end;
        }
        let clip = clip.filter(|_| dashes > dash_clip::MIN_DASHES);
        let mut walker = Walker::new(pattern, clip, Some((self, budget)));
        if walker.walk(&subpath, joins_ends)? {
            walker.finish(!is_closed, joins_ends)?;
        }
        Ok(walker.has_left_out)
    }

    /// Adds a subpath as one dash.
    fn add_whole(
        &mut self,
        points: &[Point],
        is_closed: bool,
        has_ends: bool,
        budget: &Budget,
    ) -> Result<(), BudgetError> {
        let first = self.points.len();
        for &point in points {
            self.points.push(budget, point)?;
        }
        let has_ends = has_ends && !is_closed;
        let run = DashRun {
            first,
            count: points.len(),
            is_closed,
            starts_subpath: has_ends,
            ends_subpath: has_ends,
        };
        self.runs.push(budget, run)
    }
}

/// The lines between points, and the one back to the first point of a closed subpath.
fn lines(points: &[Point], is_closed: bool) -> impl Iterator<Item = (Point, Point)> {
    let ends = points.iter().skip(1);
    let back = points.first().filter(|_| is_closed);
    let starts = points.iter().copied();
    starts.zip(ends.chain(back).copied())
}

fn length([x0, y0]: Point, [x1, y1]: Point) -> f64 {
    let (dx, dy) = (f64::from(x1) - f64::from(x0), f64::from(y1) - f64::from(y0));
    let length = ((dx * dx) + (dy * dy)).sqrt();
    if length.is_finite() { length } else { 0.0 }
}

struct Subpath<'a> {
    points: &'a [Point],
    is_closed: bool,
    /// The last line that has a length.
    last_line: usize,
}

/// A dash that has not ended.
#[derive(Clone, Copy)]
struct OpenDash {
    /// The first point until there is a second one: a dash of one point is dropped.
    start: Option<Point>,
    first: usize,
    starts_subpath: bool,
}

struct Walker<'a> {
    pattern: &'a DashPattern<'a>,
    clip: Option<&'a DashClip>,
    /// Whether a dash was left out because it is outside the clip.
    has_left_out: bool,
    output: Option<(&'a mut Dashes, &'a Budget)>,
    index: usize,
    remaining: f64,
    dash: Option<OpenDash>,
    /// Whether the open dash is the one at the start point.
    is_first: bool,
    has_first_ended: bool,
    /// Whether points go to [`Dashes::head`].
    is_head: bool,
}

impl<'a> Walker<'a> {
    fn new(
        pattern: &'a DashPattern<'a>,
        clip: Option<&'a DashClip>,
        output: Option<(&'a mut Dashes, &'a Budget)>,
    ) -> Self {
        let (index, remaining) = pattern.start();
        Self {
            pattern,
            clip,
            has_left_out: false,
            output,
            index,
            remaining,
            dash: None,
            is_first: false,
            has_first_ended: false,
            is_head: false,
        }
    }

    const fn is_on(&self) -> bool {
        self.index.is_multiple_of(2)
    }

    /// Goes along the lines; whether a dash is open at the end. With `keeps_head` the first dash is held back.
    fn walk(&mut self, subpath: &Subpath<'_>, keeps_head: bool) -> Result<bool, BudgetError> {
        self.is_first = self.is_on();
        self.is_head = keeps_head;
        if let Some((dashes, _)) = &mut self.output {
            dashes.head.clear();
        }
        if let Some(&start) = subpath.points.first()
            && self.is_on()
        {
            self.begin(start, !subpath.is_closed);
        }
        for (index, (from, to)) in lines(subpath.points, subpath.is_closed).enumerate() {
            let length = length(from, to);
            if length > 0.0 {
                self.line(
                    from,
                    to,
                    length,
                    index == subpath.last_line,
                    subpath.is_closed,
                )?;
            }
        }
        Ok(self.dash.is_some())
    }

    fn line(
        &mut self,
        from: Point,
        to: Point,
        length: f64,
        is_last: bool,
        is_closed: bool,
    ) -> Result<(), BudgetError> {
        let ([x, y], [x1, y1]) = (from.map(f64::from), to.map(f64::from));
        let (dx, dy) = (x1 - x, y1 - y);
        let mut position = 0.0;
        loop {
            let left = length - position;
            if self.remaining < left {
                // The entry ends inside the line.
                position += self.remaining;
                let u = position / length;
                let point = [(x + (dx * u)) as f32, (y + (dy * u)) as f32];
                if self.is_on() {
                    self.add(point)?;
                    self.end(false)?;
                } else {
                    self.begin(point, false);
                }
                self.advance();
                continue;
            }
            self.remaining -= left;
            if self.is_on() {
                self.add(to)?;
            }
            if self.remaining == 0.0 {
                if self.is_on() {
                    self.end(!is_closed && is_last)?;
                } else if !is_last {
                    self.begin(to, false);
                }
                self.advance();
            }
            return Ok(());
        }
    }

    /// Ends the dash that is open at the end of the subpath, after the points of the held one.
    fn finish(&mut self, ends_subpath: bool, joins_ends: bool) -> Result<(), BudgetError> {
        let mut index = 1;
        while joins_ends
            && let Some(point) = self
                .output
                .as_ref()
                .and_then(|(dashes, _)| dashes.head.get(index).copied())
        {
            self.add(point)?;
            index += 1;
        }
        self.end(ends_subpath)
    }

    fn advance(&mut self) {
        self.index += 1;
        if self.index >= self.pattern.lengths.len() {
            self.index = 0;
        }
        self.remaining = self.pattern.length(self.index);
    }

    fn begin(&mut self, start: Point, starts_subpath: bool) {
        self.dash = Some(OpenDash {
            start: Some(start),
            first: self
                .output
                .as_ref()
                .map_or(0, |(dashes, _)| dashes.points.len()),
            starts_subpath,
        });
    }

    fn add(&mut self, point: Point) -> Result<(), BudgetError> {
        let start = self.dash.as_mut().and_then(|dash| dash.start.take());
        let Some((dashes, budget)) = &mut self.output else {
            return Ok(());
        };
        let points = if self.is_head {
            &mut dashes.head
        } else {
            &mut dashes.points
        };
        for point in start.into_iter().chain([point]) {
            points.push(budget, point)?;
        }
        Ok(())
    }

    fn end(&mut self, ends_subpath: bool) -> Result<(), BudgetError> {
        let dash = self.dash.take();
        if core::mem::take(&mut self.is_first) {
            self.has_first_ended = true;
            if core::mem::take(&mut self.is_head) {
                return Ok(());
            }
        }
        match (dash, &mut self.output) {
            (
                Some(OpenDash {
                    start: None,
                    first,
                    starts_subpath,
                }),
                Some((dashes, budget)),
            ) => {
                // The points of the dash are the last ones.
                let points = dashes.points.get(first..).unwrap_or_default();
                if self.clip.is_some_and(|clip| clip.is_outside(points)) {
                    dashes.points.truncate(first);
                    self.has_left_out = true;
                    return Ok(());
                }
                let run = DashRun {
                    first,
                    count: dashes.points.len().saturating_sub(first),
                    is_closed: false,
                    starts_subpath,
                    ends_subpath,
                };
                dashes.runs.push(budget, run)
            }
            _ => Ok(()),
        }
    }
}
