//! Pages with random commands and resources, drawn on 256 x 256 pixels (T26.14.01, TR-NAT-005, FR-NAT-240).

use ps_fuzz::budget_alloc::BudgetAlloc;

#[global_allocator]
static ALLOCATOR: BudgetAlloc = BudgetAlloc;

fn main() -> std::process::ExitCode {
    ps_fuzz::driver::run("render_commands", ps_fuzz::targets::render_commands)
}
