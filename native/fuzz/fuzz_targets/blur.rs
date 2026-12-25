//! `blur` with pictures of any size and stride and any two standard deviations (T26.14.02, TR-NAT-005, FR-NAT-032).

use ps_fuzz::budget_alloc::BudgetAlloc;

#[global_allocator]
static ALLOCATOR: BudgetAlloc = BudgetAlloc;

fn main() -> std::process::ExitCode {
    ps_fuzz::driver::run("blur", ps_fuzz::pixels::blur)
}
