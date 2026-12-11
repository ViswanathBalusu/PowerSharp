//! Sampling, mip maps, resampling, Gaussian blur and distance transforms (spec 26 section 3.1).
//!
//! Image decoders are P2 and are not part of this crate until the decision of spec 26 open question 3.
//! Filled by story S26.08.

// Edges of the crate graph declared by T26.01.01; the story that fills this crate removes the line it uses.
use ps_simd as _;
