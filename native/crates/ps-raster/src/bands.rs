//! Work on the rows of a surface that several threads share (spec 26 section 6.3, FR-NAT-068, T26.10.03).
//!
//! The commands of a page run one after the other on the thread of the call, and each step that touches many pixels is cut into
//! bands of [`BAND_ROWS`] rows, which the threads take one by one. A band is a slice of its own, so no thread can write into
//! that of another, and what a pixel gets depends on its place only. So the result is the same for every number of threads.
//!
//! Memory: a thread needs buffers of its own. Those of one thread are reserved for the largest band before the work starts, and
//! they are enough to finish it. The other threads ask for theirs when they start, and one that is refused leaves its share to
//! the rest. So the refusal of the budget depends on the page and not on the number of threads.

use std::sync::{Mutex, PoisonError};

use ps_simd::Kernels;

use crate::cancel::{Cancel, Cancelled};

/// The rows of a band. Bands begin at the multiples of it, counted from the top of the surface.
pub const BAND_ROWS: u32 = 64;

/// The least pixels for which another thread is worth the time that it takes to wake, for steps of a copy or a product. A page
/// with many fills of a tenth of a millisecond became several times slower when each of them woke a thread.
pub const LIGHT: usize = 1 << 19;

/// The least pixels for which another thread is worth the time that it takes to wake, for steps that compute more.
pub const HEAVY: usize = 1 << 15;

/// The threads of a call.
pub trait Crew {
    /// The most threads that work at a time, that of the call included.
    fn threads(&self) -> usize;

    /// Calls `task` once with each number below `count`, on several threads at a time and in no fixed order, and returns when
    /// every call has.
    fn run(&self, count: usize, task: &(dyn Fn(usize) + Sync));

    /// The kernels that the threads use.
    fn kernels(&self) -> &'static Kernels {
        Kernels::best()
    }

    /// How many threads take part in a step of so many pixels, when each needs at least `least` of them.
    fn lanes(&self, pixels: usize, least: usize) -> usize {
        pixels
            .checked_div(least)
            .unwrap_or(usize::MAX)
            .clamp(1, self.threads().max(1))
    }
}

/// The thread of the call and no other.
#[derive(Debug, Clone, Copy, Default)]
pub struct Alone;

impl Crew for Alone {
    fn threads(&self) -> usize {
        1
    }

    fn run(&self, count: usize, task: &(dyn Fn(usize) + Sync)) {
        (0..count).for_each(task);
    }
}

/// The buffers of the threads of a step.
pub trait Lane: Sync {
    /// The buffers of one thread.
    type Scratch: Send;

    /// Buffers for one more thread; `None` when the memory is refused.
    fn open(&self) -> Option<Self::Scratch>;

    /// Frees them.
    fn close(&self, scratch: Self::Scratch);
}

/// Steps without buffers.
impl Lane for () {
    type Scratch = ();

    fn open(&self) -> Option<()> {
        Some(())
    }

    fn close(&self, (): ()) {}
}

struct Share<'s, S, I, E> {
    /// The buffers that are there from the start, for the first thread that comes.
    first: Option<&'s mut S>,
    items: Option<I>,
    error: Option<E>,
}

/// Gives each item to `work` on one of `lanes` threads. `first` are the buffers of one thread.
///
/// # Errors
///
/// An error of `work`; the items after it are left out.
pub fn share<L: Lane, T, E: Send>(
    (crew, lanes): (&dyn Crew, usize),
    (lane, first): (&L, &mut L::Scratch),
    items: impl Iterator<Item = T> + Send,
    work: impl Fn(&mut L::Scratch, T) -> Result<(), E> + Sync,
) -> Result<(), E> {
    if lanes <= 1 {
        for item in items {
            work(first, item)?;
        }
        return Ok(());
    }
    let share = Mutex::new(Share {
        first: Some(first),
        items: Some(items),
        error: None,
    });
    let lock = || share.lock().unwrap_or_else(PoisonError::into_inner);
    let next = || lock().items.as_mut().and_then(Iterator::next);
    crew.run(lanes, &|_| {
        let first = lock().first.take();
        let mut own = None;
        let scratch = match first {
            Some(first) => first,
            None => match lane.open() {
                Some(scratch) => own.insert(scratch),
                None => return,
            },
        };
        while let Some(item) = next() {
            if let Err(error) = work(scratch, item) {
                let mut share = lock();
                share.items = None;
                share.error.get_or_insert(error);
            }
        }
        if let Some(scratch) = own {
            lane.close(scratch);
        }
    });
    let share = share.into_inner().unwrap_or_else(PoisonError::into_inner);
    share.error.map_or(Ok(()), Err)
}

/// Cuts rows of `width` values into bands: the number of the first row and the values of each. `top` is the number of the first
/// row of `values`.
pub fn bands_mut<T: Send>(
    values: &mut [T],
    width: usize,
    top: i32,
) -> impl Iterator<Item = (i32, &mut [T])> + Send {
    let mut rest = values;
    let mut y = top;
    core::iter::from_fn(move || {
        if rest.is_empty() {
            return None;
        }
        let first = y;
        let rows = rows_to_boundary(first);
        let length = (rows as usize).saturating_mul(width.max(1)).min(rest.len());
        let (band, after) = core::mem::take(&mut rest).split_at_mut_checked(length)?;
        rest = after;
        y = y.saturating_add_unsigned(rows);
        Some((first, band))
    })
}

/// The rows from `y` to the next band.
pub(crate) fn rows_to_boundary(y: i32) -> u32 {
    let into = i64::from(y).rem_euclid(i64::from(BAND_ROWS));
    BAND_ROWS.saturating_sub(u32::try_from(into).unwrap_or(0))
}

/// Calls `work` with each row and its number, on the threads that a step of this size is worth. The flag is polled for each
/// band.
///
/// # Errors
///
/// [`Cancelled`].
pub fn each_row<T: Send>(
    (crew, least): (&dyn Crew, usize),
    values: &mut [T],
    width: usize,
    top: i32,
    cancel: Cancel<'_>,
    work: impl Fn(i32, &mut [T]) + Sync,
) -> Result<(), Cancelled> {
    let lanes = crew.lanes(values.len(), least);
    let bands = bands_mut(values, width, top);
    share((crew, lanes), (&(), &mut ()), bands, |(), (y, band)| {
        cancel.check()?;
        for (y, row) in (y..).zip(band.chunks_mut(width.max(1))) {
            work(y, row);
        }
        Ok(())
    })
}
