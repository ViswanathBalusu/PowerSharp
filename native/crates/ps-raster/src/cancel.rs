//! Cancellation of a render call (spec 26 FR-NAT-030, T26.03.04).
//!
//! [`Cancel`] is the only way the core looks at the caller's `cancel_flag`, and it never reads a clock. The flag is polled
//!
//! - before and after every callback, and between commands: [`Cancel::check`];
//! - in loops over the rows of a surface, every [`ROWS_PER_POLL`] rows: [`Cancel::check_row`];
//! - between the passes of a blur and before each band or tile: [`Cancel::check`].
//!
//! A poll is one relaxed load. The flag publishes no other memory, so nothing has to be ordered against it.

use core::sync::atomic::{AtomicI32, Ordering};

/// A loop over rows polls the flag once per this many rows.
pub const ROWS_PER_POLL: u32 = 64;

/// The call was cancelled (`PS_ERR_CANCELLED` in the facade).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Cancelled;

/// The optional cancel flag of a call; worker threads may hold copies.
#[derive(Debug, Clone, Copy, Default)]
pub struct Cancel<'a>(Option<&'a AtomicI32>);

impl<'a> Cancel<'a> {
    /// A call that cannot be cancelled.
    pub const NEVER: Self = Self(None);

    /// A call that ends once the flag is not 0.
    #[must_use]
    pub const fn new(flag: &'a AtomicI32) -> Self {
        Self(Some(flag))
    }

    /// Wraps the flag of a C caller; null never cancels.
    ///
    /// # Safety
    ///
    /// `flag` must be null, or aligned and readable for `'a`. While `'a` lasts, other threads may write it only with
    /// stores that do not tear, such as a store to a `volatile int32_t`.
    #[must_use]
    pub const unsafe fn from_ptr(flag: *const i32) -> Self {
        if flag.is_null() {
            return Self::NEVER;
        }
        // SAFETY: not null, and aligned and readable for `'a` by the contract; `AtomicI32` has the layout of `i32`, and
        // only relaxed loads are made through the reference.
        Self(Some(unsafe { &*flag.cast::<AtomicI32>() }))
    }

    /// Whether the flag is set.
    #[must_use]
    pub fn is_set(self) -> bool {
        self.0.is_some_and(|flag| flag.load(Ordering::Relaxed) != 0)
    }

    /// Polls the flag.
    ///
    /// # Errors
    ///
    /// [`Cancelled`] when it is set.
    pub fn check(self) -> Result<(), Cancelled> {
        if self.is_set() {
            Err(Cancelled)
        } else {
            Ok(())
        }
    }

    /// Polls the flag when `row`, counted from the start of the loop, is a multiple of [`ROWS_PER_POLL`].
    ///
    /// # Errors
    ///
    /// As [`Cancel::check`].
    pub fn check_row(self, row: u32) -> Result<(), Cancelled> {
        if row.is_multiple_of(ROWS_PER_POLL) {
            self.check()
        } else {
            Ok(())
        }
    }
}
