//! The choice of the kernels (FR-NAT-150, FR-NAT-152).

#[cfg(any(
    target_arch = "x86_64",
    all(target_arch = "aarch64", target_endian = "little")
))]
use crate::detect;
use crate::kernels::Kernels;
use crate::scalar;

/// An instruction set with kernels.
#[derive(Debug, Clone, Copy, PartialEq, Eq, PartialOrd, Ord)]
pub enum Level {
    /// No SIMD instructions by hand. The reference.
    Scalar,
    /// SSE4.1.
    Sse41,
    /// AVX2.
    Avx2,
    /// AVX-512.
    Avx512,
    /// NEON.
    Neon,
}

impl Level {
    /// Every level, the lowest first.
    pub const ALL: [Self; 5] = [
        Self::Scalar,
        Self::Sse41,
        Self::Avx2,
        Self::Avx512,
        Self::Neon,
    ];
}

impl Kernels {
    /// The kernels of a level; `None` when the CPU lacks it or this build has none for it.
    #[must_use]
    pub fn of(level: Level) -> Option<&'static Self> {
        match level {
            Level::Scalar => Some(&scalar::KERNELS),
            #[cfg(all(target_arch = "aarch64", target_endian = "little"))]
            Level::Neon if detect::features() & detect::NEON != 0 => Some(&crate::aarch64::KERNELS),
            #[cfg(target_arch = "x86_64")]
            Level::Sse41 if detect::features() & detect::SSE41 != 0 => {
                Some(&crate::x86::sse41::KERNELS)
            }
            #[cfg(target_arch = "x86_64")]
            Level::Avx2 if detect::features() & detect::AVX2 != 0 => {
                Some(&crate::x86::avx2::KERNELS)
            }
            _ => None,
        }
    }

    /// The kernels of the highest level that there is.
    #[must_use]
    pub fn best() -> &'static Self {
        let mut levels = Level::ALL.into_iter().rev();
        levels.find_map(Self::of).unwrap_or(&scalar::KERNELS)
    }
}
