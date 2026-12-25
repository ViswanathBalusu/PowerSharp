//! Handle tags, tag checks and fallible allocation (spec 26 FR-NAT-024, FR-NAT-025, FR-NAT-032).
//!
//! `PsContext` and `PsDisplayList` are opaque heap objects that the library creates and destroys (FR-NAT-024), and
//! `PsPathSink` is a part of a context that a callback gets. All three kinds start with a distinct 64-bit type tag, which every entry that receives a handle checks before it dereferences anything
//! else:
//!
//! - a display list passed as a context, or a context passed as a display list, fails with `PS_ERR_INVALID_ARGUMENT`
//!   instead of being misread, and a path-sink function ignores both;
//! - the destroy and release functions overwrite the tag with [`RELEASED_TAG`] before they free the block.
//!
//! The last point is a diagnostic aid and not a guarantee. A handle that was already destroyed is a caller bug, and
//! reading its tag is a read of freed memory: the library has no registry of live handles (FR-NAT-033 allows no global
//! state), so once the allocator reuses the block the stale pointer may show any bytes. What the tag does give is that a
//! pointer to some other object (the common binding bug) and a freshly released handle are both refused in practice
//! rather than interpreted. The in-process tests therefore never use a handle after it was freed.
//!
//! Allocation of a handle is fallible and maps to `PS_ERR_OUT_OF_MEMORY` (FR-NAT-032): the standard `Box::new` would
//! abort the host process.

use core::ffi::c_void;
use std::alloc::{Layout, alloc};

use crate::context::PsContext;
use crate::display_list::PsDisplayList;
use crate::error::Error;

/// Tag of a live [`PsContext`] (ASCII "PSCTX" and a version byte).
pub const CONTEXT_TAG: u64 = 0x5053_4354_5800_0001;
/// Tag of a live [`PsDisplayList`] (ASCII "PSDLS" and a version byte).
pub const DISPLAY_LIST_TAG: u64 = 0x5053_444C_5300_0001;
/// Tag of a [`crate::path_sink::PsPathSink`] (ASCII "PSSNK" and a version byte).
pub const PATH_SINK_TAG: u64 = 0x5053_534E_4B00_0001;
/// Tag written over a handle when it is destroyed or released.
pub const RELEASED_TAG: u64 = 0xDEAD_5053_DEAD_5053;

/// What the first eight bytes of a pointer say it is.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum HandleKind {
    /// The pointer is null.
    Null,
    /// A live context.
    Context,
    /// A live display list.
    DisplayList,
    /// The path sink of a live context.
    PathSink,
    /// A handle that was destroyed or released (the tag [`RELEASED_TAG`]).
    Released,
    /// Anything else: not a handle of this library, or a misaligned pointer.
    Unknown,
}

impl HandleKind {
    /// How the kind reads in an error message.
    const fn describe(self) -> &'static str {
        match self {
            Self::Null => "null",
            Self::Context => "a context",
            Self::DisplayList => "a display list",
            Self::PathSink => "a path sink",
            Self::Released => "an already released handle",
            Self::Unknown => "not a handle of this library",
        }
    }
}

/// Reads the type tag at the start of `handle`.
///
/// # Safety
///
/// `handle` must be null or point to at least eight readable bytes. Every handle of this library qualifies, and so does
/// any other object of at least that size; a pointer to a block that was freed is the caller's bug (see the module
/// comment).
#[must_use]
pub unsafe fn kind_of(handle: *const c_void) -> HandleKind {
    let tag = handle.cast::<u64>();
    if tag.is_null() {
        return HandleKind::Null;
    }
    if !tag.is_aligned() {
        return HandleKind::Unknown;
    }
    // SAFETY: `tag` is not null and aligned, and the caller guarantees eight readable bytes.
    match unsafe { tag.read() } {
        CONTEXT_TAG => HandleKind::Context,
        DISPLAY_LIST_TAG => HandleKind::DisplayList,
        PATH_SINK_TAG => HandleKind::PathSink,
        RELEASED_TAG => HandleKind::Released,
        _ => HandleKind::Unknown,
    }
}

/// The context behind `ctx`, or `PS_ERR_INVALID_ARGUMENT` when it is null or not a live context.
///
/// # Safety
///
/// `ctx` must satisfy [`kind_of`]; when it is a live context it must stay valid for `'a`. Other
/// threads may use it at the same time: [`crate::context::acquire`] keeps their calls apart.
pub unsafe fn context_ref<'a>(ctx: *const PsContext) -> Result<&'a PsContext, Error> {
    // SAFETY: the contract of this function is that of `kind_of`.
    match unsafe { kind_of(ctx.cast()) } {
        // SAFETY: the tag says this is a live context and the caller guarantees it stays valid for `'a`.
        HandleKind::Context => Ok(unsafe { &*ctx }),
        HandleKind::Null => Err(Error::invalid_argument("ctx is null")),
        other => Err(Error::invalid_argument(format!(
            "ctx is {}, not a context",
            other.describe()
        ))),
    }
}

/// The display list behind `list`, or `PS_ERR_INVALID_ARGUMENT` when it is null or not a live display list.
///
/// # Safety
///
/// `list` must satisfy [`kind_of`]; when it is a live display list it must stay valid for `'a`.
pub unsafe fn list_ref<'a>(list: *const PsDisplayList) -> Result<&'a PsDisplayList, Error> {
    // SAFETY: the contract of this function is that of `kind_of`.
    match unsafe { kind_of(list.cast()) } {
        // SAFETY: the tag says this is a live display list and the caller guarantees it stays valid for `'a`.
        HandleKind::DisplayList => Ok(unsafe { &*list }),
        HandleKind::Null => Err(Error::invalid_argument("list is null")),
        other => Err(Error::invalid_argument(format!(
            "list is {}, not a display list",
            other.describe()
        ))),
    }
}

/// Moves `value` to a new heap block and returns the raw pointer; `PS_ERR_OUT_OF_MEMORY` when the allocator fails.
///
/// The block is released with [`free`].
pub fn allocate<T>(value: T) -> Result<*mut T, Error> {
    let layout = Layout::new::<T>();
    if layout.size() == 0 {
        return Err(Error::internal("handle types are never zero-sized"));
    }
    // SAFETY: the layout has a non-zero size (checked above).
    let block = unsafe { alloc(layout) }.cast::<T>();
    if block.is_null() {
        return Err(Error::out_of_memory("could not allocate a handle"));
    }
    // SAFETY: `block` is not null and was allocated for exactly `Layout::new::<T>()`, so it is valid and aligned for `T`.
    unsafe { block.write(value) };
    Ok(block)
}

/// Drops the `T` at `block` and frees its memory.
///
/// # Safety
///
/// `block` must come from [`allocate`] for the same `T` and must not be used afterwards.
pub unsafe fn free<T>(block: *mut T) {
    // SAFETY: `Box<T>` frees with `Layout::new::<T>()` from the global allocator, which is what `allocate` used.
    drop(unsafe { Box::from_raw(block) });
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::path_sink::PsPathSink;

    #[test]
    fn kinds_follow_the_first_eight_bytes() {
        let context = PsContext::new();
        let list = PsDisplayList::empty();
        let sink = PsPathSink::new();
        let junk = [0x1122_3344_5566_7788_u64; 2];

        // SAFETY: every pointer is to a live object of at least eight bytes.
        unsafe {
            assert_eq!(kind_of(core::ptr::null()), HandleKind::Null);
            assert_eq!(kind_of((&raw const context).cast()), HandleKind::Context);
            assert_eq!(kind_of((&raw const list).cast()), HandleKind::DisplayList);
            assert_eq!(kind_of((&raw const sink).cast()), HandleKind::PathSink);
            assert_eq!(kind_of(junk.as_ptr().cast()), HandleKind::Unknown);
        }
    }

    #[test]
    fn a_misaligned_pointer_is_unknown_without_a_read() {
        let bytes = [0_u8; 16];

        // SAFETY: offset 1 is misaligned for `u64`, so `kind_of` returns before it reads.
        let kind = unsafe { kind_of(bytes.as_ptr().wrapping_add(1).cast()) };

        assert_eq!(kind, HandleKind::Unknown);
    }

    #[test]
    fn retiring_a_handle_changes_its_kind_to_released() {
        let mut context = PsContext::new();
        let mut list = PsDisplayList::empty();

        context.retire();
        list.retire();

        // SAFETY: both objects are alive on the stack.
        unsafe {
            assert_eq!(kind_of((&raw const context).cast()), HandleKind::Released);
            assert_eq!(kind_of((&raw const list).cast()), HandleKind::Released);
        }
    }

    #[test]
    fn typed_access_refuses_the_wrong_kind_and_null() {
        let context = PsContext::new();
        let list = PsDisplayList::empty();

        // SAFETY: the pointers are to live stack objects or null.
        unsafe {
            assert!(context_ref(&raw const context).is_ok());
            assert!(list_ref(&raw const list).is_ok());
            assert!(context_ref(core::ptr::null()).is_err());
            assert!(list_ref(core::ptr::null()).is_err());
            assert!(context_ref((&raw const list).cast()).is_err());
            assert!(list_ref((&raw const context).cast()).is_err());
        }
    }

    #[test]
    fn allocate_and_free_round_trip() {
        let block = allocate(PsContext::new()).expect("a small allocation succeeds");

        // SAFETY: `block` was just allocated and is freed once.
        unsafe {
            assert_eq!(kind_of(block.cast_const().cast()), HandleKind::Context);
            free(block);
        }
    }
}
