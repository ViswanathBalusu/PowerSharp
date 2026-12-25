//! An allocator that ends the process when the core asks for more memory than its budget allows (FR-NAT-240).
//!
//! The core pays for every buffer of 4 KB or more before it allocates it, so one allocation above the budget means that a payment
//! was forgotten. All live memory of a call may be a little more than the budget, for the buffers below 4 KB.

use std::alloc::{GlobalAlloc, Layout, System};
use std::sync::atomic::{AtomicUsize, Ordering};

use crate::driver;

/// What the buffers that are too small for the budget, and the pictures of the callbacks, may take.
pub const UNPAID: usize = 24 << 20;

static LIVE: AtomicUsize = AtomicUsize::new(0);
static LARGEST: AtomicUsize = AtomicUsize::new(usize::MAX);
static MOST: AtomicUsize = AtomicUsize::new(usize::MAX);

/// The allocator of the targets.
#[derive(Debug)]
pub struct BudgetAlloc;

/// The limits hold until this is dropped, by a panic of a test too.
struct Limits;

impl Drop for Limits {
    fn drop(&mut self) {
        LARGEST.store(usize::MAX, Ordering::Relaxed);
        MOST.store(usize::MAX, Ordering::Relaxed);
    }
}

/// Runs a function that may not allocate more than a budget.
pub fn within<R>(budget: usize, run: impl FnOnce() -> R) -> R {
    let most = LIVE.load(Ordering::Relaxed) + budget + UNPAID;
    LARGEST.store(budget, Ordering::Relaxed);
    MOST.store(most, Ordering::Relaxed);
    let _limits = Limits;
    run()
}

/// Counts an allocation and refuses one beyond the budget.
fn count(size: usize) {
    let live = LIVE.fetch_add(size, Ordering::Relaxed).wrapping_add(size);
    if size > LARGEST.load(Ordering::Relaxed) || live > MOST.load(Ordering::Relaxed) {
        // What reports the finding allocates too.
        drop(Limits);
        eprintln!(
            "An allocation of {size} bytes, with which {live} are live, is beyond the memory budget.\n{}",
            std::backtrace::Backtrace::capture()
        );
        driver::save_finding();
        std::process::abort();
    }
}

// SAFETY: every call goes to the allocator of the system with the arguments that it got; counting does not allocate.
unsafe impl GlobalAlloc for BudgetAlloc {
    unsafe fn alloc(&self, layout: Layout) -> *mut u8 {
        count(layout.size());
        // SAFETY: the caller keeps the contract of `alloc`.
        unsafe { System.alloc(layout) }
    }

    unsafe fn alloc_zeroed(&self, layout: Layout) -> *mut u8 {
        count(layout.size());
        // SAFETY: the caller keeps the contract of `alloc_zeroed`.
        unsafe { System.alloc_zeroed(layout) }
    }

    unsafe fn dealloc(&self, pointer: *mut u8, layout: Layout) {
        LIVE.fetch_sub(layout.size(), Ordering::Relaxed);
        // SAFETY: the pointer is from the allocator of the system, with this layout.
        unsafe { System.dealloc(pointer, layout) }
    }

    unsafe fn realloc(&self, pointer: *mut u8, layout: Layout, size: usize) -> *mut u8 {
        LIVE.fetch_sub(layout.size(), Ordering::Relaxed);
        count(size);
        // SAFETY: as for `dealloc`, and the caller keeps the contract of `realloc` for the size.
        unsafe { System.realloc(pointer, layout, size) }
    }
}
