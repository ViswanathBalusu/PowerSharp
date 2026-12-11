//! Coverage accumulation, fill rules, clip masks and span compositing (spec 26 section 3.1).
//!
//! Filled by story S26.05.

// Edges of the crate graph declared by T26.01.01; the story that fills this crate removes the line it uses.
use ps_geom as _;
use ps_simd as _;
