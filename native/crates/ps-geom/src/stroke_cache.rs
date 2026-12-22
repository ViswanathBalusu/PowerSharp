//! The stroke outlines of a page (FR-RAS-115, T26.06.01), so that a path that is stroked again under a translation does not
//! run the stroker again.
//!
//! An outline depends on the path, the style and the tolerance, and the tolerance on the 2 x 2 part of the transform, so
//! these are the key. An outline from the cache is that which the stroker would make, so what the cache keeps shows in the
//! time of a render only. It keeps up to [`CAPACITY_BYTES`] and [`MAX_ENTRIES`] and drops the outlines that were used least
//! recently; it takes none when the budget has little room, so it is never the reason that a render runs out of memory. The
//! owner clears it when the page changes, because the indices are those of one display list.

use crate::budget::Budget;
use crate::buffer::Buffer;
use crate::matrix::Matrix;
use crate::stroke::Outline;

/// The most bytes of outlines.
pub const CAPACITY_BYTES: u64 = 4 << 20;

/// The most outlines, which keeps a lookup and an insertion short.
pub const MAX_ENTRIES: usize = 1024;

/// The room that the budget must have beyond twice the size of an outline.
const SLACK_BYTES: u64 = 1024;

/// What an outline depends on.
#[derive(Debug, Clone, Copy, PartialEq, Eq, PartialOrd, Ord)]
pub struct StrokeKey {
    path: u32,
    stroke: u32,
    /// The bits of m11, m12, m21 and m22.
    linear: [u32; 4],
}

impl StrokeKey {
    /// The key of a path and a stroke style, by their indices in the display list, under a transform.
    #[must_use]
    pub fn new(path: u32, stroke: u32, transform: &Matrix) -> Self {
        let [m11, m12, m21, m22, ..] = transform.0;
        Self {
            path,
            stroke,
            linear: [m11, m12, m21, m22].map(f32::to_bits),
        }
    }
}

#[derive(Debug)]
struct Entry {
    key: StrokeKey,
    /// The value of the clock at the last use.
    used: u64,
    outline: Outline,
}

/// The outlines, sorted by their keys.
#[derive(Debug, Default)]
pub struct StrokeCache {
    entries: Buffer<Entry>,
    bytes: u64,
    /// The number of uses so far.
    clock: u64,
}

fn size_of_outline(outline: &Outline) -> u64 {
    let bytes = size_of_val(outline.points()).saturating_add(size_of_val(outline.contours()));
    u64::try_from(bytes).unwrap_or(u64::MAX)
}

impl StrokeCache {
    /// An empty cache.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            entries: Buffer::new(),
            bytes: 0,
            clock: 0,
        }
    }

    /// The number of outlines.
    #[must_use]
    pub fn len(&self) -> usize {
        self.entries.len()
    }

    /// Whether the cache has no outline.
    #[must_use]
    pub fn is_empty(&self) -> bool {
        self.entries.is_empty()
    }

    /// The bytes of the outlines.
    #[must_use]
    pub const fn bytes(&self) -> u64 {
        self.bytes
    }

    fn position(&self, key: &StrokeKey) -> Result<usize, usize> {
        self.entries.binary_search_by_key(key, |entry| entry.key)
    }

    /// Looks up an outline and makes it the most recently used.
    pub fn get(&mut self, key: &StrokeKey) -> Option<&Outline> {
        let index = self.position(key).ok()?;
        self.clock = self.clock.saturating_add(1);
        let entry = self.entries.get_mut(index)?;
        entry.used = self.clock;
        Some(&entry.outline)
    }

    /// Keeps a copy of an outline that the cache does not have, if there is room.
    pub fn add(&mut self, key: &StrokeKey, outline: &Outline, budget: &Budget) {
        let cost = size_of_outline(outline);
        let free = budget.limit().saturating_sub(budget.used());
        let needed = cost.saturating_mul(2).saturating_add(SLACK_BYTES);
        if cost == 0 || cost > CAPACITY_BYTES || free < needed || self.position(key).is_ok() {
            return;
        }
        while self.bytes.saturating_add(cost) > CAPACITY_BYTES || self.len() >= MAX_ENTRIES {
            self.drop_oldest(budget);
        }
        let Ok(points) = Buffer::copy_of(budget, &outline.points) else {
            return;
        };
        let mut copy = Outline {
            points,
            contours: Buffer::new(),
        };
        match Buffer::copy_of(budget, &outline.contours) {
            Ok(contours) => copy.contours = contours,
            Err(_) => return copy.release(budget),
        }
        self.clock = self.clock.saturating_add(1);
        let entry = Entry {
            key: *key,
            used: self.clock,
            outline: copy,
        };
        let index = self.position(key).unwrap_or_else(|index| index);
        if self.entries.reserve_one(budget).is_err() {
            let Entry { mut outline, .. } = entry;
            return outline.release(budget);
        }
        if self.entries.insert(budget, index, entry).is_ok() {
            self.bytes = self.bytes.saturating_add(cost);
        }
    }

    fn drop_oldest(&mut self, budget: &Budget) {
        let oldest = self.entries.iter().enumerate();
        let oldest = oldest.min_by_key(|(_, entry)| entry.used);
        if let Some(mut entry) = oldest
            .map(|(index, _)| index)
            .and_then(|index| self.entries.remove(index))
        {
            self.bytes = self.bytes.saturating_sub(size_of_outline(&entry.outline));
            entry.outline.release(budget);
        }
    }

    /// Drops every outline and frees the memory.
    pub fn clear(&mut self, budget: &Budget) {
        while let Some(mut entry) = self.entries.pop() {
            entry.outline.release(budget);
        }
        self.entries.release(budget);
        self.bytes = 0;
    }
}
