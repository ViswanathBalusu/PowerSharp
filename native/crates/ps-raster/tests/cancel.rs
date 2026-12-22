//! The cancel flag (T26.03.04, FR-NAT-030).

use core::ptr;
use core::sync::atomic::{AtomicI32, Ordering};

use ps_raster::cancel::{Cancel, Cancelled, ROWS_PER_POLL};

#[test]
fn a_null_flag_never_cancels() {
    // SAFETY: null is allowed.
    let cancel = unsafe { Cancel::from_ptr(ptr::null()) };

    assert!(!cancel.is_set());
    assert_eq!(cancel.check(), Ok(()));
    assert_eq!(cancel.check_row(0), Ok(()));
    assert_eq!(Cancel::NEVER.check(), Ok(()));
}

#[test]
fn a_flag_that_is_set_before_the_call_cancels_at_the_first_poll() {
    for value in [1, -1, i32::MIN] {
        let flag = value;
        // SAFETY: the flag is a live local that nothing writes.
        let cancel = unsafe { Cancel::from_ptr(&flag) };

        assert_eq!(cancel.check(), Err(Cancelled));
        assert_eq!(cancel.check_row(0), Err(Cancelled));
    }
}

#[test]
fn a_check_sees_a_flag_that_is_set_later() {
    let flag = AtomicI32::new(0);
    let cancel = Cancel::new(&flag);

    assert_eq!(cancel.check(), Ok(()));
    flag.store(1, Ordering::Relaxed);
    assert_eq!(cancel.check(), Err(Cancelled));
}

#[test]
fn a_row_loop_polls_every_64_rows() {
    let flag = AtomicI32::new(0);
    let cancel = Cancel::new(&flag);
    let rows_until_stop = |set_at: u32| {
        flag.store(0, Ordering::Relaxed);
        (0..1000).find(|&row| {
            let stopped = cancel.check_row(row).is_err();
            if row == set_at {
                flag.store(1, Ordering::Relaxed);
            }
            stopped
        })
    };

    assert_eq!(ROWS_PER_POLL, 64);
    assert_eq!(rows_until_stop(0), Some(64));
    assert_eq!(rows_until_stop(63), Some(64));
    assert_eq!(rows_until_stop(64), Some(128));
    assert_eq!(rows_until_stop(959), Some(960));
    assert_eq!(rows_until_stop(960), None);
}

#[test]
fn a_worker_thread_can_poll_the_flag() {
    let flag = AtomicI32::new(0);
    let cancel = Cancel::new(&flag);
    std::thread::scope(|scope| {
        let worker = scope.spawn(move || {
            while cancel.check().is_ok() {
                std::thread::yield_now();
            }
            true
        });
        flag.store(1, Ordering::Relaxed);
        assert!(worker.join().unwrap());
    });
}
