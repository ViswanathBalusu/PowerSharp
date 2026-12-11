//! Target and image descriptors (spec 26 FR-NAT-025, FR-NAT-026, FR-NAT-241; T26.03.01).
//!
//! [`PsSurfaceDesc`] and [`PsImageDesc`] are validated on entry, in this order:
//!
//! 1. `format` is [`PS_FORMAT_RGBA8_PREMUL`], the only 1.0 format, else `PS_ERR_INVALID_ARGUMENT`;
//! 2. `pixels` is not null unless `width` or `height` is 0, else `PS_ERR_INVALID_ARGUMENT`;
//! 3. `stride >= width * 4`, else `PS_ERR_INVALID_ARGUMENT`;
//! 4. the extent `(height - 1) * stride + width * 4` is computed with checked arithmetic (and must fit `isize`), else
//!    `PS_ERR_LIMIT`.
//!
//! [`describe_surface`] and [`describe_image`] run these checks without touching memory, so a caller can apply the limits of
//! [`crate::limits`] before anything is read or written. [`surface_mut`] and [`image_ref`] repeat them and then convert the
//! raw pointer once, inside `ps-raster`, into a [`SurfaceMut`] or [`ImageRef`] whose rows are slices of exactly `width * 4`
//! bytes: kernels cannot address padding, other rows or the memory after the call returns.

use ps_raster::{ImageRef, SurfaceError, SurfaceGeometry, SurfaceMut};

use crate::abi_types::{PS_FORMAT_RGBA8_PREMUL, PsImageDesc, PsSurfaceDesc};
use crate::error::Error;

/// Maps a refusal of `ps-raster` to its status: an overflow is a limit, anything else an invalid argument.
fn surface_error(what: &str, error: SurfaceError) -> Error {
    match error {
        SurfaceError::NullPixels => {
            Error::invalid_argument(format!("{what}: pixels is null but the size is not 0"))
        }
        SurfaceError::StrideTooSmall { stride, row_bytes } => Error::invalid_argument(format!(
            "{what}: stride {stride} is below width * 4 = {row_bytes}"
        )),
        SurfaceError::ExtentOverflow => Error::limit(format!(
            "{what}: the extent (height - 1) * stride + width * 4 overflows"
        )),
    }
}

fn check_format(what: &str, format: u32) -> Result<(), Error> {
    if format == PS_FORMAT_RGBA8_PREMUL {
        Ok(())
    } else {
        Err(Error::invalid_argument(format!(
            "{what}: format {format} is not PS_FORMAT_RGBA8_PREMUL (1)"
        )))
    }
}

/// The checked numbers of one description, with the null check of the pixel pointer.
fn describe(
    what: &str,
    pixels_null: bool,
    width: u32,
    height: u32,
    stride: usize,
    format: u32,
) -> Result<SurfaceGeometry, Error> {
    check_format(what, format)?;
    if pixels_null && width != 0 && height != 0 {
        return Err(surface_error(what, SurfaceError::NullPixels));
    }
    SurfaceGeometry::new(width, height, stride).map_err(|error| surface_error(what, error))
}

/// Validates a target description without reading or writing any pixel.
///
/// # Errors
///
/// See the module comment.
pub fn describe_surface(what: &str, desc: &PsSurfaceDesc) -> Result<SurfaceGeometry, Error> {
    describe(
        what,
        desc.pixels.is_null(),
        desc.width,
        desc.height,
        desc.stride,
        desc.format,
    )
}

/// Validates an image description without reading any pixel.
///
/// # Errors
///
/// See the module comment.
pub fn describe_image(what: &str, desc: &PsImageDesc) -> Result<SurfaceGeometry, Error> {
    describe(
        what,
        desc.pixels.is_null(),
        desc.width,
        desc.height,
        desc.stride,
        desc.format,
    )
}

/// Validates `desc` and returns the writable view of its rows.
///
/// # Errors
///
/// See the module comment.
///
/// # Safety
///
/// Unless the surface has no pixels, `desc.pixels` must be valid for reads and writes of the extent that
/// [`describe_surface`] reports, for `'a` (the duration of the call), and nothing else may access those bytes meanwhile.
pub unsafe fn surface_mut<'a>(what: &str, desc: &PsSurfaceDesc) -> Result<SurfaceMut<'a>, Error> {
    describe_surface(what, desc)?;
    // SAFETY: the validation above passed; the memory contract is part of this function's contract.
    unsafe { SurfaceMut::from_raw_parts(desc.pixels, desc.width, desc.height, desc.stride) }
        .map_err(|error| surface_error(what, error))
}

/// Validates `desc` and returns the read-only view of its rows.
///
/// # Errors
///
/// See the module comment.
///
/// # Safety
///
/// Unless the image has no pixels, `desc.pixels` must be valid for reads of the extent that [`describe_image`] reports, for
/// `'a` (until the image is released), and nothing may write to those bytes meanwhile.
pub unsafe fn image_ref<'a>(what: &str, desc: &PsImageDesc) -> Result<ImageRef<'a>, Error> {
    describe_image(what, desc)?;
    // SAFETY: the validation above passed; the memory contract is part of this function's contract.
    unsafe { ImageRef::from_raw_parts(desc.pixels, desc.width, desc.height, desc.stride) }
        .map_err(|error| surface_error(what, error))
}

/// Copies the description a caller's `PsSurfaceDesc*` points to (the library reads the struct, never keeps the pointer).
///
/// # Errors
///
/// `PS_ERR_INVALID_ARGUMENT` when the pointer is null or misaligned.
///
/// # Safety
///
/// `target` must be null or valid for the read of one [`PsSurfaceDesc`].
pub unsafe fn read_surface_desc(
    what: &str,
    target: *const PsSurfaceDesc,
) -> Result<PsSurfaceDesc, Error> {
    if target.is_null() {
        return Err(Error::invalid_argument(format!("{what}: target is null")));
    }
    if !target.is_aligned() {
        return Err(Error::invalid_argument(format!(
            "{what}: target is not aligned"
        )));
    }
    // SAFETY: not null and aligned, and the caller guarantees the read.
    Ok(unsafe { target.read() })
}

/// Copies the description a caller's `PsImageDesc*` points to.
///
/// # Errors
///
/// `PS_ERR_INVALID_ARGUMENT` when the pointer is null or misaligned.
///
/// # Safety
///
/// `image` must be null or valid for the read of one [`PsImageDesc`].
pub unsafe fn read_image_desc(what: &str, image: *const PsImageDesc) -> Result<PsImageDesc, Error> {
    if image.is_null() {
        return Err(Error::invalid_argument(format!("{what}: image is null")));
    }
    if !image.is_aligned() {
        return Err(Error::invalid_argument(format!(
            "{what}: image is not aligned"
        )));
    }
    // SAFETY: not null and aligned, and the caller guarantees the read.
    Ok(unsafe { image.read() })
}
