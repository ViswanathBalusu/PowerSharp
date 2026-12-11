//! `cargo xtask repro-check --rid <rid>` (spec 26 FR-NAT-213, TR-NAT-007).
//!
//! Skeleton: the double build and the byte comparison come with S26.16. Until then the command parses its arguments and
//! exits with status 3. The repository-level check of the first native assets is `powersharp-eng native-double-build`.

use crate::rids::Rid;
use crate::tool::{Failure, Outcome};

/// Reports that `repro-check` has no implementation yet.
///
/// # Errors
///
/// Always returns a [`Failure`] with exit status 3.
pub fn run(rid: Rid) -> Outcome {
    Err(Failure::not_implemented(format!(
        "`repro-check --rid {}` is not implemented yet (story S26.16)",
        rid.rid
    )))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::rids;
    use crate::tool::EXIT_NOT_IMPLEMENTED;

    #[test]
    fn repro_check_exits_with_the_not_implemented_status() {
        let failure = run(rids::find("win-x64").unwrap()).unwrap_err();

        assert_eq!(failure.code, EXIT_NOT_IMPLEMENTED);
        assert!(failure.message.contains("not implemented"));
        assert!(failure.message.contains("win-x64"));
    }
}
