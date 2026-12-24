//! The entry points `resample` and `blur` (T26.08.04, T26.08.05, FR-NAT-070).
//!
//! Both check the context, the descriptions, the pixel limit and the numbers before the first pixel. Neither has a cancel flag in
//! ABI 1.0, so a call runs to its end.

use ps_image::resample::Filter;
use ps_raster::{Alone, Cancel, RasterError};

use crate::abi_types::{PsContext, PsImageDesc, PsSurfaceDesc};
use crate::error::Error;
use crate::{context, limits, surface};

fn kernel_error(error: RasterError, what: &str) -> Error {
    match error {
        RasterError::Budget(error) => limits::budget_error(error, what),
        RasterError::Cancelled => ps_raster::Cancelled.into(),
    }
}

/// `resample`.
///
/// # Errors
///
/// `PS_ERR_INVALID_ARGUMENT` for a null handle, a wrong description, an empty image, an unknown filter or a target in the memory of
/// the source; `PS_ERR_LIMIT` for images above `max_pixels` and buffers above the memory budget.
///
/// # Safety
///
/// `ctx` must satisfy [`context::acquire`]. `source` and `target` must be null or valid for the reads of
/// [`surface::read_image_desc`] and [`surface::read_surface_desc`]; their pixels must satisfy [`surface::image_ref`] and
/// [`surface::surface_mut`], where memory that both describe is refused before it is used.
pub(crate) unsafe fn resample(
    ctx: *const PsContext,
    source: *const PsImageDesc,
    target: *const PsSurfaceDesc,
    filter: u32,
) -> Result<(), Error> {
    let what = "resample";
    // SAFETY: part of this function's contract.
    let held = unsafe { context::acquire(ctx) }?;
    let context = held.context();
    // SAFETY: as above, for the two descriptions.
    let (source, target) = unsafe {
        (
            surface::read_image_desc(what, source)?,
            surface::read_surface_desc(what, target)?,
        )
    };
    let from = surface::describe_image("resample: source", &source)?;
    let to = surface::describe_surface("resample: target", &target)?;
    for geometry in [&from, &to] {
        if geometry.is_empty() {
            return Err(Error::invalid_argument("resample: an image has no pixels"));
        }
        context
            .resolved_limits()
            .check_page(geometry.pixel_count())?;
    }
    let Some(filter) = Filter::from_abi(filter) else {
        return Err(Error::invalid_argument(format!(
            "resample: filter {filter} is not one of 0 to 5"
        )));
    };
    let (read, written) = (source.pixels.addr(), target.pixels.addr());
    if read < written.saturating_add(to.extent()) && written < read.saturating_add(from.extent()) {
        return Err(Error::invalid_argument(
            "resample: the target overlaps the source",
        ));
    }
    // SAFETY: both descriptions passed the checks, their memory is valid by this function's contract, and it does not overlap.
    let (source, mut target) = unsafe {
        (
            surface::image_ref(what, &source)?,
            surface::surface_mut(what, &target)?,
        )
    };
    ps_image::resample::resample(
        &source,
        &mut target,
        filter,
        context.budget(),
        Cancel::NEVER,
    )
    .map_err(|error| kernel_error(error, what))
}

/// `blur`.
///
/// # Errors
///
/// `PS_ERR_INVALID_ARGUMENT` for a null handle, a wrong description and a standard deviation that is negative or not finite;
/// `PS_ERR_LIMIT` for an image above `max_pixels` and buffers above the memory budget. The image is unchanged then.
///
/// # Safety
///
/// `ctx` must satisfy [`context::acquire`]. `image` must be null or valid for the read of [`surface::read_surface_desc`], and its
/// pixels must satisfy [`surface::surface_mut`].
pub(crate) unsafe fn blur(
    ctx: *const PsContext,
    image: *const PsSurfaceDesc,
    sigma_x: f32,
    sigma_y: f32,
) -> Result<(), Error> {
    let what = "blur";
    // SAFETY: part of this function's contract.
    let held = unsafe { context::acquire(ctx) }?;
    let context = held.context();
    // SAFETY: as above, for the description.
    let desc = unsafe { surface::read_surface_desc(what, image) }?;
    let geometry = surface::describe_surface(what, &desc)?;
    context
        .resolved_limits()
        .check_page(geometry.pixel_count())?;
    for (name, sigma) in [("sigma_x", sigma_x), ("sigma_y", sigma_y)] {
        if !sigma.is_finite() || sigma < 0.0 {
            return Err(Error::invalid_argument(format!(
                "blur: {name} {sigma} is not a finite number of at least 0"
            )));
        }
    }
    // SAFETY: the description passed the checks, and the memory contract is part of this function's contract.
    let mut image = unsafe { surface::surface_mut(what, &desc) }?;
    ps_image::blur::blur(
        &mut image,
        f64::from(sigma_x),
        f64::from(sigma_y),
        context.budget(),
        &Alone,
        Cancel::NEVER,
    )
    .map_err(|error| kernel_error(error, what))
}
