//! The command executor, layers, blend modes, soft masks, effects and raster islands (spec 26 section 3.1).
//!
//! - [`executor`]: draws the commands of a page (T26.05.06).
//! - `layer_stack`, `layer`: the surfaces of layers and how they are composited; [`blend`], [`operators`]: with which colors.
//! - `soft_mask`, `effects`: what is done with a finished layer before that (S26.09).
//! - `stroke_cmd`, `glyphs`, `image_cmd`: the commands with more steps than a fill; `paint`: from a paint to a shader.
//! - [`island`]: the part of a page that a raster island draws (T26.10.01).
//! - [`sizes`]: the pixel sizes that a page asks for.
//! - `caches`: what a call keeps while it draws.
//! - [`pool`]: the worker threads of a context (T26.10.02).
//! - [`state`]: the open transforms and sub-lists, and the buffers that a context keeps between calls.

pub mod blend;
mod blend_nonsep;
mod caches;
mod clip_path;
mod draw;
mod effects;
pub mod executor;
mod glyphs;
mod image_cmd;
pub mod island;
mod layer;
mod layer_stack;
pub mod operators;
mod paint;
pub mod pool;
pub mod sizes;
mod soft_mask;
pub mod state;
mod stroke_cmd;

pub use caches::ImageKey;
pub use effects::device_scale;
pub use executor::{ExecuteError, Execution, execute};
pub use island::IslandLayer;
pub use pool::Pool;
pub use ps_image::sample::Interpolation;
pub use state::Scratch;

// An edge of the crate graph declared by T26.01.01; the story that uses it removes the line.
use ps_simd as _;
