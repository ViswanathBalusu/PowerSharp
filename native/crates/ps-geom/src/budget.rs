//! The per-context memory account and fallible allocation (spec 26 FR-NAT-032, FR-NAT-241, FR-NAT-242).
//!
//! A [`Budget`] counts the bytes of every native buffer of [`ACCOUNTING_THRESHOLD_BYTES`] (4 KB) or more that a context
//! owns: copies of display lists, layer, mask and tile surfaces, caches. A buffer is paid for *before* it is allocated, so a
//! request that would take the account above its limit is refused without touching the allocator
//! ([`BudgetError::Limit`], `PS_ERR_LIMIT` in the facade), and the allocation itself is fallible (`try_reserve_exact`), so an
//! allocator that says no is [`BudgetError::OutOfMemory`] (`PS_ERR_OUT_OF_MEMORY`) and never an abort.
//!
//! There are two ways to pay:
//!
//! - [`Budget::alloc_zeroed`] and [`Budget::alloc_surface`] return a [`BudgetedBuf`] that owns the bytes and gives the
//!   payment back when dropped.
//! - [`Budget::charge`] returns a [`Charge`] for memory the caller allocates itself (always with `try_reserve_exact`), and
//!   [`Budget::reserve`] / [`Budget::release`] are the manual pair for caches that outlive a call.
//!
//! Buffers below the threshold cost nothing here, but still have to be allocated fallibly when they can grow with the input.
//!
//! The account is an atomic counter, so a `Budget` is `Sync`; the facade still uses one context from one thread at a time
//! (FR-NAT-031).

use core::ops::{Deref, DerefMut};
use core::sync::atomic::{AtomicU64, Ordering};

/// Premultiplied RGBA8, as in `ps_raster::surface`.
const BYTES_PER_PIXEL: usize = 4;

/// Buffers smaller than this are not accounted (spec 26: "every native buffer of 4 KB or more").
pub const ACCOUNTING_THRESHOLD_BYTES: u64 = 4096;

/// Why an allocation was refused.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum BudgetError {
    /// The request would take the account above its limit: `requested` is the total in use after the request (saturated at
    /// `u64::MAX`), `allowed` the limit.
    Limit {
        /// Bytes that would be in use if the request were granted.
        requested: u64,
        /// The limit of the budget, `memory_budget_bytes`.
        allowed: u64,
    },
    /// A size computation overflowed (FR-NAT-241).
    Overflow,
    /// The allocator refused the memory (FR-NAT-032).
    OutOfMemory,
}

/// The memory account of one context.
#[derive(Debug)]
pub struct Budget {
    limit: u64,
    used: AtomicU64,
}

impl Budget {
    /// An empty account that allows `limit` bytes.
    #[must_use]
    pub const fn new(limit: u64) -> Self {
        Self {
            limit,
            used: AtomicU64::new(0),
        }
    }

    /// The limit in bytes.
    #[must_use]
    pub const fn limit(&self) -> u64 {
        self.limit
    }

    /// Bytes currently paid for.
    #[must_use]
    pub fn used(&self) -> u64 {
        self.used.load(Ordering::Acquire)
    }

    /// Pays `bytes` (whatever their size: the threshold is applied by [`Budget::charge`]) or refuses without changing the
    /// account.
    ///
    /// # Errors
    ///
    /// [`BudgetError::Limit`] when `used + bytes` would exceed the limit.
    pub fn reserve(&self, bytes: u64) -> Result<(), BudgetError> {
        let granted = self
            .used
            .try_update(Ordering::AcqRel, Ordering::Acquire, |used| {
                used.checked_add(bytes).filter(|total| *total <= self.limit)
            });
        match granted {
            Ok(_) => Ok(()),
            Err(used) => Err(BudgetError::Limit {
                requested: used.saturating_add(bytes),
                allowed: self.limit,
            }),
        }
    }

    /// Gives back `bytes` paid with [`Budget::reserve`]; the account never goes below 0.
    pub fn release(&self, bytes: u64) {
        self.used
            .update(Ordering::AcqRel, Ordering::Acquire, |used| {
                used.saturating_sub(bytes)
            });
    }

    /// Pays for a buffer of `bytes` that the caller is about to allocate (below the threshold the payment is 0). The payment
    /// is returned when the [`Charge`] is dropped.
    ///
    /// # Errors
    ///
    /// [`BudgetError::Limit`] as [`Budget::reserve`].
    pub fn charge(&self, bytes: usize) -> Result<Charge<'_>, BudgetError> {
        let bytes = u64::try_from(bytes).unwrap_or(u64::MAX);
        let paid = if bytes < ACCOUNTING_THRESHOLD_BYTES {
            0
        } else {
            self.reserve(bytes)?;
            bytes
        };
        Ok(Charge { budget: self, paid })
    }

    /// Pays for and allocates `len` zeroed bytes.
    ///
    /// # Errors
    ///
    /// [`BudgetError::Limit`] before anything is allocated, or [`BudgetError::OutOfMemory`] when the allocator refuses (the
    /// payment is returned in that case).
    pub fn alloc_zeroed(&self, len: usize) -> Result<BudgetedBuf<'_>, BudgetError> {
        let charge = self.charge(len)?;
        let mut data = Vec::new();
        data.try_reserve_exact(len)
            .map_err(|_| BudgetError::OutOfMemory)?;
        data.resize(len, 0);
        Ok(BudgetedBuf {
            data,
            _charge: charge,
        })
    }

    /// Pays for and allocates a zeroed `width * height * 4` byte surface (tightly packed rows).
    ///
    /// # Errors
    ///
    /// [`BudgetError::Overflow`] when the byte count does not fit `usize` (checked first, FR-NAT-241), otherwise as
    /// [`Budget::alloc_zeroed`].
    pub fn alloc_surface(&self, width: u32, height: u32) -> Result<BudgetedBuf<'_>, BudgetError> {
        let bytes = usize::try_from(u64::from(width) * u64::from(height))
            .ok()
            .and_then(|pixels| pixels.checked_mul(BYTES_PER_PIXEL))
            .ok_or(BudgetError::Overflow)?;
        self.alloc_zeroed(bytes)
    }
}

/// A payment against a [`Budget`], returned when dropped.
#[derive(Debug)]
#[must_use = "dropping a Charge gives the payment back at once"]
pub struct Charge<'a> {
    budget: &'a Budget,
    paid: u64,
}

impl Charge<'_> {
    /// Bytes this charge holds: 0 for a buffer below the threshold.
    #[must_use]
    pub const fn paid(&self) -> u64 {
        self.paid
    }
}

impl Drop for Charge<'_> {
    fn drop(&mut self) {
        if self.paid != 0 {
            self.budget.release(self.paid);
        }
    }
}

/// Bytes that are paid for against a [`Budget`] and given back when the buffer is dropped.
#[derive(Debug)]
pub struct BudgetedBuf<'a> {
    data: Vec<u8>,
    _charge: Charge<'a>,
}

impl BudgetedBuf<'_> {
    /// Bytes paid for: 0 for a buffer below the threshold.
    #[must_use]
    pub const fn paid(&self) -> u64 {
        self._charge.paid
    }
}

impl Deref for BudgetedBuf<'_> {
    type Target = [u8];

    fn deref(&self) -> &[u8] {
        &self.data
    }
}

impl DerefMut for BudgetedBuf<'_> {
    fn deref_mut(&mut self) -> &mut [u8] {
        &mut self.data
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_request_over_the_limit_is_refused_and_leaves_the_account_alone() {
        let budget = Budget::new(10_000);
        let _held = budget.charge(6_000).unwrap();

        let refused = budget.charge(5_000);

        assert_eq!(
            refused.unwrap_err(),
            BudgetError::Limit {
                requested: 11_000,
                allowed: 10_000
            }
        );
        assert_eq!(budget.used(), 6_000);
    }

    #[test]
    fn dropping_gives_the_payment_back() {
        let budget = Budget::new(10_000);
        {
            let buffer = budget.alloc_zeroed(8_192).unwrap();
            assert_eq!(buffer.len(), 8_192);
            assert_eq!(buffer.paid(), 8_192);
            assert_eq!(budget.used(), 8_192);
        }
        assert_eq!(budget.used(), 0);
    }

    #[test]
    fn buffers_below_4_kb_are_not_accounted() {
        let budget = Budget::new(100);

        let small = budget.alloc_zeroed(4_095).unwrap();
        assert_eq!(small.paid(), 0);
        assert_eq!(budget.used(), 0);
        assert!(budget.charge(4_096).is_err(), "4 KB is accounted");
    }

    #[test]
    fn a_surface_size_overflow_is_not_a_limit_error() {
        let budget = Budget::new(u64::MAX);

        // The pixel count fits `u64`, but four bytes each do not fit `usize` (and on a 32-bit target the count does not).
        let result = budget.alloc_surface(u32::MAX, u32::MAX);

        assert_eq!(result.unwrap_err(), BudgetError::Overflow);
    }

    #[test]
    fn release_never_goes_below_zero() {
        let budget = Budget::new(1_000);
        budget.release(500);
        assert_eq!(budget.used(), 0);
    }
}
