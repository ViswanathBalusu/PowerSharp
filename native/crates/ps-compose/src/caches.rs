//! What a call keeps while it draws: gradient tables, shape gradient maps, pattern tiles, smaller copies of images and stroke
//! outlines (FR-RAS-115, FR-RAS-135, FR-RAS-137, FR-RAS-173).
//!
//! Everything here follows from the display list, the images of the call and a transform, so a value from a cache is that
//! which would be made again. The caches are bounded: one that is full is emptied, which shows in the time of a render only.
//! They end with the call, because the indices are those of one display list.

use core::ops::RangeInclusive;

use ps_geom::stroke_cache::StrokeCache;
use ps_image::mip::Pyramid;
use ps_paint::GradientTable;
use ps_paint::shape::ShapeMap;
use ps_raster::{Budget, BudgetError, BudgetedBuf, Buffer, ImageRef};

/// The most gradient tables of 4 KiB.
const MAX_TABLES: usize = 256;

/// The most maps, tiles and pyramids of each kind.
const MAX_ENTRIES: usize = 256;

/// The most bytes of the maps or of the tiles.
const MAX_BYTES: usize = 64 << 20;

/// An image of the call at a size.
#[derive(Debug, Clone, Copy, PartialEq, Eq, PartialOrd, Ord)]
pub struct ImageKey {
    /// The handle of the image record.
    pub image: u32,
    /// The width in pixels at which it was asked for.
    pub width: u32,
    /// The height.
    pub height: u32,
}

/// Values with their keys, found by a walk.
#[derive(Debug)]
pub(crate) struct Cache<K, V> {
    entries: Buffer<(K, V)>,
}

impl<K: PartialEq, V> Cache<K, V> {
    const fn new() -> Self {
        Self {
            entries: Buffer::new(),
        }
    }

    /// The index of a value.
    pub(crate) fn find(&self, key: &K) -> Option<usize> {
        self.entries.iter().rposition(|(known, _)| known == key)
    }

    pub(crate) fn get(&self, index: usize) -> Option<&V> {
        self.entries.get(index).map(|(_, value)| value)
    }

    fn values(&self) -> impl Iterator<Item = &V> {
        self.entries.iter().map(|(_, value)| value)
    }

    /// Makes room for one more value.
    pub(crate) fn reserve(&mut self, budget: &Budget) -> Result<(), BudgetError> {
        self.entries.reserve_one(budget)
    }

    /// Adds a value after [`Cache::reserve`] and gives its index.
    pub(crate) fn push(&mut self, key: K, value: V, budget: &Budget) -> Result<usize, BudgetError> {
        self.entries.push(budget, (key, value))?;
        Ok(self.entries.len() - 1)
    }

    fn clear(&mut self, mut release: impl FnMut(V)) {
        while let Some((_, value)) = self.entries.pop() {
            release(value);
        }
    }
}

/// The transform to the device in bits, and the size of the surface.
pub(crate) type MapKey = (u32, [u32; 6], [i32; 4]);

/// The tile of a pattern.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub(crate) struct TileKey {
    pub(crate) is_image: bool,
    pub(crate) content: u32,
    /// The bits of the tile rectangle.
    pub(crate) rect: [u32; 4],
    pub(crate) size: [u32; 2],
    pub(crate) flip: [bool; 2],
}

/// The pixels of a tile.
#[derive(Debug)]
pub(crate) struct TilePixels<'a> {
    pub(crate) pixels: BudgetedBuf<'a>,
    pub(crate) size: [u32; 2],
    /// Whether every pixel is transparent.
    pub(crate) is_empty: bool,
}

impl TilePixels<'_> {
    pub(crate) fn image(&self) -> Option<ImageRef<'_>> {
        let [width, height] = self.size;
        ImageRef::from_slice(&self.pixels, width, height)
    }
}

/// A part of an image.
pub(crate) type PyramidKey = (ImageKey, [RangeInclusive<i32>; 2]);

/// The caches of a call.
#[derive(Debug)]
pub(crate) struct Caches<'a> {
    budget: &'a Budget,
    /// By the index of the paint.
    pub(crate) tables: Cache<u32, GradientTable>,
    pub(crate) maps: Cache<MapKey, ShapeMap>,
    pub(crate) tiles: Cache<TileKey, TilePixels<'a>>,
    pub(crate) pyramids: Cache<PyramidKey, Pyramid<'a>>,
    pub(crate) strokes: StrokeCache,
    /// The commands that may still be executed.
    pub(crate) commands_left: u64,
}

impl<'a> Caches<'a> {
    pub(crate) const fn new(budget: &'a Budget, commands: u64) -> Self {
        Self {
            budget,
            tables: Cache::new(),
            maps: Cache::new(),
            tiles: Cache::new(),
            pyramids: Cache::new(),
            strokes: StrokeCache::new(),
            commands_left: commands,
        }
    }

    /// Makes room for a gradient table.
    pub(crate) fn before_table(&mut self) -> Result<(), BudgetError> {
        if self.tables.entries.len() >= MAX_TABLES {
            let budget = self.budget;
            self.tables.clear(|table| table.release(budget));
        }
        self.tables.reserve(self.budget)
    }

    /// Makes room for a map.
    pub(crate) fn before_map(&mut self) -> Result<(), BudgetError> {
        let bytes: usize = self.maps.values().map(ShapeMap::bytes).sum();
        if bytes >= MAX_BYTES || self.maps.entries.len() >= MAX_ENTRIES {
            let budget = self.budget;
            self.maps.clear(|mut map| map.release(budget));
        }
        self.maps.reserve(self.budget)
    }

    /// Makes room for a tile of the given number of bytes.
    pub(crate) fn before_tile(&mut self, more: usize) -> Result<(), BudgetError> {
        let bytes: usize = self.tiles.values().map(|tile| tile.pixels.len()).sum();
        if bytes.saturating_add(more) > MAX_BYTES || self.tiles.entries.len() >= MAX_ENTRIES {
            self.tiles.clear(drop);
        }
        self.tiles.reserve(self.budget)
    }

    /// The levels of a part of an image, up to the wanted one: their index and the last level that there is.
    pub(crate) fn pyramid(
        &mut self,
        key: PyramidKey,
        image: ImageRef<'a>,
        level: u32,
    ) -> Result<(usize, u32), BudgetError> {
        let budget = self.budget;
        let index = match self.pyramids.find(&key) {
            Some(index) => index,
            None => {
                if self.pyramids.entries.len() >= MAX_ENTRIES {
                    self.pyramids.clear(|pyramid| pyramid.release(budget));
                }
                self.pyramids.reserve(budget)?;
                let [columns, rows] = key.1.clone();
                let pyramid = Pyramid::new(image, columns, rows);
                self.pyramids.push(key, pyramid, budget)?
            }
        };
        let level = match self.pyramids.entries.get_mut(index) {
            Some((_, pyramid)) => pyramid.build(level, budget)?,
            None => 0,
        };
        Ok((index, level))
    }
}

impl Drop for Caches<'_> {
    fn drop(&mut self) {
        let budget = self.budget;
        self.tables.clear(|table| table.release(budget));
        self.tables.entries.release(budget);
        self.maps.clear(|mut map| map.release(budget));
        self.maps.entries.release(budget);
        self.tiles.clear(drop);
        self.tiles.entries.release(budget);
        self.pyramids.clear(|pyramid| pyramid.release(budget));
        self.pyramids.entries.release(budget);
        self.strokes.clear(budget);
    }
}
