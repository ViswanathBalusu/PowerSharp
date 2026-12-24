//! Coverage accumulation, fill rules, clip masks and span compositing (spec 26 section 3.1).
//!
//! The memory side, on which every kernel stands:
//!
//! - [`surface`]: [`SurfaceMut`] and [`ImageRef`], the safe views of caller-owned premultiplied RGBA8 pixels (FR-NAT-026).
//!   A kernel sees rows of exactly `width * 4` bytes and cannot address row padding, other memory or anything after the
//!   call returns.
//! - [`ps_geom::budget`]: [`Budget`], the per-context memory account with fallible, accounted allocation (FR-NAT-032,
//!   FR-NAT-241, FR-NAT-242).
//! - [`bands`]: [`Crew`], the threads of a call, and the bands of rows that they share (FR-NAT-068).
//! - [`cancel`]: [`Cancel`], the one way the core polls the cancel flag of a call (FR-NAT-030).
//!
//! The coverage of a path (spec 25 section 6.3), step by step and bit-identical to the managed rasterizer:
//!
//! - [`fixed`]: the 24.8 fixed-point format.
//! - [`edges`]: clipping to the box of the fill and conversion to fixed point.
//! - [`cells`]: the cover and area of every pixel that an edge touches; [`aliased`]: the crossings of the pixel centres.
//! - [`sweep`]: the running sum of a row, and [`PathCoverage`], which runs all steps in reused buffers.
//! - [`fill_rule`]: signed to 8-bit coverage.
//! - [`ps_geom::buffer`]: [`Buffer`], the accounted memory that these steps reuse.
//!
//! What uses the coverage:
//!
//! - [`clip`], [`mask`]: the clip stack and its 8-bit masks.
//! - [`glyph_mask_cache`]: the coverage of glyphs that come again.
//! - [`hairline`]: which strokes are drawn one pixel wide.
//! - [`plane`]: [`Plane`], the pixels of a layer or of a step of an effect.
//! - [`div255`], [`span`]: the 8-bit product and source-over compositing of a color or a shader.

pub mod aliased;
pub mod bands;
pub mod cancel;
pub mod cells;
pub mod clip;
pub mod div255;
pub mod edges;
pub mod fill_rule;
pub mod fixed;
pub mod glyph_mask_cache;
pub mod hairline;
pub mod mask;
pub mod plane;
pub mod span;
pub mod surface;
pub mod sweep;

pub use bands::{Alone, Crew};
pub use cancel::{Cancel, Cancelled};
pub use clip::ClipStack;
pub use edges::PixelBox;
pub use fill_rule::FillRule;
pub use mask::Mask;
pub use plane::Plane;
pub use ps_geom::budget::{ACCOUNTING_THRESHOLD_BYTES, Budget, BudgetError, BudgetedBuf, Charge};
pub use ps_geom::buffer::Buffer;
pub use ps_geom::{budget, buffer};
/// The kernels, for the crates above that do not name the crate.
pub use ps_simd as simd;
pub use span::{PixelColor, Shader, Source};
pub use surface::{BYTES_PER_PIXEL, ImageRef, SurfaceError, SurfaceGeometry, SurfaceMut};
pub use sweep::{FillOptions, PathCoverage, RasterError, Span};
