//! `cargo xtask gate --rid <rid>` (spec 26 FR-NAT-190..194).
//!
//! Skeleton: the benchmark run, the speedup computation and `native/gate/<rid>.json` come with S26.15. Until then the
//! command parses its arguments and exits with status 3.

use crate::rids::Rid;
use crate::tool::{Failure, Outcome};

/// Reports that `gate` has no implementation yet.
///
/// # Errors
///
/// Always returns a [`Failure`] with exit status 3.
pub fn run(rid: Rid) -> Outcome {
    Err(Failure::not_implemented(format!(
        "`gate --rid {}` is not implemented yet (story S26.15)",
        rid.rid
    )))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::rids;
    use crate::tool::EXIT_NOT_IMPLEMENTED;

    #[test]
    fn gate_exits_with_the_not_implemented_status() {
        let failure = run(rids::find("linux-x64").unwrap()).unwrap_err();

        assert_eq!(failure.code, EXIT_NOT_IMPLEMENTED);
        assert!(failure.message.contains("not implemented"));
        assert!(failure.message.contains("linux-x64"));
    }
}
