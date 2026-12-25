//! The list of what is in the native libraries, as an SPDX 2.2 document (spec 26 FR-NAT-214, FR-PLT-037, T26.16.02).
//!
//! SPDX 2.2 is the version of the document that every package has (`eng/Packaging.targets`). That one lists files; this one lists the crates
//! that a library was linked from, with version, license, checksum and the place on crates.io.

use std::collections::BTreeMap;

use crate::deps::{Crate, Graph, closure};
use crate::json::{Json, object};
use crate::sha256;

/// The crate that is built into each library.
const LIBRARY: &str = "powersharp-render";

/// The checksums of `Cargo.lock` by name and version. `cargo metadata` does not have them.
#[must_use]
pub fn checksums(lock: &str) -> BTreeMap<(String, String), String> {
    let mut checksums = BTreeMap::new();
    for package in lock.split("[[package]]").skip(1) {
        let field = |key: &str| {
            package.lines().find_map(|line| {
                let value = line.strip_prefix(key)?.strip_prefix(" = \"")?;
                value.strip_suffix('"').map(str::to_owned)
            })
        };
        if let (Some(name), Some(version), Some(checksum)) =
            (field("name"), field("version"), field("checksum"))
        {
            checksums.insert((name, version), checksum);
        }
    }
    checksums
}

/// The identifier of a crate in the document, which may have letters, digits, dots and dashes only.
fn identifier(own: &Crate) -> String {
    let text: String = format!("{}-{}", own.name, own.version)
        .chars()
        .map(|character| match character {
            'a'..='z' | 'A'..='Z' | '0'..='9' | '.' | '-' => character,
            _ => '-',
        })
        .collect();
    format!("SPDXRef-Package-{text}")
}

fn package(own: &Crate, checksum: Option<&String>) -> Json {
    let license = own.license.as_deref().unwrap_or("NOASSERTION");
    let location = if own.source.is_some() {
        format!(
            "https://crates.io/api/v1/crates/{}/{}/download",
            own.name, own.version
        )
    } else {
        "NOASSERTION".to_owned()
    };
    let mut members = vec![
        ("name", own.name.as_str().into()),
        ("SPDXID", identifier(own).into()),
        ("versionInfo", own.version.as_str().into()),
        ("downloadLocation", location.into()),
        ("filesAnalyzed", Json::Bool(false)),
        ("licenseConcluded", license.into()),
        ("licenseDeclared", license.into()),
        ("copyrightText", "NOASSERTION".into()),
    ];
    if let Some(checksum) = checksum {
        members.push((
            "checksums",
            vec![object([
                ("algorithm", "SHA256".into()),
                ("checksumValue", checksum.as_str().into()),
            ])]
            .into(),
        ));
    }
    object(members)
}

/// The document for the crates of `graph`.
///
/// `created` is the time of the sources (`yyyy-MM-ddTHH:mm:ssZ`), so that two packs of one commit are equal.
///
/// # Errors
///
/// Returns a message when the library is not in the graph or a crate of others has no checksum.
pub fn document(graph: &Graph, lock: &str, created: &str) -> Result<Json, String> {
    let checksums = checksums(lock);
    let ids = closure(graph, &[LIBRARY]);
    let crates: Vec<&Crate> = ids.iter().filter_map(|id| graph.get(id)).collect();
    let library = crates
        .iter()
        .find(|own| own.name == LIBRARY)
        .ok_or_else(|| format!("{LIBRARY} is not in the graph"))?;

    let mut packages = Vec::new();
    let mut relations = vec![(
        "SPDXRef-DOCUMENT".to_owned(),
        "DESCRIBES",
        identifier(library),
    )];
    for own in &crates {
        let checksum = checksums.get(&(own.name.clone(), own.version.clone()));
        if own.source.is_some() && checksum.is_none() {
            return Err(format!(
                "Cargo.lock has no checksum of {} {}",
                own.name, own.version
            ));
        }
        packages.push((identifier(own), package(own, checksum)));
        for target in own.links.iter().filter_map(|id| graph.get(id)) {
            relations.push((identifier(own), "DEPENDS_ON", identifier(target)));
        }
        for target in own.builds.iter().filter_map(|id| graph.get(id)) {
            relations.push((identifier(target), "BUILD_DEPENDENCY_OF", identifier(own)));
        }
    }
    packages.sort_by(|left, right| left.0.cmp(&right.0));
    relations.sort();
    relations.dedup();
    let names: Vec<&str> = packages.iter().map(|(name, _)| name.as_str()).collect();
    // Another graph, another document.
    let digest = sha256::hex(format!("{names:?}{relations:?}{lock}").as_bytes());

    Ok(object([
        ("spdxVersion", "SPDX-2.2".into()),
        ("dataLicense", "CC0-1.0".into()),
        ("SPDXID", "SPDXRef-DOCUMENT".into()),
        ("name", format!("{LIBRARY} {}", library.version).into()),
        (
            "documentNamespace",
            format!(
                "http://spdx.org/spdxdocs/{LIBRARY}/{}",
                digest.get(..32).unwrap_or_default()
            )
            .into(),
        ),
        (
            "creationInfo",
            object([
                ("created", created.into()),
                (
                    "creators",
                    vec![
                        "Organization: PowerSharp contributors".into(),
                        format!("Tool: powersharp-xtask-{}", env!("CARGO_PKG_VERSION")).into(),
                    ]
                    .into(),
                ),
            ]),
        ),
        ("documentDescribes", vec![identifier(library).into()].into()),
        (
            "packages",
            packages
                .into_iter()
                .map(|(_, package)| package)
                .collect::<Vec<_>>()
                .into(),
        ),
        (
            "relationships",
            relations
                .into_iter()
                .map(|(from, kind, to)| {
                    object([
                        ("spdxElementId", from.into()),
                        ("relationshipType", kind.into()),
                        ("relatedSpdxElement", to.into()),
                    ])
                })
                .collect::<Vec<_>>()
                .into(),
        ),
    ]))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::deps::{self, fixture::metadata};
    use crate::json;
    use crate::source;
    use crate::test::BLESS_VARIABLE;
    use crate::tool;

    /// The document of the fixture graph. `NativeSbomTests` of PowerSharp.Eng.Tests validates it against the schema of SPDX 2.2.
    const EXPECTED: &str = "xtask/tests/fixtures/sbom.spdx.json";

    fn lock(names: &[&str]) -> String {
        names
            .iter()
            .map(|name| {
                format!(
                    "\n[[package]]\nname = \"{name}\"\nversion = \"1.2.3\"\nsource = \"registry\"\nchecksum = \"{}\"\n",
                    sha256::hex(name.as_bytes())
                )
            })
            .collect()
    }

    #[test]
    fn the_document_of_a_graph_is_the_one_that_is_checked_against_the_schema() {
        let graph = deps::parse(&metadata(&[
            ("some_crate", "null"),
            ("a-builder", "\"build\""),
            ("only-tests", "\"dev\""),
        ]))
        .unwrap();
        let text = json::write(
            &document(
                &graph,
                &lock(&["some_crate", "a-builder", "only-tests"]),
                "2026-01-02T03:04:05Z",
            )
            .unwrap(),
        );
        let path = tool::native_root().join(EXPECTED);
        if std::env::var_os(BLESS_VARIABLE).is_some() {
            std::fs::create_dir_all(path.parent().unwrap()).unwrap();
            std::fs::write(&path, &text).unwrap();
        }

        assert_eq!(text, source::read(&path).unwrap());
        assert!(!text.contains("only-tests"));
        assert!(text.contains("https://crates.io/api/v1/crates/some_crate/1.2.3/download"));
        assert!(text.contains("SPDXRef-Package-some-crate-1.2.3"));
    }

    #[test]
    fn a_crate_without_a_checksum_is_an_error() {
        let graph = deps::parse(&metadata(&[("a", "null")])).unwrap();
        assert!(
            document(&graph, &lock(&["b"]), "")
                .unwrap_err()
                .contains("a 1.2.3")
        );
        assert!(document(&Graph::new(), "", "").is_err());
    }

    #[test]
    fn the_checksums_of_the_lock_file_are_found() {
        let text = source::read(&tool::native_root().join("Cargo.lock")).unwrap();
        let checksums = checksums(&text);
        assert_eq!(checksums.len(), text.matches("\nchecksum = ").count());
        assert!(checksums.values().all(|checksum| checksum.len() == 64));
    }
}
