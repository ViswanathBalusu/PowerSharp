//! `resample` with pictures of any size, stride and filter, and with wrong descriptions (T26.14.02, TR-NAT-005, FR-NAT-032).

use ps_fuzz::budget_alloc::BudgetAlloc;

#[global_allocator]
static ALLOCATOR: BudgetAlloc = BudgetAlloc;

fn main() -> std::process::ExitCode {
    ps_fuzz::driver::run("resample", ps_fuzz::pixels::resample)
}
