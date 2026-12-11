//! `cargo xtask pack --artifacts <dir> --out <dir>` (spec 26 FR-NAT-006, FR-NAT-214).
//!
//! Skeleton: the package staging, the notices check and the SBOM come with S26.16. Until then the command parses its
//! arguments and exits with status 3.

use std::path::Path;

use crate::tool::{Failure, Outcome};

/// Reports that `pack` has no implementation yet.
///
/// # Errors
///
/// Always returns a [`Failure`] with exit status 3.
pub fn run(artifacts: &Path, out: &Path) -> Outcome {
    Err(Failure::not_implemented(format!(
        "`pack --artifacts {} --out {}` is not implemented yet (story S26.16)",
        artifacts.display(),
        out.display()
    )))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::tool::EXIT_NOT_IMPLEMENTED;

    #[test]
    fn pack_exits_with_the_not_implemented_status() {
        let failure = run(Path::new("a"), Path::new("b")).unwrap_err();

        assert_eq!(failure.code, EXIT_NOT_IMPLEMENTED);
        assert!(failure.message.contains("not implemented"));
        assert!(failure.message.contains("S26.16"));
    }
}
