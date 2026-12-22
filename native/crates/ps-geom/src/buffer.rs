//! A growing array that is kept from path to path and accounted against a [`Budget`] (FR-NAT-032, FR-NAT-242).

use core::mem::size_of;
use core::ops::{Deref, DerefMut};

use crate::budget::{Budget, BudgetError};

/// The capacity of the first allocation.
const FIRST_CAPACITY: usize = 256;

/// An array of one context. Clearing it keeps the memory, and [`Buffer::release`] gives it back. Every call must pass the
/// budget of the same context; a buffer that is dropped without a release leaves its bytes on the account, which is right
/// only when the context ends with it.
#[derive(Debug)]
pub struct Buffer<T> {
    items: Vec<T>,
    paid: u64,
}

impl<T> Default for Buffer<T> {
    fn default() -> Self {
        Self::new()
    }
}

impl<T> Buffer<T> {
    /// An empty buffer without memory.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            items: Vec::new(),
            paid: 0,
        }
    }

    /// Removes the items.
    pub fn clear(&mut self) {
        self.items.clear();
    }

    /// Removes the items and frees the memory.
    pub fn release(&mut self, budget: &Budget) {
        self.items = Vec::new();
        budget.release(core::mem::take(&mut self.paid));
    }

    /// Appends an item.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator when the buffer has to grow; the items stay.
    pub fn push(&mut self, budget: &Budget, item: T) -> Result<(), BudgetError> {
        if self.items.len() == self.items.capacity() {
            self.grow(budget, self.items.capacity().saturating_mul(2))?;
        }
        self.items.push(item);
        Ok(())
    }

    /// Removes the last item.
    pub fn pop(&mut self) -> Option<T> {
        self.items.pop()
    }

    /// Replaces the items by `count` copies of one.
    ///
    /// # Errors
    ///
    /// As [`Buffer::push`]; the buffer is empty then.
    pub fn fill(&mut self, budget: &Budget, count: usize, item: T) -> Result<(), BudgetError>
    where
        T: Clone,
    {
        self.items.clear();
        if count > self.items.capacity() {
            self.grow(budget, count)?;
        }
        self.items.resize(count, item);
        Ok(())
    }

    /// Pays for the larger allocation before the smaller one is given back, because both exist while the items move.
    fn grow(&mut self, budget: &Budget, capacity: usize) -> Result<(), BudgetError> {
        let capacity = capacity.max(FIRST_CAPACITY);
        let bytes = capacity
            .checked_mul(size_of::<T>())
            .and_then(|bytes| u64::try_from(bytes).ok())
            .ok_or(BudgetError::Overflow)?;
        budget.reserve(bytes)?;
        let more = capacity.saturating_sub(self.items.len());
        if self.items.try_reserve_exact(more).is_err() {
            budget.release(bytes);
            return Err(BudgetError::OutOfMemory);
        }
        budget.release(core::mem::replace(&mut self.paid, bytes));
        Ok(())
    }
}

impl<T> Deref for Buffer<T> {
    type Target = [T];

    fn deref(&self) -> &[T] {
        &self.items
    }
}

impl<T> DerefMut for Buffer<T> {
    fn deref_mut(&mut self) -> &mut [T] {
        &mut self.items
    }
}
