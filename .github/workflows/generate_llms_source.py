"""Generate a deterministic, AI-friendly snapshot of the SQLiteXM library."""


from pathlib import Path, PurePosixPath
import codecs
import os
import re
import subprocess
import tempfile
from urllib.parse import quote


# This script lives in .github/workflows, two directories below the repo root.
ROOT = Path(__file__).resolve().parents[2]
PROJECT = ROOT / "SQLiteXM"
PROJECT_FILE = PROJECT / "SQLiteXM.csproj"
OUTPUT = ROOT / "llms-source.txt"

REPO_URL = "https://github.com/AnthonySerpico/SQLiteXM-for-.NET-MAUI"
RAW_URL = (
    "https://raw.githubusercontent.com/"
    "AnthonySerpico/SQLiteXM-for-.NET-MAUI/master/"
)
NUGET_URL = "https://www.nuget.org/packages/SQLiteXM/"

# Never include build output, even if it is accidentally tracked by Git.
EXCLUDED_DIRECTORIES = {"bin", "obj", ".vs", "TestResults"}


def get_source_files():
    """Select only tracked C# files and the SQLiteXM project file."""
    if not PROJECT.is_dir() or PROJECT.resolve() != PROJECT:
        raise FileNotFoundError("Expected a real SQLiteXM/ project directory.")
    if not PROJECT_FILE.is_file():
        raise FileNotFoundError("Expected SQLiteXM/SQLiteXM.csproj.")

    # Git supplies tracked paths only. This excludes untracked local files
    # and does not traverse other projects or execute source code.
    result = subprocess.run(
        ["git", "ls-files", "--cached", "-z", "--", "SQLiteXM/"],
        cwd=ROOT,
        check=True,
        capture_output=True,
    )
    tracked_paths = result.stdout.decode("utf-8").split("\0")

    selected = set()
    excluded = {name.casefold() for name in EXCLUDED_DIRECTORIES}

    for name in tracked_paths:
        if not name:
            continue

        relative = PurePosixPath(name)
        if relative.parts[0] != "SQLiteXM" or ".." in relative.parts:
            raise ValueError(f"Unexpected Git path: {name}")

        if any(part.casefold() in excluded for part in relative.parts[1:-1]):
            continue

        path = ROOT.joinpath(*relative.parts)
        if relative.suffix.lower() != ".cs" and path != PROJECT_FILE:
            continue

        # Reject missing files and symbolic links rather than reading a
        # target outside the selected project or silently omitting source.
        if not path.is_file() or path.resolve() != path:
            raise ValueError(f"Expected a regular project file: {name}")

        selected.add(path)

    if PROJECT_FILE not in selected:
        raise ValueError("SQLiteXM/SQLiteXM.csproj must be tracked by Git.")
    if not any(path.suffix.lower() == ".cs" for path in selected):
        raise ValueError("No tracked C# source files found in SQLiteXM/.")

    # Put the project file first, then sort the C# files by repository path.
    return [PROJECT_FILE] + sorted(
        selected - {PROJECT_FILE},
        key=lambda path: path.relative_to(ROOT).as_posix(),
    )


def make_code_block(content, language):
    """Choose a fence that cannot be closed by backticks in the source."""
    longest = max((len(match.group()) for match in re.finditer(r"`+", content)),
                  default=0)
    fence = "`" * max(3, longest + 1)
    return f"{fence}{language}\n{content.rstrip(chr(10))}\n{fence}"


def read_source_text(path):
    """Read source without modifying it; convert its text to Unicode."""
    data = path.read_bytes()
    relative = path.relative_to(ROOT).as_posix()

    try:
        # Handle explicitly marked Unicode encodings before trying UTF-8.
        if data.startswith((codecs.BOM_UTF32_LE, codecs.BOM_UTF32_BE)):
            content = data.decode("utf-32")
        elif data.startswith((codecs.BOM_UTF16_LE, codecs.BOM_UTF16_BE)):
            content = data.decode("utf-16")
        elif data.startswith(codecs.BOM_UTF8):
            content = data.decode("utf-8-sig")
        else:
            try:
                content = data.decode("utf-8")
            except UnicodeDecodeError:
                # Older Windows/Visual Studio files may use Windows-1252.
                # Decode strictly: never silently replace invalid bytes.
                content = data.decode("cp1252")
                print(f"Warning: decoded {relative} as Windows-1252 "
                      "(UTF-8 decoding failed).")
    except UnicodeDecodeError as exc:
        raise ValueError(
            f"Could not decode {relative} as supported source text: {exc}"
        ) from exc

    if "\x00" in content:
        raise ValueError(
            f"Unexpected NUL character in {relative}; check its text encoding."
        )

    # Match pathlib.read_text's newline normalization for stable output.
    return content.replace("\r\n", "\n").replace("\r", "\n")


def build_snapshot():
    documents = []

    for path in get_source_files():
        relative = path.relative_to(ROOT).as_posix()
        content = read_source_text(path)
        source_url = RAW_URL + quote(relative, safe="/")
        language = "xml" if path == PROJECT_FILE else "csharp"
        documents.append((relative, source_url, language, content))

    parts = [
        "# SQLiteXM for .NET MAUI — Library Source Code",
        "",
        "> Consolidated source code for the SQLiteXM library project, "
        "prepared for AI coding assistants and technical analysis.",
        "",
        f"Repository: {REPO_URL}",
        f"NuGet: {NUGET_URL}",
        f"Documentation: {RAW_URL}llms-full.txt",
        "",
        f"This file contains {len(documents) - 1} C# source files and the "
        "SQLiteXM project file. Original code and comments are retained. "
        "Paths are relative to the repository root. Tests, samples, "
        "other projects, untracked files, and build outputs are excluded.",
        "",
        "## Contents",
    ]

    for number, (relative, source_url, _, _) in enumerate(documents, 1):
        parts.append(f"{number}. [`{relative}`]({source_url})")

    for number, (relative, source_url, language, content) in enumerate(documents, 1):
        parts.extend([
            "",
            "---",
            "",
            f"<!-- BEGIN FILE {number:03d}: {relative} -->",
            f"## {relative}",
            f"Source: {source_url}",
            "",
            make_code_block(content, language),
            "",
            f"<!-- END FILE {number:03d}: {relative} -->",
        ])

    parts.append("")
    return "\n".join(parts).encode("utf-8"), len(documents) - 1


def write_snapshot(data):
    """Atomically replace only llms-source.txt if its contents changed."""
    if OUTPUT.is_symlink() or (OUTPUT.exists() and not OUTPUT.is_file()):
        raise ValueError("llms-source.txt must be a regular file.")

    if OUTPUT.exists() and OUTPUT.read_bytes() == data:
        return False

    # Write the complete result to a temporary file before replacing the
    # output. A generation or write failure leaves the old output intact.
    temporary_path = None
    try:
        with tempfile.NamedTemporaryFile(
            mode="wb",
            dir=ROOT,
            prefix=".llms-source-",
            suffix=".tmp",
            delete=False,
        ) as temporary:
            temporary_path = Path(temporary.name)
            temporary.write(data)

        os.replace(temporary_path, OUTPUT)
        return True
    finally:
        # Clean up only the temporary file created by this function.
        if temporary_path is not None:
            temporary_path.unlink(missing_ok=True)


def main():
    # Fully validate and read every source file before touching the output.
    data, source_count = build_snapshot()
    changed = write_snapshot(data)
    status = "Generated" if changed else "Unchanged"
    print(f"{status}: {OUTPUT.name} ({source_count} C# files and 1 project file).")


if __name__ == "__main__":
    main()
