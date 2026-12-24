//! The version step that a change of the ABI needs (T26.17.01, FR-NAT-022).
//!
//! `baseline/released/` holds the layouts and table entries of the last released version. A field or table entry that was
//! changed or removed asks for a new major version, one that was appended to a struct which begins with `size` for a new
//! minor version, and equal layouts for the same version.

#![allow(
    clippy::panic,
    clippy::unwrap_used,
    clippy::indexing_slicing,
    reason = "a test may stop at a broken fixture"
)]

use std::collections::BTreeMap;

use powersharp_render::version::{ABI_MAJOR, ABI_MINOR};
use ps_abi_tests::{BASELINE_PTR32, BASELINE_PTR64, Layout, parse_baseline};

const RELEASED_PTR64: &str = include_str!("../baseline/released/layout-ptr64.txt");
const RELEASED_PTR32: &str = include_str!("../baseline/released/layout-ptr32.txt");

type Layouts = BTreeMap<String, Layout>;

/// How far two layouts are apart.
#[derive(Clone, Copy, Debug, PartialEq, Eq, PartialOrd, Ord)]
enum Change {
    None,
    /// Structs, fields at the end of structs or table entries were added.
    Added,
    /// A caller of the released version reads something else than before.
    Broken,
}

/// The version of the first line, `# ABI <major>.<minor>`.
fn version(released: &str) -> (u16, u16) {
    let line = released.lines().next().unwrap();
    let (major, minor) = line
        .strip_prefix("# ABI ")
        .and_then(|version| version.split_once('.'))
        .unwrap();
    (major.parse().unwrap(), minor.parse().unwrap())
}

fn fields<'a>(layouts: &'a Layouts, name: &str) -> Vec<(&'a str, Layout)> {
    let prefix = format!("{name}.");
    let fields = layouts.iter().filter_map(|(field, &layout)| {
        let field = field.strip_prefix(&prefix)?;
        Some((field, layout))
    });
    fields.collect()
}

/// The change from the released layouts to the current ones, with the reason of the first break.
fn compare(released: &Layouts, current: &Layouts) -> (Change, String) {
    let mut change = Change::None;
    for (name, old) in released.iter().filter(|(name, _)| !name.contains('.')) {
        let Some(new) = current.get(name) else {
            return (Change::Broken, format!("{name} was removed"));
        };
        let old_fields = fields(released, name);
        let end = old_fields
            .iter()
            .map(|(_, field)| field.offset + field.size)
            .max();
        for (field, layout) in &old_fields {
            if current.get(&format!("{name}.{field}")) != Some(layout) {
                return (
                    Change::Broken,
                    format!("{name}.{field} was changed or removed"),
                );
            }
        }
        let added: Vec<_> = fields(current, name)
            .into_iter()
            .filter(|(field, _)| !old_fields.iter().any(|(old, _)| old == field))
            .collect();
        if added.is_empty() {
            if old != new {
                return (
                    Change::Broken,
                    format!("{name} has another size or alignment"),
                );
            }
            continue;
        }
        // `size` tells the library which fields a caller has, so it has to grow with each addition.
        let has_size = released
            .get(&format!("{name}.size"))
            .is_some_and(|size| size.offset == 0);
        let is_appended = added
            .iter()
            .all(|(_, field)| Some(field.offset) >= end && field.offset >= old.size);
        if !has_size || !is_appended || new.align != old.align || new.size <= old.size {
            let field = added[0].0;
            return (
                Change::Broken,
                format!("{name}.{field} cannot be told by `size`"),
            );
        }
        change = Change::Added;
    }
    let is_new = |name: &&String| !released.contains_key(*name);
    if current.keys().any(|name| is_new(&name)) {
        change = change.max(Change::Added);
    }
    (change, String::new())
}

/// Checks that the current version is the one that the change from the released layouts needs.
fn check(released: &str, current: &str, now: (u16, u16)) -> Result<(), String> {
    let (major, minor) = version(released);
    let (change, reason) = compare(
        &parse_baseline(released).unwrap(),
        &parse_baseline(current).unwrap(),
    );
    let is_right = match change {
        Change::None => now == (major, minor),
        Change::Added => now == (major, minor + 1),
        Change::Broken => now == (major + 1, 0),
    };
    if is_right {
        return Ok(());
    }
    Err(format!(
        "{change:?} since ABI {major}.{minor}, but the version is {}.{}. {reason}",
        now.0, now.1
    ))
}

const RELEASED: &str = "\
# ABI 1.4
PsOptions 0 16 8
PsOptions.size 0 4 4
PsOptions.threads 4 4 4
PsOptions.pixels 8 8 8
PsPlain 0 8 4
PsPlain.width 0 4 4
PsPlain.height 4 4 4
";

#[test]
fn the_version_fits_the_changes_since_the_last_release() {
    let now = (ABI_MAJOR, ABI_MINOR);
    assert_eq!(check(RELEASED_PTR64, BASELINE_PTR64, now), Ok(()));
    assert_eq!(check(RELEASED_PTR32, BASELINE_PTR32, now), Ok(()));
}

#[test]
fn equal_layouts_keep_the_version() {
    assert_eq!(check(RELEASED, RELEASED, (1, 4)), Ok(()));
    assert!(check(RELEASED, RELEASED, (1, 5)).is_err());
    assert!(check(RELEASED, RELEASED, (2, 0)).is_err());
}

#[test]
fn an_appended_field_needs_a_minor_version() {
    let current = RELEASED.replace(
        "PsOptions 0 16 8",
        "PsOptions 0 24 8\nPsOptions.more 16 4 4",
    );
    assert_eq!(check(RELEASED, &current, (1, 5)), Ok(()));
    for wrong in [(1, 4), (1, 6), (2, 0)] {
        assert!(check(RELEASED, &current, wrong).is_err(), "{wrong:?}");
    }
}

#[test]
fn a_new_struct_needs_a_minor_version() {
    let current = format!("{RELEASED}PsNew 0 4 4\nPsNew.size 0 4 4\n");
    assert_eq!(check(RELEASED, &current, (1, 5)), Ok(()));
    assert!(check(RELEASED, &current, (1, 4)).is_err());
}

#[test]
fn a_change_that_a_caller_sees_needs_a_major_version() {
    let swapped = RELEASED
        .replace("threads 4 4 4", "threads 0 4 4")
        .replace("PsOptions.size 0 4 4", "PsOptions.size 4 4 4");
    let removed = RELEASED.replace("PsOptions.threads 4 4 4\n", "");
    let removed_struct = RELEASED.replace("PsPlain", "PsOther");
    let wider = RELEASED.replace("PsPlain.height 4 4 4", "PsPlain.height 4 2 2");
    let grown = RELEASED.replace("PsOptions 0 16 8", "PsOptions 0 24 8");
    // Nothing tells the library whether a caller has the new field.
    let without_size = RELEASED.replace("PsPlain 0 8 4", "PsPlain 0 12 4\nPsPlain.depth 8 4 4");
    for current in [
        &swapped,
        &removed,
        &removed_struct,
        &wider,
        &grown,
        &without_size,
    ] {
        assert_eq!(check(RELEASED, current, (2, 0)), Ok(()), "{current}");
        for wrong in [(1, 4), (1, 5)] {
            assert!(
                check(RELEASED, current, wrong).is_err(),
                "{wrong:?} {current}"
            );
        }
    }
}

#[test]
fn a_field_in_the_padding_needs_a_major_version() {
    let released = RELEASED.replace("PsOptions.threads 4 4 4\n", "");
    let error = check(&released, RELEASED, (1, 5)).unwrap_err();
    assert!(error.contains("PsOptions.threads"), "{error}");
}
