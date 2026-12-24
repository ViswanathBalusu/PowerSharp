//! Safe views of caller-owned pixels (spec 26 FR-NAT-025, FR-NAT-026, FR-NAT-241).
//!
//! The C ABI describes a target or an image with a raw pointer, a width, a height and a stride in bytes. This module turns
//! that description into a slice once, in one `unsafe` block per kind, and everything after it is safe code:
//!
//! - [`SurfaceGeometry`] checks the numbers alone (no memory is touched): `stride >= width * 4` and the extent
//!   `(height - 1) * stride + width * 4` computed with checked arithmetic, at most `isize::MAX` bytes.
//! - [`SurfaceMut`] and [`ImageRef`] hold a slice of exactly that extent. A row is `width * 4` bytes of it, so the padding
//!   between rows is never reachable through the API, neither is the memory before the first or after the last row, and the
//!   borrow lifetime `'a` ends the use of the pointer when the call returns (FR-NAT-025).
//!
//! A surface with no pixels (`width == 0` or `height == 0`) has an extent of 0, needs no pixel pointer (it may be null) and
//! has no rows.

use core::ops::Range;

use crate::bands::BAND_ROWS;

/// Bytes per pixel of premultiplied RGBA8, the only 1.0 pixel format.
pub const BYTES_PER_PIXEL: usize = 4;

/// Why a pixel description was refused.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum SurfaceError {
    /// The pixel pointer is null although the surface has pixels.
    NullPixels,
    /// `stride` is below `width * 4`.
    StrideTooSmall {
        /// The stride that was passed.
        stride: usize,
        /// `width * 4`.
        row_bytes: usize,
    },
    /// `width * 4` or the extent overflowed `usize`, or the extent is above `isize::MAX` (FR-NAT-241).
    ExtentOverflow,
}

/// The checked numbers of a pixel description: no pointer, no memory.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct SurfaceGeometry {
    width: u32,
    height: u32,
    stride: usize,
    row_bytes: usize,
    extent: usize,
}

impl SurfaceGeometry {
    /// Checks `width`, `height` and `stride` and computes the extent in bytes.
    ///
    /// # Errors
    ///
    /// - [`SurfaceError::StrideTooSmall`]: `stride < width * 4`.
    /// - [`SurfaceError::ExtentOverflow`]: `width * 4` or `(height - 1) * stride + width * 4` overflows, or exceeds
    ///   `isize::MAX` (a slice cannot be longer).
    pub fn new(width: u32, height: u32, stride: usize) -> Result<Self, SurfaceError> {
        let row_bytes = usize::try_from(width)
            .ok()
            .and_then(|columns| columns.checked_mul(BYTES_PER_PIXEL))
            .ok_or(SurfaceError::ExtentOverflow)?;
        if stride < row_bytes {
            return Err(SurfaceError::StrideTooSmall { stride, row_bytes });
        }
        let extent = if width == 0 || height == 0 {
            0
        } else {
            usize::try_from(height - 1)
                .ok()
                .and_then(|rows| rows.checked_mul(stride))
                .and_then(|preceding| preceding.checked_add(row_bytes))
                .filter(|bytes| *bytes <= isize::MAX as usize)
                .ok_or(SurfaceError::ExtentOverflow)?
        };
        Ok(Self {
            width,
            height,
            stride,
            row_bytes,
            extent,
        })
    }

    /// Width in pixels.
    #[must_use]
    pub const fn width(&self) -> u32 {
        self.width
    }

    /// Height in pixels.
    #[must_use]
    pub const fn height(&self) -> u32 {
        self.height
    }

    /// Distance between the starts of two rows, in bytes.
    #[must_use]
    pub const fn stride(&self) -> usize {
        self.stride
    }

    /// Bytes of one row: `width * 4`.
    #[must_use]
    pub const fn row_bytes(&self) -> usize {
        self.row_bytes
    }

    /// Bytes from the first byte of the first row to the last byte of the last row; 0 for a surface without pixels.
    #[must_use]
    pub const fn extent(&self) -> usize {
        self.extent
    }

    /// `true` when there are no pixels (`width == 0` or `height == 0`).
    #[must_use]
    pub const fn is_empty(&self) -> bool {
        self.extent == 0
    }

    /// `width * height`, which cannot overflow `u64`.
    #[must_use]
    pub const fn pixel_count(&self) -> u64 {
        (self.width as u64) * (self.height as u64)
    }
}

/// Byte range of row `y`, or `None` when the row does not exist.
fn row_range(geometry: &SurfaceGeometry, y: u32) -> Option<core::ops::Range<usize>> {
    if geometry.is_empty() || y >= geometry.height {
        return None;
    }
    let start = usize::try_from(y).ok()?.checked_mul(geometry.stride)?;
    Some(start..start.checked_add(geometry.row_bytes)?)
}

/// The description of a surface whose rows follow each other in `length` bytes.
fn tight_geometry(length: usize, width: u32, height: u32) -> Option<SurfaceGeometry> {
    let stride = usize::try_from(width).ok()?.checked_mul(BYTES_PER_PIXEL)?;
    let geometry = SurfaceGeometry::new(width, height, stride).ok()?;
    (geometry.extent() == length).then_some(geometry)
}

/// A caller-owned target surface, borrowed for one call (FR-NAT-026).
///
/// Writes go through [`SurfaceMut::row_mut`] and [`SurfaceMut::rows_mut`], which expose `width * 4` bytes per row and never
/// the padding between rows.
#[derive(Debug)]
pub struct SurfaceMut<'a> {
    geometry: SurfaceGeometry,
    data: &'a mut [u8],
}

impl<'a> SurfaceMut<'a> {
    /// Validates the description and turns the pointer into a slice of the extent.
    ///
    /// # Errors
    ///
    /// The errors of [`SurfaceGeometry::new`], and [`SurfaceError::NullPixels`] when `pixels` is null and the surface has
    /// pixels.
    ///
    /// # Safety
    ///
    /// Unless the surface is empty, `pixels` must be valid for reads and writes of [`SurfaceGeometry::extent`] bytes for
    /// `'a`, and no other reference may access those bytes during `'a`.
    pub unsafe fn from_raw_parts(
        pixels: *mut u8,
        width: u32,
        height: u32,
        stride: usize,
    ) -> Result<Self, SurfaceError> {
        let geometry = SurfaceGeometry::new(width, height, stride)?;
        if geometry.is_empty() {
            return Ok(Self {
                geometry,
                data: &mut [],
            });
        }
        if pixels.is_null() {
            return Err(SurfaceError::NullPixels);
        }
        // SAFETY: `pixels` is not null, `extent <= isize::MAX` (checked by the geometry), u8 has alignment 1, and the caller
        // guarantees `extent` valid, exclusively borrowed bytes for `'a`. This is the only place a target pointer becomes a
        // slice.
        let data = unsafe { core::slice::from_raw_parts_mut(pixels, geometry.extent()) };
        Ok(Self { geometry, data })
    }

    /// The surface of the given size in a slice without padding; `None` when the slice has another length.
    pub fn from_slice(data: &'a mut [u8], width: u32, height: u32) -> Option<Self> {
        let geometry = tight_geometry(data.len(), width, height)?;
        Some(Self { geometry, data })
    }

    /// The same surface for a shorter time.
    pub fn reborrow(&mut self) -> SurfaceMut<'_> {
        SurfaceMut {
            geometry: self.geometry,
            data: self.data,
        }
    }

    /// The surface for reading.
    #[must_use]
    pub fn as_image(&self) -> ImageRef<'_> {
        ImageRef {
            geometry: self.geometry,
            data: self.data,
        }
    }

    /// The checked description.
    #[must_use]
    pub const fn geometry(&self) -> &SurfaceGeometry {
        &self.geometry
    }

    /// Width in pixels.
    #[must_use]
    pub const fn width(&self) -> u32 {
        self.geometry.width
    }

    /// Height in pixels.
    #[must_use]
    pub const fn height(&self) -> u32 {
        self.geometry.height
    }

    /// Row `y` as `width * 4` bytes, or `None` past the last row.
    #[must_use]
    pub fn row(&self, y: u32) -> Option<&[u8]> {
        self.data.get(row_range(&self.geometry, y)?)
    }

    /// Row `y` as `width * 4` writable bytes, or `None` past the last row.
    pub fn row_mut(&mut self, y: u32) -> Option<&mut [u8]> {
        self.data.get_mut(row_range(&self.geometry, y)?)
    }

    /// Every row from the top, each exactly `width * 4` bytes; nothing for a surface without pixels.
    pub fn rows_mut(&mut self) -> impl Iterator<Item = &mut [u8]> {
        let row_bytes = self.geometry.row_bytes;
        let rows = if self.geometry.is_empty() {
            0
        } else {
            usize::try_from(self.geometry.height).unwrap_or(0)
        };
        // A non-empty surface has `stride >= row_bytes >= 4`; the `max` only keeps `chunks_mut` away from 0 for an empty one.
        self.data
            .chunks_mut(self.geometry.stride.max(1))
            .take(rows)
            .filter_map(move |chunk| chunk.get_mut(..row_bytes))
    }
}

impl<'a> SurfaceMut<'a> {
    /// Cuts the rows from `rows.start` to the one before `rows.end` into bands: the number of the first row and the pixels of
    /// each. A band cannot reach the pixels of another.
    pub fn bands_mut(self, rows: Range<u32>) -> impl Iterator<Item = (u32, SurfaceMut<'a>)> + Send {
        let Self { geometry, data } = self;
        let end = rows.end.min(geometry.height);
        let mut y = rows.start;
        let skipped = usize::try_from(y)
            .unwrap_or(usize::MAX)
            .saturating_mul(geometry.stride);
        let mut rest = data.get_mut(skipped..).unwrap_or_default();
        core::iter::from_fn(move || {
            if geometry.is_empty() || y >= end {
                return None;
            }
            let first = y;
            let to_boundary = BAND_ROWS - (first % BAND_ROWS);
            let height = to_boundary.min(end - first);
            let band = SurfaceGeometry::new(geometry.width, height, geometry.stride).ok()?;
            let length = usize::try_from(height).ok()?.checked_mul(geometry.stride)?;
            // The last row of the surface has no padding.
            let length = length.min(rest.len());
            let (pixels, after) = core::mem::take(&mut rest).split_at_mut_checked(length)?;
            rest = after;
            y = first.saturating_add(height);
            let data = pixels.get_mut(..band.extent)?;
            Some((
                first,
                SurfaceMut {
                    geometry: band,
                    data,
                },
            ))
        })
    }
}

/// Caller-owned source pixels (an image returned by `get_image`), borrowed until the matching release (FR-NAT-025).
#[derive(Debug, Clone, Copy)]
pub struct ImageRef<'a> {
    geometry: SurfaceGeometry,
    data: &'a [u8],
}

impl<'a> ImageRef<'a> {
    /// An image without pixels.
    pub const EMPTY: Self = Self {
        geometry: SurfaceGeometry {
            width: 0,
            height: 0,
            stride: 0,
            row_bytes: 0,
            extent: 0,
        },
        data: &[],
    };

    /// Validates the description and turns the pointer into a slice of the extent.
    ///
    /// # Errors
    ///
    /// As [`SurfaceMut::from_raw_parts`].
    ///
    /// # Safety
    ///
    /// Unless the image is empty, `pixels` must be valid for reads of [`SurfaceGeometry::extent`] bytes for `'a`, and
    /// nothing may write to those bytes during `'a`.
    pub unsafe fn from_raw_parts(
        pixels: *const u8,
        width: u32,
        height: u32,
        stride: usize,
    ) -> Result<Self, SurfaceError> {
        let geometry = SurfaceGeometry::new(width, height, stride)?;
        if geometry.is_empty() {
            return Ok(Self {
                geometry,
                data: &[],
            });
        }
        if pixels.is_null() {
            return Err(SurfaceError::NullPixels);
        }
        // SAFETY: `pixels` is not null, `extent <= isize::MAX` (checked by the geometry), u8 has alignment 1, and the caller
        // guarantees `extent` valid bytes that nobody writes for `'a`. This is the only place an image pointer becomes a
        // slice.
        let data = unsafe { core::slice::from_raw_parts(pixels, geometry.extent()) };
        Ok(Self { geometry, data })
    }

    /// The image of the given size in a slice without padding; `None` when the slice has another length.
    #[must_use]
    pub fn from_slice(data: &'a [u8], width: u32, height: u32) -> Option<Self> {
        let geometry = tight_geometry(data.len(), width, height)?;
        Some(Self { geometry, data })
    }

    /// The checked description.
    #[must_use]
    pub const fn geometry(&self) -> &SurfaceGeometry {
        &self.geometry
    }

    /// Width in pixels.
    #[must_use]
    pub const fn width(&self) -> u32 {
        self.geometry.width
    }

    /// Height in pixels.
    #[must_use]
    pub const fn height(&self) -> u32 {
        self.geometry.height
    }

    /// Row `y` as `width * 4` bytes, or `None` past the last row.
    #[must_use]
    pub fn row(&self, y: u32) -> Option<&'a [u8]> {
        self.data.get(row_range(&self.geometry, y)?)
    }

    /// Every row from the top, each exactly `width * 4` bytes; nothing for an image without pixels.
    pub fn rows(&self) -> impl Iterator<Item = &'a [u8]> + use<'a> {
        let row_bytes = self.geometry.row_bytes;
        let rows = if self.geometry.is_empty() {
            0
        } else {
            usize::try_from(self.geometry.height).unwrap_or(0)
        };
        self.data
            .chunks(self.geometry.stride.max(1))
            .take(rows)
            .filter_map(move |chunk| chunk.get(..row_bytes))
    }
}
