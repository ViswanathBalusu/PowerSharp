//! The functions of the table in any order, with handles that are live, null or of another kind (T26.14.02, TR-NAT-005, FR-NAT-032).

use ps_fuzz::budget_alloc::BudgetAlloc;

#[global_allocator]
static ALLOCATOR: BudgetAlloc = BudgetAlloc;

fn main() -> std::process::ExitCode {
    ps_fuzz::driver::run("abi_sequence", ps_fuzz::sequence::run)
}
