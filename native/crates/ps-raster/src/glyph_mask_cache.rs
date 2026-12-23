//! The coverage of glyphs, kept so that a glyph that comes again at the same size and phase is not rasterized again (FR-RAS-093,
//! T26.06.04).
//!
//! The coverage of a glyph in its local frame depends on the outline and the quantized placement
//! ([`ps_geom::glyph_transform`]), so these are the key, and a mask from the cache has the bytes that rasterizing would give.
//! What the cache keeps shows in the time of a render only. It takes no mask above a quarter of its capacity and none when the
//! budget has little room, and it drops the masks that were used least recently. The owner clears it between pages, because
//! the outlines are indices of one display list.

use ps_geom::glyph_transform::GlyphPlacement;

use crate::budget::{Budget, BudgetError};
use crate::buffer::Buffer;
use crate::edges::PixelBox;

/// The default capacity in bytes.
pub const CAPACITY_BYTES: u64 = 4 << 20;

/// The most masks, which keeps a lookup and an insertion short.
pub const MAX_ENTRIES: usize = 4096;

/// What a mask counts besides its pixels.
const OVERHEAD_BYTES: u64 = 160;

/// The room that the budget must have beyond twice the size of a mask.
const SLACK_BYTES: u64 = 1024;

/// What the coverage of a glyph depends on.
#[derive(Debug, Clone, Copy, PartialEq, Eq, PartialOrd, Ord)]
pub struct GlyphKey {
    outline: u32,
    /// In 1/64 pixel.
    em_size: i64,
    /// In 1/4096.
    matrix: [i32; 4],
    /// In quarters of a pixel.
    phase: [u8; 2],
    antialias: bool,
}

impl GlyphKey {
    /// The key of an outline of the display list at a place.
    #[must_use]
    pub fn new(outline: u32, placement: &GlyphPlacement, antialias: bool) -> Self {
        // Both are whole numbers of steps already.
        Self {
            outline,
            em_size: (placement.em_size * 64.0) as i64,
            matrix: placement.matrix.map(|entry| (entry * 4096.0) as i32),
            phase: placement.phase,
            antialias,
        }
    }
}

/// The coverage of a glyph.
#[derive(Debug, Default)]
pub struct GlyphMask {
    pixels: Option<PixelBox>,
    coverage: Buffer<u8>,
}

impl GlyphMask {
    /// The mask of a glyph that covers nothing.
    pub const EMPTY: Self = Self {
        pixels: None,
        coverage: Buffer::new(),
    };

    /// A mask without coverage over a box in the local frame.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator.
    pub fn new(pixels: PixelBox, budget: &Budget) -> Result<Self, BudgetError> {
        let count = pixels.width().checked_mul(pixels.height());
        let mut coverage = Buffer::new();
        coverage.fill(budget, count.ok_or(BudgetError::Overflow)?, 0)?;
        Ok(Self {
            pixels: Some(pixels),
            coverage,
        })
    }

    /// The box; `None` when the glyph covers nothing.
    #[must_use]
    pub const fn pixels(&self) -> Option<&PixelBox> {
        self.pixels.as_ref()
    }

    /// The rows from the top.
    pub fn rows(&self) -> impl Iterator<Item = (i32, &[u8])> {
        let pixels = self.pixels.unwrap_or(PixelBox::EMPTY);
        (pixels.top..).zip(self.coverage.chunks_exact(pixels.width().max(1)))
    }

    /// Writes one coverage to a part of a row.
    pub fn write(&mut self, x: i32, y: i32, length: u32, coverage: u8) {
        let Some(pixels) = self.pixels else {
            return;
        };
        let offset = |value: i32, from: i32| usize::try_from(i64::from(value) - i64::from(from));
        let (Ok(row), Ok(column)) = (offset(y, pixels.top), offset(x, pixels.left)) else {
            return;
        };
        let row = self
            .coverage
            .chunks_exact_mut(pixels.width().max(1))
            .nth(row);
        let end = column.saturating_add(length as usize);
        if let Some(cells) = row.and_then(|row| row.get_mut(column..end)) {
            cells.fill(coverage);
        }
    }

    fn cost(&self) -> u64 {
        OVERHEAD_BYTES.saturating_add(self.coverage.len() as u64)
    }

    /// Frees the memory.
    pub fn release(mut self, budget: &Budget) {
        self.coverage.release(budget);
    }
}

#[derive(Debug)]
struct Entry {
    key: GlyphKey,
    /// The value of the clock at the last use.
    used: u64,
    mask: GlyphMask,
}

/// The masks, sorted by their keys.
#[derive(Debug)]
pub struct GlyphMaskCache {
    entries: Buffer<Entry>,
    capacity: u64,
    bytes: u64,
    clock: u64,
}

impl Default for GlyphMaskCache {
    fn default() -> Self {
        Self::with_capacity(CAPACITY_BYTES)
    }
}

impl GlyphMaskCache {
    /// An empty cache of at most as many bytes. It keeps nothing when that is 0.
    #[must_use]
    pub const fn with_capacity(bytes: u64) -> Self {
        Self {
            entries: Buffer::new(),
            capacity: bytes,
            bytes: 0,
            clock: 0,
        }
    }

    /// The number of masks.
    #[must_use]
    pub fn len(&self) -> usize {
        self.entries.len()
    }

    /// Whether there is no mask.
    #[must_use]
    pub fn is_empty(&self) -> bool {
        self.entries.is_empty()
    }

    /// The bytes that count toward the capacity.
    #[must_use]
    pub const fn bytes(&self) -> u64 {
        self.bytes
    }

    fn position(&self, key: &GlyphKey) -> Result<usize, usize> {
        self.entries.binary_search_by_key(key, |entry| entry.key)
    }

    /// Looks up a mask and makes it the most recently used.
    pub fn get(&mut self, key: &GlyphKey) -> Option<&GlyphMask> {
        let index = self.position(key).ok()?;
        self.clock = self.clock.saturating_add(1);
        let entry = self.entries.get_mut(index)?;
        entry.used = self.clock;
        Some(&entry.mask)
    }

    /// Whether a mask over a box would be kept.
    #[must_use]
    pub fn accepts(&self, pixels: &PixelBox, budget: &Budget) -> bool {
        let count = (pixels.width() as u64).saturating_mul(pixels.height() as u64);
        let free = budget.limit().saturating_sub(budget.used());
        let room = count.saturating_mul(2).saturating_add(SLACK_BYTES);
        self.capacity > 0
            && count.saturating_add(OVERHEAD_BYTES) <= self.capacity / 4
            && room <= free
    }

    /// Keeps a mask, unless there is no room or the cache has it.
    pub fn add(&mut self, key: &GlyphKey, mask: GlyphMask, budget: &Budget) {
        let cost = mask.cost();
        if cost > self.capacity / 4 || self.position(key).is_ok() {
            return mask.release(budget);
        }
        if self.bytes.saturating_add(cost) > self.capacity || self.len() >= MAX_ENTRIES {
            self.trim(cost, budget);
        }
        if self.entries.reserve_one(budget).is_err() {
            return mask.release(budget);
        }
        self.clock = self.clock.saturating_add(1);
        let entry = Entry {
            key: *key,
            used: self.clock,
            mask,
        };
        let index = self.position(key).unwrap_or_else(|index| index);
        if self.entries.insert(budget, index, entry).is_ok() {
            self.bytes = self.bytes.saturating_add(cost);
        }
    }

    /// Drops the older half of the masks, and all when that makes no room.
    fn trim(&mut self, cost: u64, budget: &Budget) {
        let (oldest, newest) = self
            .entries
            .iter()
            .fold((u64::MAX, 0), |(low, high), entry| {
                (low.min(entry.used), high.max(entry.used))
            });
        self.drop_until(oldest.midpoint(newest), budget);
        if self.bytes.saturating_add(cost) > self.capacity || self.len() >= MAX_ENTRIES {
            self.drop_until(u64::MAX, budget);
        }
    }

    fn drop_until(&mut self, used: u64, budget: &Budget) {
        let mut kept = 0;
        for index in 0..self.entries.len() {
            if self
                .entries
                .get(index)
                .is_some_and(|entry| entry.used > used)
            {
                self.entries.swap(kept, index);
                kept += 1;
            }
        }
        while self.entries.len() > kept {
            if let Some(entry) = self.entries.pop() {
                self.bytes = self.bytes.saturating_sub(entry.mask.cost());
                entry.mask.release(budget);
            }
        }
    }

    /// Drops every mask and frees the memory.
    pub fn clear(&mut self, budget: &Budget) {
        self.drop_until(u64::MAX, budget);
        self.entries.release(budget);
    }
}
