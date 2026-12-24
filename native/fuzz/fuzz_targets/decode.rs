//! `display_list_load` with any bytes (T26.14.01, TR-NAT-005, FR-NAT-032).

use ps_fuzz::budget_alloc::BudgetAlloc;

#[global_allocator]
static ALLOCATOR: BudgetAlloc = BudgetAlloc;

fn main() -> std::process::ExitCode {
    ps_fuzz::driver::run("decode", ps_fuzz::targets::decode)
}
