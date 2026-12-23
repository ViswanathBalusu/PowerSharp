//! The command executor, layers, blend modes, soft masks, effects and raster islands (spec 26 section 3.1).
//!
//! - [`executor`]: draws the commands of a page (T26.05.06). Layers, effects and islands follow with S26.09 and S26.10.
//! - `stroke_cmd`, `glyphs`, `image_cmd`: the commands with more steps than a fill; `paint`: from a paint to a shader.
//! - [`sizes`]: the pixel sizes that a page asks for.
//! - `caches`: what a call keeps while it draws.
//! - [`pool`]: the worker threads of a context (T26.10.02).
//! - [`state`]: the open transforms and sub-lists, and the buffers that a context keeps between calls.

mod caches;
mod clip_path;
mod draw;
pub mod executor;
mod glyphs;
mod image_cmd;
mod paint;
pub mod pool;
pub mod sizes;
pub mod state;
mod stroke_cmd;

pub use caches::ImageKey;
pub use executor::{ExecuteError, Execution, execute, is_implemented};
pub use pool::Pool;
pub use ps_image::sample::Interpolation;
pub use state::Scratch;

// An edge of the crate graph declared by T26.01.01; the story that uses it removes the line.
use ps_simd as _;
