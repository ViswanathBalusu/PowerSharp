//! Fallible, accounted allocation (spec 26 FR-NAT-032, FR-NAT-241, FR-NAT-242).
//!
//! Every buffer of the decoder is allocated here: it is counted against the memory budget first (buffers of 4 KB or more,
//! as the account of `ps-raster` does) and then reserved with `try_reserve_exact`. The count only goes up during one decode,
//! so it is an upper bound of what the decode holds at any moment.

use core::mem::size_of;

use crate::error::{Error, ErrorKind, LimitInfo, Place};
use crate::header::Section;

const ACCOUNTING_THRESHOLD_BYTES: u64 = 4096;
const FIRST_CAPACITY: usize = 16;

/// The memory account of one decode.
#[derive(Debug)]
pub(crate) struct Memory {
    used: u64,
    allowed: u64,
}

impl Memory {
    pub(crate) const fn new(used: u64, allowed: u64) -> Self {
        Self { used, allowed }
    }

    fn pay<T>(&mut self, items: usize, place: Place, offset: u64) -> Result<(), Error> {
        let bytes = items
            .checked_mul(size_of::<T>())
            .and_then(|bytes| u64::try_from(bytes).ok())
            .ok_or_else(|| {
                Error::new(
                    ErrorKind::Limit,
                    place,
                    offset,
                    "the size of a buffer overflows",
                )
            })?;
        if bytes < ACCOUNTING_THRESHOLD_BYTES {
            return Ok(());
        }
        let total = self.used.saturating_add(bytes);
        if total > self.allowed {
            return Err(Error::over_limit(
                place,
                offset,
                "the decoded display list",
                LimitInfo {
                    token: "memory_budget_bytes",
                    requested: total,
                    allowed: self.allowed,
                },
            ));
        }
        self.used = total;
        Ok(())
    }

    /// An empty vector with room for `count` items; `section` is what the items are read from.
    pub(crate) fn vec<T>(&mut self, count: u32, section: &Section<'_>) -> Result<Vec<T>, Error> {
        let (place, offset) = (section.place(), section.offset);
        let items = usize::try_from(count).unwrap_or(usize::MAX);
        self.pay::<T>(items, place, offset)?;
        let mut vec = Vec::new();
        vec.try_reserve_exact(items)
            .map_err(|_| out_of_memory(place, offset))?;
        Ok(vec)
    }

    /// A vector of `count` copies of `value`.
    pub(crate) fn filled<T: Copy>(
        &mut self,
        count: u32,
        value: T,
        section: &Section<'_>,
    ) -> Result<Vec<T>, Error> {
        let mut vec = self.vec(count, section)?;
        vec.extend((0..count).map(|_| value));
        Ok(vec)
    }

    /// Appends to a vector whose final length is not known, growing it by doubling.
    pub(crate) fn push<T>(
        &mut self,
        vec: &mut Vec<T>,
        value: T,
        place: Place,
        offset: u64,
    ) -> Result<(), Error> {
        if vec.len() == vec.capacity() {
            let more = vec.capacity().max(FIRST_CAPACITY);
            self.pay::<T>(vec.capacity().saturating_add(more), place, offset)?;
            vec.try_reserve_exact(more)
                .map_err(|_| out_of_memory(place, offset))?;
        }
        vec.push(value);
        Ok(())
    }
}

fn out_of_memory(place: Place, offset: u64) -> Error {
    Error::new(
        ErrorKind::OutOfMemory,
        place,
        offset,
        "could not allocate memory for the display list",
    )
}
