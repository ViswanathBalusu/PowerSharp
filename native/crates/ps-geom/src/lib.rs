//! Transforms, flattening, stroker and dasher with the semantics of `PathGeometry` (spec 26 section 3.1).
//!
//! Bottom of the crate graph: depends on no other workspace crate. Filled by stories S26.05 and S26.06.
//!
//! - [`math`]: the deterministic elementary functions.
//! - [`matrix`], [`path`], [`flatten`]: transforms, path segments and their edges in device space (spec 25 section 6.2).
//! - [`stroke`], [`dash`], [`dash_clip`], `joins`, `caps`, [`stroke_cache`]: strokes as outlines (spec 25 section 4.6).
//! - [`bounds`]: rectangles and the tight bounds of paths.
//! - [`glyph_transform`]: the quantized place of a glyph.
//! - [`budget`], [`buffer`]: the memory account of a context and its growing arrays. They are here because the stroker needs
//!   them too; `ps_raster` exports them.

pub mod bounds;
pub mod budget;
pub mod buffer;
mod caps;
pub mod dash;
pub mod dash_clip;
pub mod flatten;
pub mod glyph_transform;
mod joins;
pub mod math;
pub mod matrix;
pub mod path;
pub mod stroke;
pub mod stroke_cache;
