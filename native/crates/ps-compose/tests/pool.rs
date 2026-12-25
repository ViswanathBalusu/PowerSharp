//! The worker threads of a context (T26.10.02, FR-NAT-069, FR-NAT-029).
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

use std::io;
use std::sync::atomic::{AtomicBool, AtomicUsize, Ordering};
use std::sync::{Arc, Barrier, Mutex};
use std::thread;

use ps_compose::Pool;
use ps_compose::pool::{Body, Spawn};

const ROWS: usize = 300;
const COLUMNS: usize = 64;

/// The threads that a pool started and those that ended.
#[derive(Clone, Default)]
struct Counters {
    started: Arc<AtomicUsize>,
    ended: Arc<AtomicUsize>,
}

struct Ended(Arc<AtomicUsize>);

impl Drop for Ended {
    fn drop(&mut self) {
        self.0.fetch_add(1, Ordering::SeqCst);
    }
}

impl Counters {
    /// A pool that gets `available` threads and then failures.
    fn pool(&self, max_threads: u32, available: usize) -> Pool {
        let counters = self.clone();
        let spawn: Spawn = Box::new(move |body: Body| {
            if counters.started.load(Ordering::SeqCst) >= available {
                return Err(io::ErrorKind::WouldBlock.into());
            }
            counters.started.fetch_add(1, Ordering::SeqCst);
            let ended = Ended(Arc::clone(&counters.ended));
            thread::Builder::new().spawn(move || {
                let _ended = ended;
                body();
            })
        });
        Pool::with_spawn(max_threads, spawn)
    }

    fn counts(&self) -> (usize, usize) {
        let [started, ended] = [&self.started, &self.ended].map(|n| n.load(Ordering::SeqCst));
        (started, ended)
    }
}

/// Draws an image whose rows are the tasks.
fn render(pool: &mut Pool) -> Vec<u8> {
    let mut pixels = vec![0_u8; ROWS * COLUMNS];
    let rows: Vec<Mutex<&mut [u8]>> = pixels.chunks_mut(COLUMNS).map(Mutex::new).collect();
    pool.run(ROWS, &|y| {
        for (x, pixel) in rows[y].lock().unwrap().iter_mut().enumerate() {
            // Added, so that a row that is drawn twice shows.
            *pixel = pixel.wrapping_add((x * 7 + y * 13 + 1) as u8);
        }
    });
    drop(rows);
    pixels
}

#[test]
fn the_workers_start_with_the_first_work_and_are_at_most_one_less_than_the_threads() {
    for max_threads in [2, 3, 8] {
        let mut pool = Pool::new(max_threads);
        assert_eq!(pool.worker_count(), 0);

        // The caller does a single task itself.
        pool.run(1, &|_| {});
        assert_eq!(pool.worker_count(), 0);
        pool.run(2, &|_| {});
        assert_eq!(pool.worker_count(), 1);
        for _ in 0..3 {
            render(&mut pool);
            assert_eq!(pool.worker_count(), max_threads as usize - 1);
        }
    }
}

#[test]
fn one_thread_or_no_number_starts_no_worker() {
    let caller = thread::current().id();
    for max_threads in [0, 1] {
        let counters = Counters::default();
        let mut pool = counters.pool(max_threads, usize::MAX);
        pool.run(50, &|_| assert_eq!(thread::current().id(), caller));
        assert_eq!((pool.worker_count(), counters.counts()), (0, (0, 0)));
    }
}

#[test]
fn every_number_is_done_once_and_the_result_is_that_of_one_thread() {
    let expected = render(&mut Pool::new(1));
    for max_threads in [2, 3, 8] {
        let mut pool = Pool::new(max_threads);
        for _ in 0..50 {
            assert!(render(&mut pool) == expected, "{max_threads} threads");
        }
    }
    Pool::new(4).run(0, &|_| panic!("there is no number"));
}

#[test]
fn tasks_run_at_the_same_time() {
    // Each task waits for the other two, which only threads of their own can do.
    let barrier = Barrier::new(3);
    Pool::new(3).run(3, &|_| {
        barrier.wait();
    });
}

#[test]
fn dropping_the_pool_waits_for_every_worker() {
    let counters = Counters::default();
    let mut pool = counters.pool(6, usize::MAX);
    render(&mut pool);
    assert_eq!(counters.counts(), (5, 0));

    drop(pool);

    assert_eq!(counters.counts(), (5, 5));
}

#[test]
fn threads_that_cannot_be_started_change_nothing_but_the_time() {
    let expected = render(&mut Pool::new(1));
    for available in [0, 1, 2] {
        let counters = Counters::default();
        let mut pool = counters.pool(8, available);
        for _ in 0..3 {
            assert!(render(&mut pool) == expected, "{available} threads");
            assert_eq!(pool.worker_count(), available);
        }
        drop(pool);
        assert_eq!(counters.counts(), (available, available));
    }
}

#[test]
fn a_task_that_panics_leaves_no_borrow_behind() {
    let mut pool = Pool::new(3);
    let calls = AtomicUsize::new(0);
    let had_turn = AtomicBool::new(false);
    let result = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| {
        let caller = thread::current().id();
        pool.run(100, &|_| {
            calls.fetch_add(1, Ordering::SeqCst);
            if thread::current().id() == caller {
                had_turn.store(true, Ordering::SeqCst);
                panic!("the share of the caller");
            }
            // The caller gets a turn while this waits. The other worker may get none: the panic takes back what is left.
            while !had_turn.load(Ordering::SeqCst) {
                thread::yield_now();
            }
        });
    }));

    let after = calls.load(Ordering::SeqCst);
    assert!(result.is_err());
    assert_eq!(render(&mut pool), render(&mut Pool::new(1)));
    assert_eq!(calls.load(Ordering::SeqCst), after);
}
