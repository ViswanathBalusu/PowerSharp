//! The command executor, layers, blend modes, soft masks, effects and raster islands (spec 26 section 3.1).
//!
//! - [`executor`]: draws the commands of a page (T26.05.06). Layers, effects and islands follow with S26.09 and S26.10.
//! - [`pool`]: the worker threads of a context (T26.10.02).
//! - [`state`]: the open transforms and sub-lists, and the buffers that a context keeps between calls.

pub mod executor;
pub mod pool;
pub mod state;

pub use executor::{ExecuteError, Execution, execute, is_implemented};
pub use pool::Pool;
pub use state::Scratch;

// Edges of the crate graph declared by T26.01.01; the story that fills this crate removes the line it uses.
use ps_image as _;
use ps_paint as _;
use ps_simd as _;
