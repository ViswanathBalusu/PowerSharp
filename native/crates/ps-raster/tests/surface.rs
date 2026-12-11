//! Surface and image views (T26.03.01, FR-NAT-025, FR-NAT-026, FR-NAT-241).

use ps_raster::{ImageRef, SurfaceError, SurfaceGeometry, SurfaceMut};

const GUARD: usize = 64;
const PADDING: usize = 12;
const WIDTH: u32 = 5;
const HEIGHT: u32 = 7;
const ROW_BYTES: usize = WIDTH as usize * 4;
const STRIDE: usize = ROW_BYTES + PADDING;
const GUARD_BYTE: u8 = 0xA5;
const PADDING_BYTE: u8 = 0x5A;

// Helpers live in a `cfg(test)` module so that the test-only allowances of `clippy.toml` apply to them.
#[cfg(test)]
mod support {
    use super::*;

    /// A buffer with `GUARD` guard bytes before and after the rows, and `PADDING` padding bytes after each row (not after the
    /// last, which the extent does not cover, so the trailing guard follows it directly).
    pub fn guarded_buffer() -> Vec<u8> {
        let mut buffer =
            vec![GUARD_BYTE; GUARD + STRIDE * (HEIGHT as usize - 1) + ROW_BYTES + GUARD];
        for row in 0..HEIGHT as usize {
            let start = GUARD + row * STRIDE;
            buffer[start..start + ROW_BYTES].fill(0);
            if row + 1 < HEIGHT as usize {
                buffer[start + ROW_BYTES..start + STRIDE].fill(PADDING_BYTE);
            }
        }
        buffer
    }

    pub fn assert_untouched(buffer: &[u8]) {
        assert!(
            buffer[..GUARD].iter().all(|byte| *byte == GUARD_BYTE),
            "leading guard"
        );
        let tail = buffer.len() - GUARD;
        assert!(
            buffer[tail..].iter().all(|byte| *byte == GUARD_BYTE),
            "trailing guard"
        );
        for row in 0..HEIGHT as usize - 1 {
            let start = GUARD + row * STRIDE + ROW_BYTES;
            assert!(
                buffer[start..start + PADDING]
                    .iter()
                    .all(|byte| *byte == PADDING_BYTE),
                "padding after row {row}"
            );
        }
    }
}

use support::{assert_untouched, guarded_buffer};

#[test]
fn filling_every_row_leaves_guards_and_padding_unchanged() {
    let mut buffer = guarded_buffer();
    {
        // SAFETY: the pointer addresses `extent` bytes inside `buffer` (after the leading guard) and nothing else uses them.
        let mut surface = unsafe {
            SurfaceMut::from_raw_parts(buffer.as_mut_ptr().add(GUARD), WIDTH, HEIGHT, STRIDE)
        }
        .unwrap();
        let mut rows = 0;
        for row in surface.rows_mut() {
            assert_eq!(row.len(), ROW_BYTES);
            row.fill(0xFF);
            rows += 1;
        }
        assert_eq!(rows, HEIGHT);
    }

    assert_untouched(&buffer);
    for row in 0..HEIGHT as usize {
        let start = GUARD + row * STRIDE;
        assert!(buffer[start..start + ROW_BYTES].iter().all(|b| *b == 0xFF));
    }
}

#[test]
fn row_mut_addresses_exactly_one_row() {
    let mut buffer = guarded_buffer();
    {
        // SAFETY: as above.
        let mut surface = unsafe {
            SurfaceMut::from_raw_parts(buffer.as_mut_ptr().add(GUARD), WIDTH, HEIGHT, STRIDE)
        }
        .unwrap();
        surface.row_mut(HEIGHT - 1).unwrap().fill(1);
        surface.row_mut(0).unwrap().fill(2);
        assert!(surface.row_mut(HEIGHT).is_none());
        assert_eq!(surface.row(0).unwrap().len(), ROW_BYTES);
    }

    assert_untouched(&buffer);
    let last = GUARD + (HEIGHT as usize - 1) * STRIDE;
    assert!(buffer[last..last + ROW_BYTES].iter().all(|b| *b == 1));
    assert!(buffer[GUARD..GUARD + ROW_BYTES].iter().all(|b| *b == 2));
    assert!(
        buffer[GUARD + STRIDE..GUARD + STRIDE + ROW_BYTES]
            .iter()
            .all(|b| *b == 0)
    );
}

#[test]
fn an_image_exposes_rows_without_padding() {
    let mut buffer = guarded_buffer();
    for row in 0..HEIGHT as usize {
        let start = GUARD + row * STRIDE;
        buffer[start..start + ROW_BYTES].fill(row as u8 + 1);
    }

    // SAFETY: the pointer addresses `extent` readable bytes inside `buffer`, which nobody writes meanwhile.
    let image =
        unsafe { ImageRef::from_raw_parts(buffer.as_ptr().add(GUARD), WIDTH, HEIGHT, STRIDE) }
            .unwrap();

    let rows: Vec<&[u8]> = image.rows().collect();
    assert_eq!(rows.len(), HEIGHT as usize);
    for (index, row) in rows.iter().enumerate() {
        assert_eq!(row.len(), ROW_BYTES);
        assert!(row.iter().all(|byte| *byte == index as u8 + 1));
    }
    assert!(image.row(HEIGHT).is_none());
}

#[test]
fn the_geometry_follows_the_extent_formula() {
    let geometry = SurfaceGeometry::new(WIDTH, HEIGHT, STRIDE).unwrap();

    assert_eq!(geometry.row_bytes(), ROW_BYTES);
    assert_eq!(
        geometry.extent(),
        (HEIGHT as usize - 1) * STRIDE + ROW_BYTES
    );
    assert_eq!(geometry.pixel_count(), 35);
    assert!(!geometry.is_empty());
}

#[test]
fn a_stride_below_the_row_size_is_refused() {
    assert_eq!(
        SurfaceGeometry::new(WIDTH, HEIGHT, ROW_BYTES - 1),
        Err(SurfaceError::StrideTooSmall {
            stride: ROW_BYTES - 1,
            row_bytes: ROW_BYTES
        })
    );
    assert!(SurfaceGeometry::new(WIDTH, HEIGHT, ROW_BYTES).is_ok());
}

#[test]
fn an_overflowing_extent_is_refused() {
    assert_eq!(
        SurfaceGeometry::new(1, u32::MAX, usize::MAX / 2),
        Err(SurfaceError::ExtentOverflow)
    );
    // Fits `usize` but not `isize`: no slice can be that long.
    assert_eq!(
        SurfaceGeometry::new(1, 3, isize::MAX as usize),
        Err(SurfaceError::ExtentOverflow)
    );
}

#[test]
fn null_pixels_are_refused_unless_there_are_no_pixels() {
    // SAFETY: a null pointer is refused before it is read.
    let refused = unsafe { SurfaceMut::from_raw_parts(core::ptr::null_mut(), 2, 2, 8) };
    assert_eq!(refused.unwrap_err(), SurfaceError::NullPixels);

    // SAFETY: a surface without pixels reads nothing.
    let mut zero_width =
        unsafe { SurfaceMut::from_raw_parts(core::ptr::null_mut(), 0, 9, 0) }.unwrap();
    // SAFETY: as above.
    let zero_height = unsafe { ImageRef::from_raw_parts(core::ptr::null(), 9, 0, 36) }.unwrap();
    assert!(zero_width.geometry().is_empty());
    assert_eq!(zero_width.rows_mut().count(), 0);
    assert!(zero_width.row(0).is_none());
    assert_eq!(zero_height.rows().count(), 0);
}
