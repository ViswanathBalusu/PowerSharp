//! `native/UNSAFE.md`: every `unsafe` of the shipped code with the reason why it is sound (spec 26 FR-NAT-004, T26.14.06).
//!
//! `cargo xtask test` writes the file anew and fails when that changes it, or when a block has no `SAFETY:` comment, so a
//! pull request shows each new block. Clippy checks the comments too; this list is for the reader. Tests are left out.

use std::fmt::Write as _;
use std::path::Path;

use crate::source;

/// The file, in `native/`.
pub const FILE: &str = "UNSAFE.md";

const HEADING: &str = "\
# Unsafe code of the native core

`cargo xtask test` writes this file (xtask/src/unsafe_report.rs) and fails when the committed one is out of date. It lists every
`unsafe` block and function in the `src` folders of the crates, with the comment that says why it is sound. The reason of a
function is its `# Safety` section: what the caller has to guarantee. Review a new line here as closely as the code it names.
";

/// What an `unsafe` introduces.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Kind {
    /// `unsafe { ... }`.
    Block,
    /// `unsafe fn`, whose caller has a duty.
    Function,
    /// `unsafe impl`, `unsafe trait` or an `unsafe extern` block.
    Item,
}

/// One `unsafe` of a source.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Use {
    /// What it introduces.
    pub kind: Kind,
    /// The 1-based line.
    pub line: usize,
    /// Why it is sound; `None` when nothing says so.
    pub reason: Option<String>,
}

/// Every `unsafe` of a source. Attributes such as `#[unsafe(no_mangle)]` and the types of function pointers are none.
#[must_use]
pub fn uses(text: &str) -> Vec<Use> {
    let code = source::code_only(text);
    let lines: Vec<&str> = text.lines().collect();
    let code_lines: Vec<&str> = code.lines().collect();
    let mut found = Vec::new();
    for (at, word) in code.match_indices("unsafe") {
        let is_word = |letter: char| letter.is_ascii_alphanumeric() || letter == '_';
        let (before, after) = code.split_at(at);
        let after = after.strip_prefix(word).unwrap_or_default();
        if before.ends_with(is_word) || after.starts_with(is_word) {
            continue;
        }
        let Some(kind) = kind(after) else { continue };
        let index = before.matches('\n').count();
        let reason = match kind {
            Kind::Function => {
                section(&lines, index).or_else(|| comment(&lines, &code_lines, index))
            }
            Kind::Block | Kind::Item => comment(&lines, &code_lines, index),
        };
        found.push(Use {
            kind,
            line: index + 1,
            reason,
        });
    }
    found
}

/// What comes after the word `unsafe`; `None` for an attribute and for the type of a function pointer.
fn kind(after: &str) -> Option<Kind> {
    let mut rest = after.trim_start();
    if rest.starts_with('{') {
        return Some(Kind::Block);
    }
    // The name of the ABI is a string, which is blank here.
    if let Some(after) = rest.strip_prefix("extern") {
        rest = after.trim_start();
        if rest.starts_with('{') {
            return Some(Kind::Item);
        }
    }
    if let Some(name) = rest.strip_prefix("fn") {
        let is_named = name.starts_with(char::is_whitespace);
        return is_named.then_some(Kind::Function);
    }
    (rest.starts_with("impl") || rest.starts_with("trait")).then_some(Kind::Item)
}

/// The text of a comment line without its slashes.
fn comment_text(line: &str) -> Option<&str> {
    let text = line.trim_start().strip_prefix("//")?;
    Some(text.trim_start_matches(['/', '!']).trim())
}

/// The `SAFETY:` comment above the statement with the line `index`.
fn comment(lines: &[&str], code: &[&str], index: usize) -> Option<String> {
    // The lines of the statement before this one, from the last to the first.
    let mut above = lines.iter().zip(code).take(index).rev().peekable();
    while let Some((line, code)) = above.peek() {
        if comment_text(line).is_some() {
            break;
        }
        let code = code.trim();
        let ends_a_statement = code.ends_with([';', '{', '}']) && !code.starts_with("#[");
        if code.is_empty() || ends_a_statement {
            return None;
        }
        above.next();
    }
    let mut text: Vec<&str> = above.map_while(|(line, _)| comment_text(line)).collect();
    text.reverse();
    let text = text.join(" ");
    let (_, reason) = text.split_once("SAFETY:")?;
    Some(reason.trim().to_owned())
}

/// The `# Safety` section of the documentation above the line `index`.
fn section(lines: &[&str], index: usize) -> Option<String> {
    let is_above = |line: &&&str| {
        let line = line.trim_start();
        line.starts_with("///") || line.starts_with("#[")
    };
    let mut text: Vec<&str> = lines
        .iter()
        .take(index)
        .rev()
        .take_while(is_above)
        .filter_map(|line| comment_text(line))
        .collect();
    text.reverse();
    let reason: Vec<&str> = text
        .into_iter()
        .skip_while(|line| *line != "# Safety")
        .skip(1)
        .take_while(|line| !line.starts_with("# "))
        .filter(|line| !line.is_empty())
        .collect();
    (!reason.is_empty()).then(|| reason.join(" "))
}

/// The text of the file for the sources of `root`, and one message per `unsafe` without a reason.
///
/// # Errors
///
/// Returns a message when a file cannot be read.
pub fn report(root: &Path) -> Result<(String, Vec<String>), String> {
    let mut table = String::new();
    let mut problems = Vec::new();
    let (mut blocks, mut others) = (0, 0);
    let mut last = String::new();
    for path in source::core_sources(root)? {
        let shown = source::shown(&path, root);
        let package = shown.split('/').nth(1).unwrap_or_default();
        for found in uses(&source::read(&path)?) {
            if package != last {
                let _ = write!(
                    table,
                    "\n## {package}\n\n| Where | What | Why it is sound |\n|---|---|---|\n"
                );
                package.clone_into(&mut last);
            }
            let what = match found.kind {
                Kind::Block => "block",
                Kind::Function => "function",
                Kind::Item => "item",
            };
            *(if found.kind == Kind::Block {
                &mut blocks
            } else {
                &mut others
            }) += 1;
            let line = found.line;
            let reason = found.reason.unwrap_or_else(|| {
                problems.push(format!(
                    "{shown}:{line}: this `unsafe` {what} does not say why it is sound (FR-NAT-004)"
                ));
                String::new()
            });
            let reason = reason.replace('|', "\\|");
            let _ = writeln!(
                table,
                "| [{shown}]({shown}#L{line}):{line} | {what} | {reason} |"
            );
        }
    }
    let count = format!("\n{blocks} blocks, {others} functions and other items.\n");
    Ok((format!("{HEADING}{count}{table}"), problems))
}

/// Writes the file. Returns what is wrong: an `unsafe` without a reason, and a committed file that was out of date.
///
/// # Errors
///
/// Returns a message when a file cannot be read or written.
pub fn update(root: &Path) -> Result<Vec<String>, String> {
    let (text, mut problems) = report(root)?;
    let path = root.join(FILE);
    // A checkout may have the line ends of Windows.
    let committed = std::fs::read_to_string(&path).unwrap_or_default();
    if committed.replace("\r\n", "\n") != text {
        std::fs::write(&path, text)
            .map_err(|error| format!("cannot write {}: {error}", path.display()))?;
        problems.push(format!(
            "{FILE} was out of date and is written anew; review and commit it (FR-NAT-004)"
        ));
    }
    Ok(problems)
}

#[cfg(test)]
mod tests {
    use super::*;

    fn only(text: &str) -> Use {
        let found = uses(text);
        assert_eq!(found.len(), 1, "{found:?}");
        found[0].clone()
    }

    #[test]
    fn a_block_has_the_comment_above_its_statement() {
        let found = only(
            "fn f() {\n    // SAFETY: the pointer is valid\n    // for one read.\n    let x =\n        unsafe { p.read() };\n}\n",
        );
        assert_eq!(found.kind, Kind::Block);
        assert_eq!(found.line, 5);
        assert_eq!(
            found.reason.as_deref(),
            Some("the pointer is valid for one read.")
        );
    }

    #[test]
    fn a_block_without_a_comment_has_no_reason() {
        for text in [
            "fn f() {\n    unsafe { g() }\n}\n",
            "fn f() {\n    // Reads.\n    unsafe { g() }\n}\n",
            "// SAFETY: of another statement.\nlet a = 1;\nlet b = unsafe { g() };\n",
            "// SAFETY: far away.\n\nunsafe { g() }\n",
        ] {
            assert_eq!(only(text).reason, None, "{text}");
        }
    }

    #[test]
    fn strings_comments_attributes_and_pointer_types_are_none() {
        let text = "\
let a = \"unsafe { }\";
// unsafe { }
#[unsafe(no_mangle)]
type F = unsafe extern \"C\" fn(i32);
#![deny(unsafe_op_in_unsafe_fn)]
let not_unsafe = 1;
";
        assert!(uses(text).is_empty(), "{:?}", uses(text));
    }

    #[test]
    fn a_function_has_its_section() {
        let found = only(
            "/// Reads.\n///\n/// # Safety\n///\n/// `p` is valid.\n/// Always.\n#[must_use]\npub unsafe extern \"C\" fn f(p: *const u8) {}\n",
        );
        assert_eq!(found.kind, Kind::Function);
        assert_eq!(found.reason.as_deref(), Some("`p` is valid. Always."));
        assert_eq!(only("/// Reads.\nunsafe fn f() {}\n").reason, None);
    }

    #[test]
    fn an_implementation_has_its_comment() {
        let found = only("// SAFETY: nothing is shared.\nunsafe impl Send for A {}\n");
        assert_eq!(found.kind, Kind::Item);
        assert_eq!(found.reason.as_deref(), Some("nothing is shared."));
    }

    #[test]
    fn a_stale_file_is_written_and_reported_once() {
        let root = std::env::temp_dir().join(format!("ps-xtask-unsafe-{}", std::process::id()));
        let sources = root.join("crates/a/src");
        std::fs::create_dir_all(&sources).unwrap();
        std::fs::write(
            sources.join("lib.rs"),
            "// SAFETY: a | b.\nlet x = unsafe { g() };\nlet y = unsafe { g() };\n",
        )
        .unwrap();

        let first = update(&root).unwrap();
        let second = update(&root).unwrap();
        let text = std::fs::read_to_string(root.join(FILE)).unwrap();
        std::fs::remove_dir_all(&root).unwrap();

        assert_eq!(first.len(), 2, "{first:?}");
        assert!(first[0].starts_with("crates/a/src/lib.rs:3:"));
        assert!(first[1].contains("out of date"));
        assert_eq!(second, first[..1]);
        assert!(text.contains("2 blocks, 0 functions"));
        assert!(text.contains("| block | a \\| b. |"));
    }

    #[test]
    fn every_unsafe_of_the_core_has_a_reason() {
        let (_, problems) = report(&crate::tool::native_root()).unwrap();
        assert_eq!(problems, Vec::<String>::new());
    }
}
