#!/usr/bin/env python3
"""Summarises a Cobertura coverage report as a Markdown table.

The script is used by the CI pipeline to publish the coverage figures in the
job summary. It can also be run locally to check the current state of the
test suite:

    python3 scripts/coverage-summary.py \
        tests/EmployeeManagement.Tests/TestResults/coverage.cobertura.xml
"""

from __future__ import annotations

import argparse
import os
import sys
import xml.etree.ElementTree as ET
from pathlib import Path


def percentage(rate: str | None) -> float:
    """Converts a Cobertura rate (0.0 - 1.0) into a percentage."""
    try:
        return float(rate) * 100.0
    except (TypeError, ValueError):
        return 0.0


def build_summary(report: Path) -> str:
    root = ET.parse(report).getroot()

    lines = [
        "## Coverage",
        "",
        f"- **Line coverage**: {percentage(root.get('line-rate')):.2f}%",
        f"- **Branch coverage**: {percentage(root.get('branch-rate')):.2f}%",
        "",
        "| Assembly | Lines | Branches |",
        "| --- | ---: | ---: |",
    ]

    packages = root.findall("./packages/package")
    if not packages:
        lines.append("| _no assembly measured_ | 0.00% | 0.00% |")
        return "\n".join(lines) + "\n"

    for package in packages:
        name = package.get("name") or "(unknown)"
        lines.append(
            f"| {name} | {percentage(package.get('line-rate')):.2f}% "
            f"| {percentage(package.get('branch-rate')):.2f}% |"
        )

    return "\n".join(lines) + "\n"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path, help="Path of the Cobertura report.")
    parser.add_argument(
        "--output",
        type=Path,
        default=None,
        help="File the summary is written to (default: standard output).",
    )
    arguments = parser.parse_args()

    if not arguments.report.is_file():
        message = f"The coverage report '{arguments.report}' does not exist."
        print(message, file=sys.stderr)
        if arguments.output is not None:
            with arguments.output.open("a", encoding="utf-8") as output:
                output.write(f"_{message}_\n")
        return 0

    summary = build_summary(arguments.report)

    if arguments.output is None:
        print(summary, end="")
        return 0

    with arguments.output.open("a", encoding="utf-8") as output:
        output.write(summary)

    print(summary, end="")
    return 0


if __name__ == "__main__":
    sys.exit(main())
