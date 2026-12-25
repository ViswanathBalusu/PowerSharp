//! The size of a library against its budget (spec 26 FR-NAT-217, NFR-NAT-007, T26.16.06).
//!
//! The budgets are in `size-budget.json`: 3 MB for a stripped dynamic library and 10 MB for a static one. `build` writes the size to
//! `size-report.json` beside the library, also when it is over the budget, so that the report of a failed build says by how much.

use std::path::Path;

use crate::json::{self, Json, object};
use crate::rids::Rid;
use crate::source;
use crate::tool::{self, Failure, Outcome};

/// The file of the budgets in `native/`.
const BUDGETS: &str = "size-budget.json";

/// The file of the size beside a library.
pub const REPORT: &str = "size-report.json";

/// The budget for `rid` in the text of the budget file, in bytes.
fn budget(text: &str, rid: &Rid) -> Result<u64, String> {
    let key = if rid.is_static() {
        "staticLibraryBytes"
    } else {
        "dynamicLibraryBytes"
    };
    json::parse(text)?
        .get(key)
        .and_then(Json::as_u64)
        .ok_or_else(|| format!("{BUDGETS} has no whole number `{key}`"))
}

/// What is wrong with a library of `bytes`.
fn judge(rid: &Rid, bytes: u64, budget: u64) -> Result<(), String> {
    if bytes <= budget {
        return Ok(());
    }
    Err(format!(
        "{} for {} has {bytes} bytes, {} more than its budget of {budget} (FR-NAT-217)",
        rid.artifact,
        rid.rid,
        bytes - budget
    ))
}

/// Writes the size of `library` to `folder` and compares it with the budget.
///
/// # Errors
///
/// Returns a [`Failure`] when the library is larger than its budget, and when a file cannot be read or written.
pub fn check(rid: &Rid, library: &Path, folder: &Path) -> Outcome {
    let failed = |error: std::io::Error| Failure::new(format!("the size report: {error}"));
    let bytes = std::fs::metadata(library).map_err(failed)?.len();
    let budget = source::read(&tool::native_root().join(BUDGETS))
        .and_then(|text| budget(&text, rid))
        .map_err(Failure::new)?;
    let report = object([
        ("rid", rid.rid.into()),
        ("file", rid.artifact.into()),
        ("bytes", bytes.into()),
        ("budgetBytes", budget.into()),
    ]);
    std::fs::write(folder.join(REPORT), json::write(&report)).map_err(failed)?;
    println!("xtask: {bytes} of {budget} bytes");
    judge(rid, bytes, budget).map_err(Failure::new)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::rids;

    /// The numbers of FR-NAT-217, which a change of the file has to agree with.
    #[test]
    fn the_budgets_are_those_of_the_spec() {
        let text = source::read(&tool::native_root().join(BUDGETS)).unwrap();
        for rid in rids::ALL {
            let expected = if rid.is_static() { 10 } else { 3 } * 1024 * 1024;
            assert_eq!(budget(&text, &rid), Ok(expected), "{}", rid.rid);
        }
    }

    #[test]
    fn a_library_may_be_as_large_as_its_budget_and_no_larger() {
        for (rid, budget) in [("linux-x64", 3_145_728), ("ios-arm64", 10_485_760)] {
            let rid = rids::find(rid).unwrap();
            assert_eq!(judge(&rid, budget, budget), Ok(()));
            let problem = judge(&rid, budget + 1, budget).unwrap_err();
            assert!(problem.contains(" 1 more than"), "{problem}");
            assert!(problem.contains(rid.rid), "{problem}");
        }
    }

    #[test]
    fn a_budget_that_is_not_a_number_is_an_error() {
        let rid = rids::find("linux-x64").unwrap();
        assert!(budget("{}", &rid).is_err());
        assert!(budget(r#"{"dynamicLibraryBytes": "3"}"#, &rid).is_err());
        assert!(budget(r#"{"dynamicLibraryBytes": 3.5}"#, &rid).is_err());
    }

    #[test]
    fn the_report_is_written_for_a_library_that_is_too_large_too() {
        let folder = tool::native_root()
            .join("target")
            .join(format!("size-test-{}", std::process::id()));
        std::fs::create_dir_all(&folder).unwrap();
        let rid = rids::find("osx-arm64").unwrap();
        let library = folder.join(rid.artifact);
        std::fs::write(&library, vec![0; 3_145_729]).unwrap();

        let failure = check(&rid, &library, &folder).unwrap_err();
        let report = json::parse(&source::read(&folder.join(REPORT)).unwrap()).unwrap();
        std::fs::remove_dir_all(&folder).unwrap();

        assert!(failure.message.contains("1 more"), "{}", failure.message);
        assert_eq!(report.get("bytes").and_then(Json::as_u64), Some(3_145_729));
        assert_eq!(report.get("rid").and_then(Json::as_str), Some("osx-arm64"));
    }
}
