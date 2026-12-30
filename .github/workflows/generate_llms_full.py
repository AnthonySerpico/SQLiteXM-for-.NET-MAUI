from pathlib import Path
import re
from urllib.parse import quote


# This script lives in .github/workflows, two directories below the repo root.
ROOT = Path(__file__).resolve().parents[2]
DOCS = ROOT / "Docs"
OUTPUT = ROOT / "llms-full.txt"

REPO_URL = "https://github.com/AnthonySerpico/SQLiteXM-for-.NET-MAUI"
RAW_URL = (
    "https://raw.githubusercontent.com/"
    "AnthonySerpico/SQLiteXM-for-.NET-MAUI/master/"
)
NUGET_URL = "https://www.nuget.org/packages/SQLiteXM/"

# The root README comes first, followed by these guides in reading order.
DOCUMENT_ORDER = [
    "README.md",
    "getting-started.md",
    "basic-initialization.md",
    "defining-entities.md",
    "supported-data-types.md",
    "working-with-data.md",
    "linq-queries.md",
    "loading-related-data.md",
    "concurrency.md",
    "advanced-transaction-processing.md",
    "error-handling.md",
    "database-configuration-options.md",
    "sql-statement-file.md",
    "schema-evolution.md",
    "multiple-databases.md",
    "inotifypropertychanged.md",
    "application-lifecycle.md",
    "advanced-initialization-patterns.md",
    "api-reference.md",
    "querygallery-demo.md",
    "debugging.md",
    "versioning.md",
    "advanced-initialization-patterns-test-coverage.md",
]


def get_documents():
    ordered = [ROOT / "README.md"]
    ordered.extend(DOCS / name for name in DOCUMENT_ORDER)

    # Fail rather than silently omit an expected guide.
    missing = [path for path in ordered if not path.is_file()]
    if missing:
        names = ", ".join(path.relative_to(ROOT).as_posix() for path in missing)
        raise FileNotFoundError(
            f"Expected documentation files not found: {names}. "
            "Update DOCUMENT_ORDER if a guide was renamed or removed."
        )

    # Include future Markdown files, including those in subdirectories.
    seen = set(ordered)
    additional = sorted(
        (path for path in DOCS.rglob("*.md") if path.is_file()),
        key=lambda path: path.relative_to(ROOT).as_posix(),
    )

    ordered.extend(path for path in additional if path not in seen)
    return ordered


def get_title(content, path):
    """Use the first level-one Markdown heading, if present."""
    match = re.search(r"^#\s+(.+?)\s*$", content, flags=re.MULTILINE)
    return match.group(1) if match else path.stem


def main():
    documents = []

    for path in get_documents():
        relative_path = path.relative_to(ROOT).as_posix()
        content = path.read_text(encoding="utf-8-sig")
        title = get_title(content, path)
        source_url = RAW_URL + quote(relative_path, safe="/")
        documents.append((relative_path, title, source_url, content))

    parts = [
        "# SQLiteXM for .NET MAUI — Complete Documentation",
        "",
        "> Consolidated project README and technical documentation for SQLiteXM, "
        "an entity-first SQLite ORM for .NET MAUI.",
        "",
        f"Repository: {REPO_URL}",
        f"NuGet: {NUGET_URL}",
        "",
        f"This file contains {len(documents)} source documents. Original headings "
        "and examples are retained. Document boundaries and source URLs identify "
        "each original file. Consult the linked repository for source code, tests, "
        "samples, and updates.",
        "",
        "## Contents",
    ]

    for number, (relative_path, title, source_url, _) in enumerate(documents, 1):
        parts.append(
            f"{number}. [{title}]({source_url}) — `{relative_path}`"
        )

    for number, (relative_path, _, source_url, content) in enumerate(documents, 1):
        parts.extend([
            "",
            "---",
            "",
            f"<!-- BEGIN DOCUMENT {number:02d}: {relative_path} -->",
            f"Source: {source_url}",
            "",
            content.rstrip("\n"),
            "",
            f"<!-- END DOCUMENT {number:02d}: {relative_path} -->",
        ])

    parts.append("")

    # No generation timestamp: unchanged inputs produce unchanged output.
    with OUTPUT.open("w", encoding="utf-8", newline="\n") as output:
        output.write("\n".join(parts))

    print(f"Generated {OUTPUT.name} from {len(documents)} source documents.")


if __name__ == "__main__":
    main()
