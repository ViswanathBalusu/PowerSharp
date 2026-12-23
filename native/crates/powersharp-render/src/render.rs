//! `render_page` and `render_island` up to the first pixel (spec 26 FR-NAT-025 to FR-NAT-030, FR-NAT-072, FR-NAT-073,
//! FR-NAT-242; T26.03.01, T26.03.02, T26.03.05).
//!
//! A call goes through these steps, and the first of 1 to 5 that fails ends it with the target unchanged:
//!
//! 1. the handles, the target description, its pixel limit, the parameters and the callbacks are validated;
//! 2. the memory of the display list is charged to the budget of the context for the length of the call, because the list
//!    belongs to no context (FR-NAT-031);
//! 3. [`prefetch::scan`] walks the commands: layer limits, the images with their sizes, and the glyph outlines;
//! 4. [`GlyphCache::prefetch`](crate::glyph_cache::GlyphCache::prefetch) calls `get_glyph_outline` for the outlines that
//!    neither the list nor the context has;
//! 5. [`ImageTable::fetch`] calls `get_image`; the table releases the images however the call ends.
//!
//! 6. [`ps_compose::execute`] draws. A list with a feature that it does not have yet, and every island, is
//!    `PS_ERR_UNSUPPORTED` before that. From here on a call that fails (`PS_ERR_CANCELLED`, `PS_ERR_LIMIT`,
//!    `PS_ERR_OUT_OF_MEMORY`) leaves a part of the page on the target.
//!
//! The background of the page is not drawn here: the binding fills the target before the call, as the managed backend does
//! before its executor.

use ps_compose::{ExecuteError, Execution, ImageKey, Interpolation, execute, is_implemented};
use ps_dl::{Command, DisplayList, FeatureSet, Matrix, PaintKind, Segments};
use ps_raster::RasterError;

use crate::abi_types::{
    PS_ISLAND_INCLUDE_BACKDROP, PS_RENDER_ANTIALIAS, PS_RENDER_TRANSPARENT_BACKGROUND, PsCallbacks,
    PsContext, PsDisplayList, PsIslandParams, PsRenderParams, PsSurfaceDesc,
};
use crate::callbacks::{Callbacks, ImageTable, read_sized};
use crate::error::Error;
use crate::prefetch::{self, Extent};
use crate::{context, handles, limits, surface};

/// The highest `interpolation_override`: 1 + `ImageInterpolation.HighQuality`.
const MAX_INTERPOLATION_OVERRIDE: u32 = 4;

/// The most commands that a page may draw. The walk of [`prefetch`] refuses fewer already, but where it compares clips in
/// `f64` and the executor in `f32`, a sub-list can count for one and not for the other.
const MAX_COMMANDS: u64 = 2 * prefetch::MAX_WORK;

/// What a call draws.
#[derive(Debug, Clone, Copy)]
struct Selection {
    device: Matrix,
    extent: Extent,
    /// The flags of `render_page`; `None` for an island.
    page_flags: Option<u32>,
    interpolation: Option<Interpolation>,
}

/// The interpolation of an `interpolation_override`: 1 + the `ImageInterpolation`, or 0 for none.
const fn interpolation(value: u32) -> Option<Interpolation> {
    match value {
        1 => Some(Interpolation::Bilinear),
        2 => Some(Interpolation::Nearest),
        3 => Some(Interpolation::Bicubic),
        4 => Some(Interpolation::HighQuality),
        _ => None,
    }
}

/// The arguments that both entries have.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Arguments {
    /// The context.
    pub(crate) ctx: *const PsContext,
    /// The display list.
    pub(crate) list: *const PsDisplayList,
    /// The callbacks.
    pub(crate) callbacks: *const PsCallbacks,
    /// The target.
    pub(crate) target: *const PsSurfaceDesc,
}

fn check_matrix(what: &str, matrix: &Matrix) -> Result<(), Error> {
    if matrix.iter().all(|value| value.is_finite()) {
        Ok(())
    } else {
        Err(Error::invalid_argument(format!(
            "{what}: device_transform has an entry that is not finite"
        )))
    }
}

/// What `layer_command_index` selects.
fn island_extent(what: &str, list: &DisplayList, params: &PsIslandParams) -> Result<Extent, Error> {
    if params.layer_command_index == -1 {
        return Ok(Extent::Page);
    }
    let index = params.layer_command_index;
    let command = u32::try_from(index).ok().filter(|&command| {
        let found = usize::try_from(command)
            .ok()
            .and_then(|command| list.page_commands().nth(command));
        matches!(found, Some(Command::PushLayer(_)))
    });
    match command {
        Some(command) => Ok(Extent::Layer {
            command,
            backdrop: params.flags & PS_ISLAND_INCLUDE_BACKDROP != 0,
        }),
        None => Err(Error::invalid_argument(format!(
            "{what}: layer_command_index {index} is not a PushLayer command of the page"
        ))),
    }
}

/// `render_page`.
///
/// # Errors
///
/// See the module comment.
///
/// # Safety
///
/// The handles of `arguments` must satisfy [`handles::kind_of`], and stay live during the call. `params`,
/// `callbacks` and `target` must be null or valid for the reads of [`read_sized`], [`Callbacks::read`] and
/// [`surface::read_surface_desc`]; the pixels of the target must satisfy [`surface::surface_mut`].
pub(crate) unsafe fn render_page(
    arguments: Arguments,
    params: *const PsRenderParams,
) -> Result<(), Error> {
    let what = "render_page";
    let select = |_: &DisplayList| {
        // SAFETY: part of this function's contract; the struct consists of numbers.
        let params = unsafe { read_sized(&format!("{what}: params"), params) }?;
        if params.interpolation_override > MAX_INTERPOLATION_OVERRIDE {
            return Err(Error::invalid_argument(format!(
                "{what}: interpolation_override {} is above {MAX_INTERPOLATION_OVERRIDE}",
                params.interpolation_override
            )));
        }
        Ok(Selection {
            device: params.device_transform,
            extent: Extent::Page,
            page_flags: Some(params.flags),
            interpolation: interpolation(params.interpolation_override),
        })
    };
    // SAFETY: the contract of `render` is part of this function's contract.
    unsafe { render(what, arguments, limits::ResolvedLimits::check_page, select) }
}

/// `render_island`.
///
/// # Errors
///
/// See the module comment; also `PS_ERR_INVALID_ARGUMENT` when `layer_command_index` is neither -1 nor the index of a
/// `PushLayer` command of the page.
///
/// # Safety
///
/// As for [`render_page`].
pub(crate) unsafe fn render_island(
    arguments: Arguments,
    params: *const PsIslandParams,
) -> Result<(), Error> {
    let what = "render_island";
    let select = |list: &DisplayList| {
        // SAFETY: part of this function's contract; the struct consists of numbers.
        let params = unsafe { read_sized(&format!("{what}: params"), params) }?;
        let extent = island_extent(what, list, &params)?;
        Ok(Selection {
            device: params.device_transform,
            extent,
            page_flags: None,
            interpolation: None,
        })
    };
    // SAFETY: the contract of `render` is part of this function's contract.
    unsafe {
        render(
            what,
            arguments,
            limits::ResolvedLimits::check_island,
            select,
        )
    }
}

/// Refuses what no part of the core draws yet, before any callback; the binding then renders the page with the managed
/// backend (FR-NAT-094).
fn check_features(what: &str, features: &FeatureSet) -> Result<(), Error> {
    let feature = if features.has_paint(PaintKind::SweepGradient) {
        "sweep gradients"
    } else if features.has_other_operators() {
        "composite operators other than SourceOver"
    } else {
        return Ok(());
    };
    Err(Error::unsupported(format!(
        "{what}: {feature} are not implemented yet"
    )))
}

/// The steps of the module comment.
///
/// # Safety
///
/// As for [`render_page`], without `params`.
unsafe fn render(
    what: &str,
    arguments: Arguments,
    check_target: fn(&limits::ResolvedLimits, u64) -> Result<(), Error>,
    select: impl FnOnce(&DisplayList) -> Result<Selection, Error>,
) -> Result<(), Error> {
    // SAFETY: the contract of `acquire` is part of this function's contract.
    let mut held = unsafe { context::acquire(arguments.ctx) }?;
    let context = held.context();
    // SAFETY: as above, for `list_ref`.
    let handle = unsafe { handles::list_ref(arguments.list) }?;
    let list = handle.list();
    // SAFETY: the target is null or readable (this function's contract).
    let desc = unsafe { surface::read_surface_desc(what, arguments.target) }?;
    let geometry = surface::describe_surface(what, &desc)?;
    let limits = context.resolved_limits();
    check_target(limits, geometry.pixel_count())?;
    // SAFETY: the description passed the checks above; the memory contract is part of this function's contract. The view
    // ends with this function: no pointer into the caller's memory survives it (FR-NAT-025).
    let mut surface = unsafe { surface::surface_mut(what, &desc) }?;
    let Selection {
        device,
        extent,
        page_flags,
        interpolation,
    } = select(list)?;
    check_matrix(what, &device)?;
    // SAFETY: part of this function's contract; the copy does not outlive the call.
    let callbacks = unsafe { Callbacks::read(what, arguments.callbacks) }?;

    let budget = context.budget();
    let _list_charge = held.charge(list.memory_bytes(), "display list")?;
    check_features(what, &list.features)?;
    let needs = prefetch::scan(
        list,
        limits,
        budget,
        callbacks.cancel(),
        &device,
        (desc.width, desc.height),
        extent,
    )?;
    let (glyphs, sink) = held.parts();
    glyphs.prefetch(handle, needs.outlines(), &callbacks, sink, budget)?;
    let table = ImageTable::fetch(&callbacks, needs.images())?;
    let Some(flags) = page_flags.filter(|_| is_implemented(&list.features)) else {
        return Err(Error::unsupported(format!(
            "{what}: a feature of the list is not implemented yet"
        )));
    };
    let (scratch, glyphs) = held.drawing();
    let outline = |outline| {
        glyphs
            .get(handle, outline)
            .map(|outline| Segments::new(&outline.verbs, &outline.points))
    };
    let image = |key: ImageKey| table.get(key);
    let execution = Execution {
        list,
        outlines: &outline,
        images: &image,
        interpolation,
        transform: ps_geom::matrix::Matrix(device),
        antialias: flags & PS_RENDER_ANTIALIAS != 0,
        skip_background: flags & PS_RENDER_TRANSPARENT_BACKGROUND != 0,
        max_depth: limits.max_layer_depth,
        max_commands: MAX_COMMANDS,
        max_pixels: limits.max_pixels,
        max_layer_pixels: limits.max_layer_pixels,
        budget,
        cancel: callbacks.cancel(),
    };
    execute(&execution, scratch, &mut surface).map_err(|error| match error {
        ExecuteError::Raster(RasterError::Budget(error)) => limits::budget_error(error, "drawing"),
        ExecuteError::Raster(RasterError::Cancelled) => ps_raster::Cancelled.into(),
        ExecuteError::TooManyCommands => Error::limit(format!(
            "{what}: the page executes more than {MAX_COMMANDS} commands"
        )),
        // The walk refuses these before the first pixel; this is for a rounding on which the two disagree.
        ExecuteError::Unsupported(feature) => {
            Error::unsupported(format!("{what}: {feature} are not drawn by the core"))
        }
        ExecuteError::MissingImage(ImageKey {
            image,
            width,
            height,
        }) => Error::unsupported(format!(
            "{what}: image {image} was not requested at {width} x {height} pixels"
        )),
    })
}
