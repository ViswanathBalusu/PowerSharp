//! Rust sources as the policy checks read them: which files there are, and their code without comments and literals.

use std::path::{Path, PathBuf};

/// The `.rs` files in the `src` folder of every core crate, sorted by path. Tests are not shipped and not listed.
///
/// # Errors
///
/// Returns a message when a folder cannot be read.
pub fn core_sources(root: &Path) -> Result<Vec<PathBuf>, String> {
    let mut files = Vec::new();
    for package in entries(&root.join("crates"))? {
        let sources = package.join("src");
        if sources.is_dir() {
            collect(&sources, &mut files)?;
        }
    }
    files.sort();
    Ok(files)
}

/// The names of the fuzz targets of `fuzz/fuzz_targets`, sorted.
///
/// # Errors
///
/// Returns a message when the folder cannot be read.
pub fn fuzz_targets(root: &Path) -> Result<Vec<String>, String> {
    let mut names: Vec<String> = entries(&root.join("fuzz").join("fuzz_targets"))?
        .iter()
        .filter(|path| path.extension().is_some_and(|extension| extension == "rs"))
        .filter_map(|path| Some(path.file_stem()?.to_string_lossy().into_owned()))
        .collect();
    names.sort();
    Ok(names)
}

/// The text of a file.
///
/// # Errors
///
/// Returns a message with the path.
pub fn read(path: &Path) -> Result<String, String> {
    std::fs::read_to_string(path)
        .map_err(|error| format!("cannot read {}: {error}", path.display()))
}

/// The path of a file from `root`, with `/`.
#[must_use]
pub fn shown(path: &Path, root: &Path) -> String {
    let path = path.strip_prefix(root).unwrap_or(path);
    let parts: Vec<_> = path.iter().map(|part| part.to_string_lossy()).collect();
    parts.join("/")
}

fn entries(folder: &Path) -> Result<Vec<PathBuf>, String> {
    let failed = |error| format!("cannot read {}: {error}", folder.display());
    std::fs::read_dir(folder)
        .map_err(failed)?
        .map(|entry| entry.map(|entry| entry.path()).map_err(failed))
        .collect()
}

fn collect(folder: &Path, files: &mut Vec<PathBuf>) -> Result<(), String> {
    for path in entries(folder)? {
        if path.is_dir() {
            collect(&path, files)?;
        } else if path.extension().is_some_and(|extension| extension == "rs") {
            files.push(path);
        }
    }
    Ok(())
}

/// The source with a space in place of each byte of a comment, a string or a character. Lines stay where they are.
#[must_use]
pub fn code_only(source: &str) -> String {
    let mut rest = source.as_bytes();
    let mut code = Vec::with_capacity(rest.len());
    let mut before = b' ';
    while let Some(&first) = rest.first() {
        let is_new_word = !(before.is_ascii_alphanumeric() || before == b'_');
        let skipped = match first {
            b'/' if rest.starts_with(b"//") => line_length(rest),
            b'/' if rest.starts_with(b"/*") => block_comment(rest),
            b'"' => quoted(rest, b'"'),
            b'\'' => character(rest),
            b'r' | b'b' | b'c' if is_new_word => raw_string(rest),
            _ => 0,
        };
        if skipped == 0 {
            code.push(first);
        }
        let (skipped, after) = rest.split_at(skipped.min(rest.len()));
        let blank = |&byte: &u8| if byte == b'\n' { b'\n' } else { b' ' };
        code.extend(skipped.iter().map(blank));
        rest = if skipped.is_empty() {
            from(after, 1)
        } else {
            after
        };
        before = first;
    }
    String::from_utf8_lossy(&code).into_owned()
}

/// What follows the first `at` bytes.
fn from(text: &[u8], at: usize) -> &[u8] {
    text.get(at..).unwrap_or_default()
}

/// The length of the line at the start without its end.
fn line_length(text: &[u8]) -> usize {
    let end = text.iter().position(|&byte| byte == b'\n');
    end.unwrap_or(text.len())
}

/// The length of the block comment at the start, with those inside it.
fn block_comment(text: &[u8]) -> usize {
    let (mut at, mut depth) = (0, 0);
    while at < text.len() {
        let rest = from(text, at);
        if rest.starts_with(b"/*") {
            depth += 1;
            at += 2;
        } else if rest.starts_with(b"*/") {
            depth -= 1;
            at += 2;
            if depth == 0 {
                return at;
            }
        } else {
            at += 1;
        }
    }
    text.len()
}

/// The length of the literal at the start, whose quote may be escaped inside.
fn quoted(text: &[u8], quote: u8) -> usize {
    let mut at = 1;
    while let Some(&byte) = text.get(at) {
        at += if byte == b'\\' { 2 } else { 1 };
        if byte == quote {
            return at;
        }
    }
    text.len()
}

/// The length of the character at the start; 0 for a lifetime.
fn character(text: &[u8]) -> usize {
    match *text {
        [_, b'\\', ..] => quoted(text, b'\''),
        [_, _, b'\'', ..] => 3,
        // A character of two to four bytes.
        [_, first, ..] if !first.is_ascii() => {
            let end = text.iter().skip(1).position(|&byte| byte == b'\'');
            end.map_or(0, |end| end + 2)
        }
        _ => 0,
    }
}

/// The length of the raw string at the start, `r"..."` or `br#"..."#`; 0 for anything else.
fn raw_string(text: &[u8]) -> usize {
    let prefix = usize::from(!text.starts_with(b"r"));
    let Some(rest) = from(text, prefix).strip_prefix(b"r") else {
        return 0;
    };
    let hashes = rest.iter().take_while(|&&byte| byte == b'#').count();
    let Some(body) = from(rest, hashes).strip_prefix(b"\"") else {
        return 0;
    };
    let mut end = vec![b'"'];
    end.resize(hashes + 1, b'#');
    let start = text.len() - body.len();
    body.windows(end.len())
        .position(|window| window == end)
        .map_or(text.len(), |at| start + at + end.len())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn comments_and_literals_become_spaces() {
        for (source, code) in [
            ("a // unsafe\nb", "a          \nb"),
            ("a /* x /* y */ z */ b", "a                   b"),
            (r#"a "un\"safe" b"#, "a            b"),
            (r##"a r#"un"safe"# b"##, "a              b"),
            (r#"a br"\" b"#, "a       b"),
            ("a '\"' b", "a     b"),
            (r"a '\'' b", "a      b"),
            ("&'a str", "&'a str"),
            ("<'a, 'b>", "<'a, 'b>"),
            ("var\"x\"", "var   "),
        ] {
            assert_eq!(code_only(source), code, "{source}");
        }
    }

    #[test]
    fn the_sources_are_those_of_the_crates() {
        let root = crate::tool::native_root();
        let files = core_sources(&root).unwrap();
        let names: Vec<_> = files.iter().map(|file| shown(file, &root)).collect();
        assert!(names.contains(&"crates/ps-simd/src/lib.rs".to_owned()));
        assert!(names.iter().all(|name| !name.contains("/tests/")));
        assert!(names.is_sorted());
    }
}
