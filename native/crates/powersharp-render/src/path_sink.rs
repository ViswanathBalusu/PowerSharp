//! `PsPathSink`: what `get_glyph_outline` writes an outline into (spec 26 FR-NAT-028, T26.03.03).
//!
//! A context owns one sink. It accepts the five `path_sink_*` functions of the table only between [`PsPathSink::begin`] and
//! [`PsPathSink::finish`], which enclose one call of `get_glyph_outline`; every other call is counted and changes nothing,
//! so a caller that kept the pointer cannot disturb a later call. The first violation ends the outline: a coordinate that
//! is not finite, or a segment or close without a `move_to` that opens its subpath. A `move_to` that no segment follows is
//! dropped, which gives the canonical sequence that the decoder demands of embedded outlines (FR-DLS-022).

use core::cell::{Cell, RefCell};
use core::mem::size_of;

use ps_dl::{Point, Verb};

use crate::handles::PATH_SINK_TAG;

/// An outline in the units of its display list.
#[derive(Debug, Default)]
pub struct Outline {
    /// A canonical sequence.
    pub verbs: Vec<Verb>,
    /// The points that the verbs consume.
    pub points: Vec<Point>,
}

impl Outline {
    /// The bytes that the outline holds.
    #[must_use]
    pub fn memory_bytes(&self) -> u64 {
        bytes_of::<Verb>(self.verbs.capacity())
            .saturating_add(bytes_of::<Point>(self.points.capacity()))
    }
}

fn bytes_of<T>(count: usize) -> u64 {
    u64::try_from(count.saturating_mul(size_of::<T>())).unwrap_or(u64::MAX)
}

/// Why an outline was refused.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Refusal {
    /// The callback broke a rule of the sink.
    Invalid(&'static str),
    /// The outline needs this many bytes, more than its allowance.
    TooLarge(u64),
    /// The allocator refused the memory.
    OutOfMemory,
}

#[derive(Debug, Default)]
struct Builder {
    outline: Outline,
    allowance: u64,
    refusal: Option<Refusal>,
}

impl Builder {
    fn push(&mut self, verb: Verb, points: &[Point]) -> Result<(), Refusal> {
        if !points.iter().flatten().all(|value| value.is_finite()) {
            return Err(Refusal::Invalid("a coordinate is not finite"));
        }
        let last = self.outline.verbs.last().copied();
        let is_open = !matches!(last, None | Some(Verb::Close));
        if verb == Verb::MoveTo {
            if last == Some(Verb::MoveTo) {
                self.outline.verbs.pop();
                self.outline.points.pop();
            }
        } else if !is_open {
            return Err(Refusal::Invalid("a segment has no move_to before it"));
        }
        let (verbs, coordinates) = (&mut self.outline.verbs, &mut self.outline.points);
        let others = bytes_of::<Point>(coordinates.capacity());
        make_room(verbs, 1, others, self.allowance)?;
        let others = bytes_of::<Verb>(verbs.capacity());
        make_room(coordinates, points.len(), others, self.allowance)?;
        verbs.push(verb);
        coordinates.extend_from_slice(points);
        Ok(())
    }
}

/// Makes room for `extra` items when they and `others` bytes stay within the allowance.
fn make_room<T>(
    items: &mut Vec<T>,
    extra: usize,
    others: u64,
    allowance: u64,
) -> Result<(), Refusal> {
    let needed = items.len().saturating_add(extra);
    if needed <= items.capacity() {
        return Ok(());
    }
    let capacity = items.capacity().saturating_mul(2).max(needed).max(16);
    let bytes = bytes_of::<T>(capacity).saturating_add(others);
    if bytes > allowance {
        return Err(Refusal::TooLarge(bytes));
    }
    items
        .try_reserve_exact(capacity.saturating_sub(items.len()))
        .map_err(|_| Refusal::OutOfMemory)
}

/// The path sink of a context; opaque to C.
#[derive(Debug)]
#[repr(C)]
pub struct PsPathSink {
    // First, as in the other handles: the functions of the sink look at it before they write anything.
    tag: u64,
    active: Cell<bool>,
    ignored: Cell<u64>,
    builder: RefCell<Builder>,
}

impl Default for PsPathSink {
    fn default() -> Self {
        Self::new()
    }
}

impl PsPathSink {
    /// A sink that ignores every call.
    #[must_use]
    pub fn new() -> Self {
        Self {
            tag: PATH_SINK_TAG,
            active: Cell::new(false),
            ignored: Cell::new(0),
            builder: RefCell::new(Builder::default()),
        }
    }

    /// Starts an empty outline of at most `allowance` bytes.
    pub fn begin(&self, allowance: u64) {
        self.builder.replace(Builder {
            allowance,
            ..Builder::default()
        });
        self.active.set(true);
    }

    /// Ends the outline.
    ///
    /// # Errors
    ///
    /// The first violation since [`PsPathSink::begin`].
    pub fn finish(&self) -> Result<Outline, Refusal> {
        self.active.set(false);
        let Builder {
            mut outline,
            refusal,
            ..
        } = self.builder.take();
        if outline.verbs.last() == Some(&Verb::MoveTo) {
            outline.verbs.pop();
            outline.points.pop();
        }
        refusal.map_or(Ok(outline), Err)
    }

    /// Appends a verb with its points while an outline is open; counts the call otherwise.
    pub fn push(&self, verb: Verb, points: &[Point]) {
        if !self.active.get() {
            self.ignored.set(self.ignored.get().saturating_add(1));
            return;
        }
        // Nothing holds the builder across a call, so the borrow never fails.
        if let Ok(mut builder) = self.builder.try_borrow_mut()
            && builder.refusal.is_none()
        {
            builder.refusal = builder.push(verb, points).err();
        }
    }

    /// The number of calls that came while no outline was open.
    #[must_use]
    pub fn ignored_calls(&self) -> u64 {
        self.ignored.get()
    }
}
