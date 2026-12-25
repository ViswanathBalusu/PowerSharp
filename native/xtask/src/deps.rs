//! The crates of the locked graph against `DEPENDENCIES.md` (spec 26 FR-NAT-210..212, T26.16.01).
//!
//! `cargo deny` looks at licenses, advisories, sources and the banned crates. What it cannot know is what a review agreed to, so
//! `cargo xtask test` reads the tables of `DEPENDENCIES.md`: every crate of others needs a row with its version there, and one that gets into a
//! library needs a row in the section of the runtime crates, with the name of who approved it. A `-sys` crate links a library of the system and
//! never gets into the core.

use std::collections::{BTreeMap, BTreeSet};
use std::path::Path;

use crate::json::{self, Json};
use crate::source;
use crate::tool::{self, Failure};

/// The heading of the crates that are part of a library.
const RUNTIME_SECTION: &str = "## Runtime crates";

/// The crates of the workspace that are part of no library.
const TOOLS: [&str; 2] = ["ps-abi-tests", "xtask"];

/// One crate of the graph.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Crate {
    /// The name on crates.io.
    pub name: String,
    /// The locked version.
    pub version: String,
    /// The SPDX expression of its manifest.
    pub license: Option<String>,
    /// Where cargo takes it from; `None` for a crate of the workspace.
    pub source: Option<String>,
    /// The IDs of the crates that are linked with it.
    pub links: Vec<String>,
    /// The IDs of the crates that its build script uses.
    pub builds: Vec<String>,
}

/// The locked graph, by the ID that cargo gives each crate.
pub type Graph = BTreeMap<String, Crate>;

/// Reads the output of `cargo metadata` with the graph.
///
/// # Errors
///
/// Returns a message when the text is not JSON or a field is missing.
pub fn parse(text: &str) -> Result<Graph, String> {
    let document = json::parse(text)?;
    let field = |value: &Json, key: &str| {
        value
            .get(key)
            .and_then(Json::as_str)
            .map(str::to_owned)
            .ok_or_else(|| format!("a crate of cargo metadata has no {key}"))
    };
    let array = |value: &Json, key: &str| {
        value
            .get(key)
            .and_then(Json::as_array)
            .map(<[Json]>::to_vec)
            .ok_or_else(|| format!("cargo metadata has no {key}"))
    };
    let mut graph = Graph::new();
    for package in array(&document, "packages")? {
        graph.insert(
            field(&package, "id")?,
            Crate {
                name: field(&package, "name")?,
                version: field(&package, "version")?,
                license: field(&package, "license").ok(),
                source: field(&package, "source").ok(),
                links: Vec::new(),
                builds: Vec::new(),
            },
        );
    }
    let resolve = document
        .get("resolve")
        .ok_or("cargo metadata has no resolve")?;
    for node in array(resolve, "nodes")? {
        let Some(owner) = graph.get_mut(&field(&node, "id")?) else {
            continue;
        };
        for dependency in array(&node, "deps")? {
            let id = field(&dependency, "pkg")?;
            // `null` is a normal dependency. Those of the tests (`dev`) are in no library.
            for kind in array(&dependency, "dep_kinds")? {
                match kind.get("kind").and_then(Json::as_str) {
                    None => owner.links.push(id.clone()),
                    Some("build") => owner.builds.push(id.clone()),
                    Some(_) => {}
                }
            }
        }
    }
    Ok(graph)
}

/// Asks cargo for the graph. Cargo has every crate that a build needs, so this fetches nothing that `cargo build` would not.
///
/// # Errors
///
/// Returns a [`Failure`] when cargo fails.
pub fn read() -> Result<Graph, Failure> {
    let mut cargo = tool::cargo();
    cargo.args(["metadata", "--format-version", "1", "--locked"]);
    let text = tool::capture(&mut cargo, "cargo metadata")?;
    parse(&text).map_err(Failure::new)
}

/// The IDs of what the crates named `roots` link or run to be built, with themselves.
#[must_use]
pub fn closure(graph: &Graph, roots: &[&str]) -> BTreeSet<String> {
    let mut found = BTreeSet::new();
    let mut open: Vec<&String> = graph
        .iter()
        .filter(|(_, own)| own.source.is_none() && roots.contains(&own.name.as_str()))
        .map(|(id, _)| id)
        .collect();
    while let Some(id) = open.pop() {
        if found.insert(id.clone())
            && let Some(own) = graph.get(id)
        {
            // The output of a build script can be linked.
            open.extend(own.links.iter().chain(&own.builds));
        }
    }
    found
}

/// The rows of `DEPENDENCIES.md`: the name and version of each crate, whether it is a runtime crate, and who approved it.
fn rows(text: &str) -> Vec<(String, bool, String)> {
    let mut rows = Vec::new();
    let mut is_runtime = false;
    for line in text.lines() {
        if line.starts_with("## ") {
            is_runtime = line.trim() == RUNTIME_SECTION;
        }
        let Some(cells) = line.strip_prefix("| `") else {
            continue;
        };
        let cells: Vec<&str> = cells.split(" | ").collect();
        let (Some(first), Some(last)) = (cells.first(), cells.last()) else {
            continue;
        };
        // `name` 1.2.3 and perhaps a remark.
        let Some((name, rest)) = first.split_once("` ") else {
            continue;
        };
        let version = rest.split(' ').next().unwrap_or_default();
        rows.push((
            format!("{name} {version}"),
            is_runtime,
            last.trim_end_matches('|').trim().to_owned(),
        ));
    }
    rows
}

/// What is wrong with the graph, with `register` being the text of `DEPENDENCIES.md`.
#[must_use]
pub fn problems(graph: &Graph, register: &str) -> Vec<String> {
    let rows = rows(register);
    let core: Vec<&str> = graph
        .values()
        .filter(|own| own.source.is_none() && !TOOLS.contains(&own.name.as_str()))
        .map(|own| own.name.as_str())
        .collect();
    let runtime = closure(graph, &core);
    let mut problems = Vec::new();
    for (id, own) in graph.iter().filter(|(_, own)| own.source.is_some()) {
        let shown = format!("{} {}", own.name, own.version);
        if !rows.iter().any(|(name, _, _)| *name == shown) {
            problems.push(format!(
                "the crate {shown} has no row in DEPENDENCIES.md (FR-NAT-212)"
            ));
        }
        if !runtime.contains(id) {
            continue;
        }
        if own.name.ends_with("-sys") {
            problems.push(format!(
                "the core depends on {shown}, which links a library of the system (FR-NAT-211)"
            ));
        }
        let is_approved = rows.iter().any(|(name, is_runtime, approver)| {
            *name == shown && *is_runtime && !approver.is_empty()
        });
        if !is_approved {
            problems.push(format!(
                "the core depends on {shown}, which has no approver in the section \"{}\" of DEPENDENCIES.md (FR-NAT-212)",
                RUNTIME_SECTION.trim_start_matches("## ")
            ));
        }
    }
    problems
}

/// Compares the graph of the workspace with its register.
///
/// # Errors
///
/// Returns a [`Failure`] when cargo fails or the register cannot be read.
pub fn check(root: &Path) -> Result<Vec<String>, Failure> {
    let register = source::read(&root.join("DEPENDENCIES.md")).map_err(Failure::new)?;
    Ok(problems(&read()?, &register))
}

/// The output of `cargo metadata` for a workspace with a core crate, a tool and the crates that a test names.
#[cfg(test)]
pub mod fixture {
    /// A crate of others: its name, and how `ps-core` (`null`, `"build"`, `"dev"`) or the tool (`tool`) uses it.
    pub type Use<'a> = (&'a str, &'a str);

    /// Writes the document.
    pub fn metadata(uses: &[Use]) -> String {
        let mut packages = vec![
            r#"{"id":"core","name":"ps-core","version":"0.1.0","license":"MIT","source":null}"#.to_owned(),
            r#"{"id":"render","name":"powersharp-render","version":"0.1.0","license":"MIT","source":null}"#.to_owned(),
            r#"{"id":"tests","name":"ps-abi-tests","version":"0.1.0","license":"MIT","source":null}"#.to_owned(),
        ];
        let (mut core, mut tool) = (Vec::new(), Vec::new());
        let mut nodes = Vec::new();
        for (name, kind) in uses {
            packages.push(format!(
                r#"{{"id":"{name}","name":"{name}","version":"1.2.3","license":"MIT OR Apache-2.0","source":"registry+https://github.com/rust-lang/crates.io-index"}}"#
            ));
            nodes.push(format!(r#"{{"id":"{name}","deps":[]}}"#));
            let edge =
                |kind: &str| format!(r#"{{"pkg":"{name}","dep_kinds":[{{"kind":{kind}}}]}}"#);
            if *kind == "tool" {
                tool.push(edge("\"build\""));
            } else {
                core.push(edge(kind));
            }
        }
        nodes.push(format!(r#"{{"id":"core","deps":[{}]}}"#, core.join(",")));
        nodes.push(format!(r#"{{"id":"tests","deps":[{}]}}"#, tool.join(",")));
        nodes.push(
            r#"{"id":"render","deps":[{"pkg":"core","dep_kinds":[{"kind":null}]}]}"#.to_owned(),
        );
        format!(
            r#"{{"packages":[{}],"resolve":{{"nodes":[{}]}}}}"#,
            packages.join(","),
            nodes.join(",")
        )
    }
}

#[cfg(test)]
mod tests {
    use super::fixture::metadata;
    use super::*;

    const REGISTER: &str = "\
## Runtime crates

| Crate | Used by | Purpose | License | Approver |
|---|---|---|---|---|
| `good` 1.2.3 | `ps-core` | x | MIT | owner, decision D-1 |
| `nobody` 1.2.3 | `ps-core` | x | MIT | |

## Build-, test- and fuzz-only crates

| Crate | Used by | Purpose | License | Approver |
|---|---|---|---|---|
| `cc` 1.2.3 (pinned exact: `cc = \"=1.2.3\"`) | the C harness | x | MIT | owner |
| `zed-sys` 1.2.3 | `ps-core` | x | MIT | owner |
| `old` 1.2.2 | the C harness | x | MIT | owner |

| Tool | Purpose |
|---|---|
| `cargo-deny` | licenses |
";

    fn found(uses: &[fixture::Use]) -> Vec<String> {
        problems(&parse(&metadata(uses)).unwrap(), REGISTER)
    }

    #[test]
    fn a_crate_without_a_row_is_reported_whoever_uses_it() {
        for kind in ["tool", "null", "\"build\"", "\"dev\""] {
            let problems = found(&[("unknown", kind)]);
            assert!(
                problems[0].contains("unknown 1.2.3 has no row"),
                "{problems:?}"
            );
        }
        // The row is of another version.
        assert_eq!(found(&[("old", "tool")]).len(), 1);
    }

    #[test]
    fn an_approved_crate_of_the_build_and_one_of_the_tests_pass() {
        assert_eq!(found(&[("cc", "tool")]), Vec::<String>::new());
        assert_eq!(found(&[("cc", "\"dev\"")]), Vec::<String>::new());
        assert_eq!(found(&[("good", "null")]), Vec::<String>::new());
    }

    #[test]
    fn a_runtime_crate_needs_an_approver_in_its_own_section() {
        for (name, kind) in [("cc", "null"), ("cc", "\"build\""), ("nobody", "null")] {
            let problems = found(&[(name, kind)]);
            assert_eq!(problems.len(), 1, "{problems:?}");
            assert!(problems[0].contains("no approver"), "{problems:?}");
        }
    }

    #[test]
    fn a_crate_that_links_a_library_of_the_system_never_gets_into_the_core() {
        let problems = found(&[("zed-sys", "null")]);
        assert!(
            problems
                .iter()
                .any(|problem| problem.contains("links a library of the system")),
            "{problems:?}"
        );
        assert_eq!(found(&[("zed-sys", "tool")]), Vec::<String>::new());
    }

    #[test]
    fn the_closure_follows_what_is_linked_and_what_builds() {
        let graph = parse(&metadata(&[
            ("a", "null"),
            ("b", "\"build\""),
            ("c", "\"dev\""),
            ("d", "tool"),
        ]))
        .unwrap();
        let ids: Vec<String> = closure(&graph, &["powersharp-render"])
            .into_iter()
            .collect();
        assert_eq!(ids, ["a", "b", "core", "render"]);
    }

    #[test]
    fn output_that_is_no_graph_is_an_error() {
        assert!(parse("{").is_err());
        assert!(parse(r#"{"packages":[]}"#).is_err());
        assert!(parse(r#"{"packages":[{"id":"a"}],"resolve":{"nodes":[]}}"#).is_err());
    }

    /// Each entry of the deny list says why, and those that a renderer is most often given are in it (FR-NAT-211).
    #[test]
    fn every_banned_crate_has_a_reason() {
        let deny = source::read(&tool::native_root().join("deny.toml")).unwrap();
        let entries: Vec<&str> = deny
            .lines()
            .filter(|line| line.trim_start().starts_with("{ crate = "))
            .collect();
        assert!(entries.len() > 20);
        for entry in &entries {
            let reason = entry.split("reason = \"").nth(1).unwrap_or_default();
            assert!(reason.len() > 8, "{entry}");
        }
        for name in [
            "rayon",
            "tokio",
            "async-std",
            "reqwest",
            "memmap2",
            "freetype-sys",
        ] {
            assert!(deny.contains(&format!("{{ crate = \"{name}\"")), "{name}");
        }
    }
}
