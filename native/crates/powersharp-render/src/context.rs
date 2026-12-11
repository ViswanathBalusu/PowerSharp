//! `PsContext`: the opaque, single-threaded rendering context (spec 26 FR-NAT-024, FR-NAT-021, FR-NAT-031).
//!
//! `context_create` copies the 1.0 fields of the caller's [`PsContextOptions`] into a heap-allocated [`PsContext`] that
//! also holds the error slot `last_error` reads (FR-NAT-023). The options struct is borrowed for the call only
//! (FR-NAT-025): the context keeps a copy of the values and no pointer to the caller's memory.
//!
//! # Options sizes (FR-NAT-021)
//!
//! `options.size` is `sizeof(PsContextOptions)` as the caller compiled it. A size below the 1.0 size is refused with
//! `PS_ERR_INVALID_ARGUMENT`; a larger size is accepted and only the 1.0 fields are read, so a binding built against a
//! later minor version can talk to this library (the trailing bytes are ignored whatever they hold).
//!
//! # Limits
//!
//! The values are stored as given in [`Limits`] and resolved once into [`ResolvedLimits`] (0 selects the chapter 25
//! default); `max_threads` above 64 and a negative or non-finite `max_effect_radius_px` are refused with
//! `PS_ERR_INVALID_ARGUMENT` (T26.03.05, see [`crate::limits`]). A value that no field accepts yet (for example a
//! `simd_override` above 5) is not an error here. The context also owns the [`Budget`] that accounts its native buffers of
//! 4 KB or more against `memory_budget_bytes` (FR-NAT-242).
//!
//! # Threads (FR-NAT-031)
//!
//! A context is used by one thread at a time; the binding serializes calls per context. Nothing here locks.

use core::ptr;

use ps_raster::Budget;

use crate::abi_types::PsContextOptions;
use crate::error::{Error, ErrorSlot};
use crate::handles::{self, CONTEXT_TAG, HandleKind, RELEASED_TAG};
use crate::limits::{self, ResolvedLimits};

/// The limits and options of a context, copied from [`PsContextOptions`] (FR-NAT-072, FR-NAT-152).
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Limits {
    /// Threads a render may use, including the calling one (FR-NAT-068).
    pub max_threads: u32,
    /// Largest target in pixels.
    pub max_pixels: u64,
    /// Deepest nesting of layers before they are flattened.
    pub max_layer_depth: u32,
    /// Largest layer in pixels.
    pub max_layer_pixels: u64,
    /// Largest raster island in pixels.
    pub max_island_pixels: u64,
    /// Native memory a call may use, in bytes (FR-NAT-242).
    pub memory_budget_bytes: u64,
    /// Largest effect radius in device pixels.
    pub max_effect_radius_px: f32,
    /// 0 auto, 1 scalar, 2 sse41, 3 avx2, 4 avx512, 5 neon (tests only).
    pub simd_override: u32,
}

impl Limits {
    /// No value supplied: what a context built with [`PsContext::new`] holds.
    pub const UNSET: Self = Self {
        max_threads: 0,
        max_pixels: 0,
        max_layer_depth: 0,
        max_layer_pixels: 0,
        max_island_pixels: 0,
        memory_budget_bytes: 0,
        max_effect_radius_px: 0.0,
        simd_override: 0,
    };

    /// The limits of the 1.0 fields of `options`.
    #[must_use]
    pub const fn from_options(options: &PsContextOptions) -> Self {
        Self {
            max_threads: options.max_threads,
            max_pixels: options.max_pixels,
            max_layer_depth: options.max_layer_depth,
            max_layer_pixels: options.max_layer_pixels,
            max_island_pixels: options.max_island_pixels,
            memory_budget_bytes: options.memory_budget_bytes,
            max_effect_radius_px: options.max_effect_radius_px,
            simd_override: options.simd_override,
        }
    }
}

/// Opaque, single-threaded rendering context (FR-NAT-024, FR-NAT-031).
///
/// It starts with the handle tag (see [`crate::handles`]) and holds the limits, the memory account and the error slot that
/// `last_error` reads.
#[repr(C)]
#[derive(Debug)]
pub struct PsContext {
    tag: u64,
    limits: Limits,
    resolved: ResolvedLimits,
    budget: Budget,
    errors: ErrorSlot,
}

impl PsContext {
    /// A context with [`Limits::UNSET`] and an empty error slot.
    #[must_use]
    pub fn new() -> Self {
        Self::with_limits(Limits::UNSET)
    }

    /// A context with the given limits and an empty error slot.
    #[must_use]
    pub fn with_limits(limits: Limits) -> Self {
        let resolved = ResolvedLimits::resolve(&limits);
        Self {
            tag: CONTEXT_TAG,
            limits,
            budget: Budget::new(resolved.memory_budget_bytes),
            resolved,
            errors: ErrorSlot::new(),
        }
    }

    /// The limits this context was created with.
    #[must_use]
    pub const fn limits(&self) -> &Limits {
        &self.limits
    }

    /// The limits with every 0 replaced by its default.
    #[must_use]
    pub const fn resolved_limits(&self) -> &ResolvedLimits {
        &self.resolved
    }

    /// The account of this context's native buffers of 4 KB or more (FR-NAT-242).
    #[must_use]
    pub const fn budget(&self) -> &Budget {
        &self.budget
    }

    /// Allocates a zeroed `width * height * 4` byte surface (a layer, mask or tile) against the memory budget.
    ///
    /// # Errors
    ///
    /// `PS_ERR_LIMIT` with the token `memory_budget_bytes` when the budget does not allow it (nothing is allocated) or the
    /// size overflows, `PS_ERR_OUT_OF_MEMORY` when the allocator refuses.
    pub fn alloc_surface(
        &self,
        width: u32,
        height: u32,
    ) -> Result<ps_raster::BudgetedBuf<'_>, Error> {
        self.budget
            .alloc_surface(width, height)
            .map_err(|error| limits::budget_error(error, "surface"))
    }

    /// The slot that [`crate::ffi::entry`] writes failures to and `last_error` reads from.
    #[must_use]
    pub const fn error_slot(&self) -> &ErrorSlot {
        &self.errors
    }

    /// Marks the context as released. The store is volatile so that it survives the free that follows.
    pub(crate) fn retire(&mut self) {
        // SAFETY: `self.tag` is a valid, aligned, exclusively borrowed `u64`.
        unsafe { ptr::write_volatile(&raw mut self.tag, RELEASED_TAG) };
    }
}

impl Default for PsContext {
    fn default() -> Self {
        Self::new()
    }
}

/// Reads the 1.0 fields of `options` after checking the pointer and the size (FR-NAT-021).
///
/// # Safety
///
/// `options` must be null or point to a struct whose `size` field is readable and, when `size` is at least the 1.0 size,
/// whose first `size_of::<PsContextOptions>()` bytes are readable.
unsafe fn read_options(options: *const PsContextOptions) -> Result<PsContextOptions, Error> {
    if options.is_null() {
        return Err(Error::invalid_argument("context_create: options is null"));
    }
    if !options.is_aligned() {
        return Err(Error::invalid_argument(
            "context_create: options is not aligned",
        ));
    }
    // SAFETY: `options` is not null and aligned, and the caller guarantees that `size` is readable. Reading the one field
    // first means a short struct is never read past its end.
    let size = unsafe { (&raw const (*options).size).read() };
    if (size as usize) < size_of::<PsContextOptions>() {
        return Err(Error::invalid_argument(
            "context_create: options.size is smaller than the 1.0 struct",
        ));
    }
    // SAFETY: `size` is at least the 1.0 size, so the caller guarantees the 1.0 fields are readable; bytes after them,
    // which a later minor version may define, are not touched.
    Ok(unsafe { options.read() })
}

/// Implements `context_create`: validates the arguments, builds the context and writes it to `*out`.
///
/// `*out` is set to null as soon as `out` is known to be non-null, so a caller that ignores the status never holds a
/// stale handle.
///
/// # Safety
///
/// `options` must satisfy the contract of the private `read_options`: null, or a struct whose `size` field is readable and
/// whose first 1.0-size bytes are readable when `size` is at least the 1.0 size; `out` must be null or valid for the write of one pointer.
pub unsafe fn create(
    options: *const PsContextOptions,
    out: *mut *mut PsContext,
) -> Result<(), Error> {
    if out.is_null() {
        return Err(Error::invalid_argument("context_create: out is null"));
    }
    // SAFETY: `out` is not null and the caller guarantees it is valid and aligned for one pointer write.
    unsafe { out.write(ptr::null_mut()) };
    // SAFETY: the contract of `read_options` is part of this function's contract.
    let options = unsafe { read_options(options) }?;
    limits::check_options(&options)?;
    let handle = handles::allocate(PsContext::with_limits(Limits::from_options(&options)))?;
    // SAFETY: as for the first write.
    unsafe { out.write(handle) };
    Ok(())
}

/// Implements `context_destroy`: frees a live context; null, an already released handle and anything that is not a context
/// are ignored (FR-NAT-024). There is no status to report them with.
///
/// # Safety
///
/// `ctx` must be null, a pointer returned by [`create`] that was not destroyed yet and that no other thread uses, or a
/// pointer that [`handles::kind_of`] may read.
pub unsafe fn destroy(ctx: *mut PsContext) {
    // SAFETY: the contract of `kind_of` is part of this function's contract.
    if unsafe { handles::kind_of(ctx.cast_const().cast()) } != HandleKind::Context {
        return;
    }
    // SAFETY: the tag says `ctx` is a live context made by `create`, which the caller owns and no one else uses.
    let mut owned = unsafe { Box::from_raw(ctx) };
    owned.retire();
}

#[cfg(test)]
mod tests {
    use super::*;

    fn options() -> PsContextOptions {
        PsContextOptions {
            size: size_of::<PsContextOptions>() as u32,
            max_threads: 4,
            max_pixels: 1 << 28,
            max_layer_depth: 64,
            max_layer_pixels: 1 << 26,
            max_island_pixels: 1 << 24,
            memory_budget_bytes: 1 << 30,
            max_effect_radius_px: 250.5,
            simd_override: 0,
        }
    }

    #[test]
    fn the_1_0_options_struct_is_56_bytes() {
        assert_eq!(size_of::<PsContextOptions>(), 56);
    }

    #[test]
    fn create_copies_the_limits_and_destroy_frees() {
        let mut out: *mut PsContext = ptr::null_mut();

        // SAFETY: valid options and out; the context is destroyed once.
        unsafe {
            create(&options(), &mut out).expect("valid options");
            assert!(!out.is_null());
            assert_eq!((*out).limits().max_pixels, 1 << 28);
            assert_eq!(
                (*out).limits().max_effect_radius_px.to_bits(),
                250.5_f32.to_bits()
            );
            destroy(out);
        }
    }

    #[test]
    fn limits_from_options_covers_every_1_0_field() {
        let limits = Limits::from_options(&options());

        assert_eq!(limits.max_threads, 4);
        assert_eq!(limits.max_layer_depth, 64);
        assert_eq!(limits.max_layer_pixels, 1 << 26);
        assert_eq!(limits.max_island_pixels, 1 << 24);
        assert_eq!(limits.memory_budget_bytes, 1 << 30);
        assert_eq!(limits.simd_override, 0);
    }
}
