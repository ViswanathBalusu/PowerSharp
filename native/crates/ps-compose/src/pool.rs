//! The worker threads of a context (FR-NAT-069, T26.10.02).
//!
//! [`Pool::run`] gives the numbers from 0 to `count` to a function, spread over the calling thread and the workers, and
//! returns when all are done. A context calls it after its prefetch phase only, and outside of it every worker waits, so a
//! callback never runs beside a worker that works (FR-NAT-029).
//!
//! The first call that has work for a worker starts it. A thread that the system does not give is not asked for again; the
//! others and the caller do its share. What a function computes for a number must not depend on the thread, and then the
//! result does not depend on how many there are. Dropping the pool ends the workers and waits for them.

use core::cell::RefCell;
use core::fmt;
use core::num::NonZeroUsize;
use std::io;
use std::sync::{Arc, Condvar, Mutex, MutexGuard, PoisonError};
use std::thread::{Builder, JoinHandle};

use ps_raster::Crew;
use ps_simd::Kernels;

/// What a worker thread executes.
pub type Body = Box<dyn FnOnce() + Send>;

/// Starts a thread.
pub type Spawn = Box<dyn Fn(Body) -> io::Result<JoinHandle<()>> + Send + Sync>;

/// A function that [`Pool::run`] borrows, without the lifetime of the borrow.
#[derive(Clone, Copy)]
struct Task(*const (dyn Fn(usize) + Sync));

// SAFETY: the function is `Sync`, so it may be called from any thread; `Pool::run` keeps it alive while a thread can reach it.
unsafe impl Send for Task {}

/// The work of one [`Pool::run`].
struct Job {
    task: Task,
    next: usize,
    count: usize,
    /// The numbers that were given out and are not done.
    active: usize,
}

#[derive(Default)]
struct Queue {
    job: Option<Job>,
    is_closed: bool,
}

#[derive(Default)]
struct Shared {
    queue: Mutex<Queue>,
    /// There is a job, or the pool was closed.
    work: Condvar,
    /// The last number of the job is done.
    done: Condvar,
}

impl Shared {
    /// The queue is consistent whenever the lock is free, so a panic elsewhere (in tests; the library aborts) is no matter.
    fn lock(&self) -> MutexGuard<'_, Queue> {
        self.queue.lock().unwrap_or_else(PoisonError::into_inner)
    }
}

/// Counts a number as done, also when the function panics, so that nobody waits for it forever.
struct Active<'a>(&'a Shared);

impl Drop for Active<'_> {
    fn drop(&mut self) {
        let mut queue = self.0.lock();
        if let Some(job) = &mut queue.job {
            job.active = job.active.saturating_sub(1);
            if job.active == 0 && job.next >= job.count {
                self.0.done.notify_all();
            }
        }
    }
}

impl Queue {
    /// The next number of the job.
    fn take(&mut self) -> Option<(Task, usize)> {
        let job = self.job.as_mut().filter(|job| job.next < job.count)?;
        let index = job.next;
        job.next = index.saturating_add(1);
        job.active = job.active.saturating_add(1);
        Some((job.task, index))
    }
}

/// Does the numbers of the current job until none is left.
fn work<'a>(shared: &'a Shared, mut queue: MutexGuard<'a, Queue>) {
    while let Some((task, index)) = queue.take() {
        drop(queue);
        {
            let _active = Active(shared);
            // SAFETY: `take` counted the number as active, and `Pool::run`, which borrows the function, does not return
            // before `_active` is dropped.
            let task = unsafe { &*task.0 };
            task(index);
        }
        queue = shared.lock();
    }
}

fn worker(shared: &Shared) {
    loop {
        let queue = shared.lock();
        let idle = |queue: &mut Queue| {
            !queue.is_closed && queue.job.as_ref().is_none_or(|job| job.next >= job.count)
        };
        let queue = shared
            .work
            .wait_while(queue, idle)
            .unwrap_or_else(PoisonError::into_inner);
        if queue.is_closed {
            return;
        }
        work(shared, queue);
    }
}

/// Ends the job when [`Pool::run`] does, also by a panic: the function is borrowed no longer than that.
struct Running<'a>(&'a Shared);

impl Drop for Running<'_> {
    fn drop(&mut self) {
        let mut queue = self.0.lock();
        if let Some(job) = &mut queue.job {
            // Nothing is left unless the caller's share panicked.
            job.next = job.count;
        }
        let mut queue = self
            .0
            .done
            .wait_while(queue, |queue| {
                queue.job.as_ref().is_some_and(|job| job.active > 0)
            })
            .unwrap_or_else(PoisonError::into_inner);
        queue.job = None;
    }
}

/// The worker threads of one context.
pub struct Pool {
    shared: Arc<Shared>,
    workers: Vec<JoinHandle<()>>,
    /// The most workers: one less than the threads of a render, or fewer once a thread could not be started.
    most: usize,
    spawn: Option<Spawn>,
}

impl fmt::Debug for Pool {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter
            .debug_struct("Pool")
            .field("workers", &self.workers.len())
            .field("most", &self.most)
            .finish_non_exhaustive()
    }
}

impl Pool {
    /// A pool for renders on up to `max_threads` threads, the calling one included; 0 is taken as 1. It starts no thread
    /// yet.
    #[must_use]
    pub fn new(max_threads: u32) -> Self {
        Self {
            shared: Arc::default(),
            workers: Vec::new(),
            most: usize::try_from(max_threads)
                .unwrap_or(usize::MAX)
                .saturating_sub(1),
            spawn: None,
        }
    }

    /// A pool that starts its threads with `spawn`, for tests.
    #[must_use]
    pub fn with_spawn(max_threads: u32, spawn: Spawn) -> Self {
        let mut pool = Self::new(max_threads);
        pool.spawn = Some(spawn);
        pool
    }

    /// The number of worker threads that run.
    #[must_use]
    pub const fn worker_count(&self) -> usize {
        self.workers.len()
    }

    /// Calls `task` once with each number below `count`, on several threads at a time and in no fixed order, and returns
    /// when every call has.
    pub fn run(&mut self, count: usize, task: &(dyn Fn(usize) + Sync)) {
        let Some(count) = NonZeroUsize::new(count) else {
            return;
        };
        // The caller takes a share.
        self.start(count.get().saturating_sub(1));
        if self.workers.is_empty() {
            (0..count.get()).for_each(task);
            return;
        }
        let task: *const (dyn Fn(usize) + Sync + '_) = task;
        // SAFETY: the types differ in the lifetime only. The pointer is used while the job exists, and `Running` ends the
        // job before this function returns.
        let task = Task(unsafe {
            core::mem::transmute::<*const (dyn Fn(usize) + Sync + '_), *const (dyn Fn(usize) + Sync)>(
                task,
            )
        });
        let mut queue = self.shared.lock();
        queue.job = Some(Job {
            task,
            next: 0,
            count: count.get(),
            active: 0,
        });
        let _running = Running(&self.shared);
        // A worker that is not waiting sees the job before it does, so no more have to be woken than have work.
        for _ in 1..count.get().min(self.workers.len().saturating_add(1)) {
            self.shared.work.notify_one();
        }
        work(&self.shared, queue);
    }

    /// Starts workers until there are `wanted` or the most.
    fn start(&mut self, wanted: usize) {
        while self.workers.len() < wanted.min(self.most) {
            let shared = Arc::clone(&self.shared);
            let body: Body = Box::new(move || worker(&shared));
            let started = match self.workers.try_reserve(1) {
                Ok(()) => match &self.spawn {
                    Some(spawn) => spawn(body),
                    None => Builder::new()
                        .name("powersharp-render".to_owned())
                        .spawn(body),
                },
                Err(_) => Err(io::ErrorKind::OutOfMemory.into()),
            };
            match started {
                Ok(handle) => self.workers.push(handle),
                Err(_) => self.most = self.workers.len(),
            }
        }
    }
}

/// The threads of a pool, and the kernels that they use, for the steps of one call.
#[derive(Debug)]
pub struct Threads<'p> {
    pool: RefCell<&'p mut Pool>,
    count: usize,
    kernels: &'static Kernels,
}

impl<'p> Threads<'p> {
    /// The calling thread and the workers of `pool`.
    pub fn new(pool: &'p mut Pool, kernels: &'static Kernels) -> Self {
        let count = pool.most.saturating_add(1);
        Self {
            pool: RefCell::new(pool),
            count,
            kernels,
        }
    }
}

impl Crew for Threads<'_> {
    fn threads(&self) -> usize {
        self.count
    }

    fn kernels(&self) -> &'static Kernels {
        self.kernels
    }

    fn run(&self, count: usize, task: &(dyn Fn(usize) + Sync)) {
        // `Threads` is not `Sync`, so a task cannot ask for threads, and the pool is free.
        match self.pool.try_borrow_mut() {
            Ok(mut pool) => pool.run(count, task),
            Err(_) => (0..count).for_each(task),
        }
    }
}

impl Drop for Pool {
    fn drop(&mut self) {
        self.shared.lock().is_closed = true;
        self.shared.work.notify_all();
        for worker in self.workers.drain(..) {
            // An error is the panic of a worker, which ended with it.
            let _ = worker.join();
        }
    }
}
