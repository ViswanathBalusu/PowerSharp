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
//! `PS_ERR_INVALID_ARGUMENT` (T26.03.05, see [`crate::limits`]). A `simd_override` of 1 to 5 forces the kernels of one
//! instruction set, for tests (FR-NAT-152); it is `PS_ERR_UNSUPPORTED` when the CPU lacks it or the library has no kernels for
//! it, and a value above 5 is `PS_ERR_INVALID_ARGUMENT`. The context also owns the [`Budget`] that accounts its native buffers of
//! 4 KB or more against `memory_budget_bytes` (FR-NAT-242).
//!
//! # Threads (FR-NAT-031)
//!
//! A context is used by one call at a time; the binding serializes the calls of a context. [`acquire`] enforces it: it
//! swaps the in-use flag of the context, so a call from a second thread and a call that a callback makes on its own context
//! fail with `PS_ERR_INVALID_ARGUMENT` and the message "context in use", and it hands out the only access to the scratch
//! state: the path sink, the glyph outlines, the drawing buffers and the worker threads. Only `last_error` works on a context in use.

use core::cell::UnsafeCell;
use core::fmt;
use core::marker::PhantomData;
use core::ptr;
use core::sync::atomic::{AtomicBool, Ordering};

use ps_compose::{Pool, Scratch};
use ps_raster::simd::{Kernels, Level};
use ps_raster::{Budget, Charge};

use crate::abi_types::PsContextOptions;
use crate::error::{Error, ErrorSlot};
use crate::glyph_cache::GlyphCache;
use crate::handles::{self, CONTEXT_TAG, HandleKind, RELEASED_TAG};
use crate::limits::{self, ResolvedLimits};
use crate::path_sink::PsPathSink;

/// The limits and options of a context, copied from [`PsContextOptions`] (FR-NAT-072, FR-NAT-152).
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Limits {
    /// Threads a render may use, including the calling one (FR-NAT-068); 0 is taken as 1.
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
    /// Commands of the page and of each sub-list of a display list.
    pub max_display_list_commands: u32,
    /// Points of all paths and glyph outlines of a display list.
    pub max_display_list_path_points: u32,
    /// Entries of each resource table of a display list.
    pub max_display_list_resources_per_kind: u32,
    /// Levels of sub-list references of a display list.
    pub max_sub_list_depth: u32,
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
        max_display_list_commands: 0,
        max_display_list_path_points: 0,
        max_display_list_resources_per_kind: 0,
        max_sub_list_depth: 0,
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
            max_display_list_commands: options.max_display_list_commands,
            max_display_list_path_points: options.max_display_list_path_points,
            max_display_list_resources_per_kind: options.max_display_list_resources_per_kind,
            max_sub_list_depth: options.max_sub_list_depth,
        }
    }
}

/// Opaque, single-threaded rendering context (FR-NAT-024, FR-NAT-031).
///
/// It starts with the handle tag (see [`crate::handles`]) and holds the limits, the memory account, the error slot that
/// `last_error` reads and the state that [`InUse`] guards.
#[repr(C)]
pub struct PsContext {
    tag: u64,
    limits: Limits,
    resolved: ResolvedLimits,
    budget: Budget,
    errors: ErrorSlot,
    in_use: AtomicBool,
    sink: PsPathSink,
    glyphs: UnsafeCell<GlyphCache>,
    scratch: UnsafeCell<Scratch>,
    /// The worker threads (FR-NAT-069). Dropping the context ends and joins them.
    pool: UnsafeCell<Pool>,
    /// Those of the highest instruction set, or of the one that `simd_override` names.
    kernels: &'static Kernels,
}

// SAFETY: `sink`, `glyphs`, `scratch` and `pool` are the only fields that are not `Sync`. They are reached through `InUse` alone, of which one
// exists at a time (`in_use`) and which stays on its thread; the swap and the store of the flag order the accesses of
// one holder before those of the next. The functions of the path sink are called on the thread of the callback, which is
// that of the holder (the ABI contract).
unsafe impl Sync for PsContext {}

impl fmt::Debug for PsContext {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter
            .debug_struct("PsContext")
            .field("limits", &self.limits)
            .field("budget", &self.budget)
            .finish_non_exhaustive()
    }
}

/// The exclusive use of a context by one call; dropping it frees the context for the next call.
#[derive(Debug)]
pub struct InUse<'a> {
    context: &'a PsContext,
    /// Keeps the value on the thread that acquired it.
    _thread: PhantomData<*const ()>,
}

impl<'a> InUse<'a> {
    /// The context.
    #[must_use]
    pub const fn context(&self) -> &'a PsContext {
        self.context
    }

    /// The path sink.
    #[must_use]
    pub const fn sink(&self) -> &PsPathSink {
        &self.context.sink
    }

    /// The glyph outlines.
    #[must_use]
    pub const fn glyphs(&self) -> &GlyphCache {
        // SAFETY: only `parts` gives a mutable reference, and it borrows `self` mutably, so none exists now.
        unsafe { &*self.context.glyphs.get() }
    }

    /// The glyph outlines and the sink that fills them.
    pub const fn parts(&mut self) -> (&mut GlyphCache, &PsPathSink) {
        // SAFETY: `self` is the only access to the cache (see the `Sync` implementation) and is borrowed mutably.
        (
            unsafe { &mut *self.context.glyphs.get() },
            &self.context.sink,
        )
    }

    /// The drawing buffers, the glyph outlines and the worker threads. A call may give the threads work after its last
    /// callback only (FR-NAT-029).
    pub const fn drawing(&mut self) -> (&mut Scratch, &GlyphCache, &mut Pool) {
        // SAFETY: as for `parts`; the three are different fields.
        unsafe {
            (
                &mut *self.context.scratch.get(),
                &*self.context.glyphs.get(),
                &mut *self.context.pool.get(),
            )
        }
    }

    /// The worker threads. A call may give them work after its last callback only (FR-NAT-029).
    pub const fn pool(&mut self) -> &mut Pool {
        // SAFETY: as for `parts`.
        unsafe { &mut *self.context.pool.get() }
    }

    /// Frees the drawing buffers and the glyph outlines; whether that freed accounted memory.
    fn free_memory(&mut self) -> bool {
        let budget = self.context.budget();
        let used = budget.used();
        self.drawing().0.release(budget);
        self.clear_glyphs();
        budget.used() < used
    }

    /// Discards the glyph outlines; whether that freed memory.
    pub fn clear_glyphs(&mut self) -> bool {
        let budget = self.context.budget();
        self.parts().0.clear(budget)
    }

    /// Pays for a buffer, for which it discards the glyph outlines and the drawing buffers when the budget does not allow it
    /// otherwise.
    ///
    /// # Errors
    ///
    /// As [`limits::budget_error`].
    pub fn charge(&mut self, bytes: usize, what: &str) -> Result<Charge<'a>, Error> {
        let budget = self.context.budget();
        match budget.charge(bytes) {
            Err(_) if self.free_memory() => budget.charge(bytes),
            result => result,
        }
        .map_err(|error| limits::budget_error(error, what))
    }
}

impl Drop for InUse<'_> {
    fn drop(&mut self) {
        self.context.in_use.store(false, Ordering::Release);
    }
}

/// The kernels that `simd_override` asks for (FR-NAT-152).
fn kernels(simd_override: u32) -> Result<&'static Kernels, Error> {
    let level = match simd_override {
        0 => return Ok(Kernels::best()),
        1 => Level::Scalar,
        2 => Level::Sse41,
        3 => Level::Avx2,
        4 => Level::Avx512,
        5 => Level::Neon,
        other => {
            return Err(Error::invalid_argument(format!(
                "simd_override {other} is not one of 0 to 5"
            )));
        }
    };
    Kernels::of(level).ok_or_else(|| {
        Error::unsupported(format!(
            "simd_override {simd_override}: no {level:?} kernels here"
        ))
    })
}

/// Starts a call on a context.
///
/// # Errors
///
/// `PS_ERR_INVALID_ARGUMENT` when `ctx` is null or not a live context, and with the message "context in use" while another
/// call runs on it.
///
/// # Safety
///
/// `ctx` must satisfy [`handles::context_ref`].
pub unsafe fn acquire<'a>(ctx: *const PsContext) -> Result<InUse<'a>, Error> {
    // SAFETY: the contract of `context_ref` is that of this function.
    let context = unsafe { handles::context_ref(ctx) }?;
    if context.in_use.swap(true, Ordering::Acquire) {
        return Err(Error::invalid_argument("context in use"));
    }
    Ok(InUse {
        context,
        _thread: PhantomData,
    })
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
            in_use: AtomicBool::new(false),
            sink: PsPathSink::new(),
            glyphs: UnsafeCell::new(GlyphCache::new()),
            scratch: UnsafeCell::new(Scratch::new()),
            pool: UnsafeCell::new(Pool::new(limits.max_threads)),
            kernels: Kernels::best(),
        }
    }

    /// The limits this context was created with.
    #[must_use]
    pub const fn limits(&self) -> &Limits {
        &self.limits
    }

    /// The kernels that this context draws with.
    #[must_use]
    pub const fn kernels(&self) -> &'static Kernels {
        self.kernels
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
    // The struct has 64-bit fields, but a C compiler for 32-bit Windows puts one on the stack at a multiple of 4 only.
    if !options.cast::<u32>().is_aligned() {
        return Err(Error::invalid_argument(
            "context_create: options is not aligned",
        ));
    }
    // SAFETY: `options` is not null and aligned for its `u32`, and the caller guarantees that `size` is readable. Reading the one field
    // first means a short struct is never read past its end.
    let size = unsafe { (&raw const (*options).size).read() };
    if (size as usize) < size_of::<PsContextOptions>() {
        return Err(Error::invalid_argument(
            "context_create: options.size is smaller than the 1.0 struct",
        ));
    }
    // SAFETY: `size` is at least the 1.0 size, so the caller guarantees the 1.0 fields are readable; bytes after them,
    // which a later minor version may define, are not touched. The read asks for no alignment.
    Ok(unsafe { options.read_unaligned() })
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
    let mut context = PsContext::with_limits(Limits::from_options(&options));
    context.kernels = kernels(options.simd_override)?;
    let handle = handles::allocate(context)?;
    // SAFETY: as for the first write.
    unsafe { out.write(handle) };
    Ok(())
}

/// Implements `context_destroy`: frees a live context; null, an already released handle and anything that is not a context
/// are ignored (FR-NAT-024), and so is a context that a call uses, because that call would go on with freed memory. There is
/// no status to report them with.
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
    // SAFETY: the tag says that `ctx` is a live context.
    match unsafe { acquire(ctx) } {
        // The context stays in use until it is gone.
        Ok(held) => core::mem::forget(held),
        Err(_) => return,
    }
    // SAFETY: the tag says `ctx` is a live context made by `create`, which the caller owns and no one else uses.
    let mut owned = unsafe { Box::from_raw(ctx) };
    owned.retire();
    // Waits for the worker threads before the memory is freed.
    drop(owned);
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
            max_display_list_commands: 11,
            max_display_list_path_points: 12,
            max_display_list_resources_per_kind: 13,
            max_sub_list_depth: 14,
        }
    }

    #[test]
    fn the_1_0_options_struct_is_72_bytes() {
        assert_eq!(size_of::<PsContextOptions>(), 72);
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
    fn the_workers_of_a_context_are_joined_by_destroy() {
        use core::sync::atomic::AtomicUsize;

        static ENDED: AtomicUsize = AtomicUsize::new(0);
        struct Ended;
        impl Drop for Ended {
            fn drop(&mut self) {
                ENDED.fetch_add(1, Ordering::SeqCst);
            }
        }
        std::thread_local! {
            static LOCAL: Ended = const { Ended };
        }
        let mut out: *mut PsContext = ptr::null_mut();
        // Each of the four threads has a task that waits for the others.
        let barrier = std::sync::Barrier::new(4);

        // SAFETY: valid options and out; the context is used by one call at a time and destroyed once.
        unsafe {
            create(&options(), &mut out).expect("valid options");
            let mut held = acquire(out).expect("a live context");
            assert_eq!(held.pool().worker_count(), 0);
            let caller = std::thread::current().id();
            held.pool().run(4, &|_| {
                if std::thread::current().id() != caller {
                    LOCAL.with(|_| ());
                }
                barrier.wait();
            });
            assert_eq!(held.pool().worker_count(), 3);
            drop(held);
            assert_eq!(ENDED.load(Ordering::SeqCst), 0);
            destroy(out);
        }

        assert_eq!(ENDED.load(Ordering::SeqCst), 3);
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
        assert_eq!(limits.max_display_list_commands, 11);
        assert_eq!(limits.max_display_list_path_points, 12);
        assert_eq!(limits.max_display_list_resources_per_kind, 13);
        assert_eq!(limits.max_sub_list_depth, 14);
    }
}
