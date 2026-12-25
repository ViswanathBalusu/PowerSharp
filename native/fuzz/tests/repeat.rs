//! The targets `resample`, `blur` and `abi_sequence` on 100,000 inputs each, which are the same in every run (T26.14.02,
//! TR-NAT-005, FR-NAT-032). The programs of the targets make the same inputs with `-runs=100000`; with the counters of the compiler
//! they find more (seeds/README.md).

use std::path::Path;
use std::sync::{Mutex, PoisonError};

use powersharp_render::abi_types::{
    PS_ERR_CALLBACK, PS_ERR_CANCELLED, PS_ERR_DECODE, PS_ERR_INVALID_ARGUMENT, PS_ERR_LIMIT,
    PS_ERR_UNSUPPORTED, PS_OK, PsStatus,
};
use ps_fuzz::budget_alloc::BudgetAlloc;
use ps_fuzz::{api, driver, pixels, sequence};

#[global_allocator]
static ALLOCATOR: BudgetAlloc = BudgetAlloc;

const RUNS: u64 = 100_000;

/// The limits of the allocator hold for the process, so one target runs at a time.
static TURN: Mutex<()> = Mutex::new(());

/// Runs a target. Each status of `expected` has to come in at least one of a thousand inputs, so that the test
/// is not one of refusals.
fn repeat(name: &str, target: fn(&[u8]), expected: &[PsStatus]) {
    let _turn = TURN.lock().unwrap_or_else(PoisonError::into_inner);
    let before: Vec<u64> = expected.iter().map(|&status| api::times(status)).collect();
    let seeds = Path::new(env!("CARGO_MANIFEST_DIR"))
        .join("seeds")
        .join(name);
    let prefix = format!("{}/{name}-", env!("CARGO_TARGET_TMPDIR"));

    let result = driver::repeat(name, target, RUNS, &prefix, &seeds);

    assert_eq!(result, Ok(()));
    for (&status, before) in expected.iter().zip(before) {
        let times = api::times(status) - before;
        println!("{name}: status {status} came {times} times");
        assert!(times >= RUNS / 1000, "status {status} came {times} times");
    }
}

#[test]
fn resample() {
    let expected = [PS_OK, PS_ERR_INVALID_ARGUMENT, PS_ERR_LIMIT];
    repeat("resample", pixels::resample, &expected);
}

#[test]
fn blur() {
    let expected = [PS_OK, PS_ERR_INVALID_ARGUMENT, PS_ERR_LIMIT];
    repeat("blur", pixels::blur, &expected);
}

#[test]
fn abi_sequence() {
    let expected = [
        PS_OK,
        PS_ERR_INVALID_ARGUMENT,
        PS_ERR_DECODE,
        PS_ERR_LIMIT,
        PS_ERR_CANCELLED,
        PS_ERR_CALLBACK,
        PS_ERR_UNSUPPORTED,
    ];
    repeat("abi_sequence", sequence::run, &expected);
}
