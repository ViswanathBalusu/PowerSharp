//! Coverage accumulation, fill rules, clip masks and span compositing (spec 26 section 3.1).
//!
//! What exists so far is the memory side every kernel stands on:
//!
//! - [`surface`]: [`SurfaceMut`] and [`ImageRef`], the safe views of caller-owned premultiplied RGBA8 pixels (FR-NAT-026).
//!   A kernel sees rows of exactly `width * 4` bytes and cannot address row padding, other memory or anything after the
//!   call returns.
//! - [`budget`]: [`Budget`], the per-context memory account with fallible, accounted allocation (FR-NAT-032,
//!   FR-NAT-241, FR-NAT-242).
//!
//! The rasterizer itself is filled by story S26.05.

// Edges of the crate graph declared by T26.01.01; the story that fills this crate removes the line it uses.
use ps_geom as _;
use ps_simd as _;

pub mod budget;
pub mod surface;

pub use budget::{ACCOUNTING_THRESHOLD_BYTES, Budget, BudgetError, BudgetedBuf, Charge};
pub use surface::{BYTES_PER_PIXEL, ImageRef, SurfaceError, SurfaceGeometry, SurfaceMut};
