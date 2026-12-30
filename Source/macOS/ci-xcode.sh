#!/bin/bash
# Xcode 16.4's Swift 6.1 frontend crashes during IRGen of the SwiftUI
# module. Select a stable Xcode 26 in this job only, leaving xcode-select alone.
set -euo pipefail
developer=$(python3 - <<'PY'
from pathlib import Path
import re
choices = {}
for app in Path("/Applications").glob("Xcode_26*.app"):
    match = re.fullmatch(r"Xcode_(26(?:\.\d+)*)\.app", app.name)
    if match:
        choices[tuple(map(int, match[1].split(".")))] = app / "Contents" / "Developer"
if not choices:
    raise SystemExit("Install Xcode 26 to build the SwiftUI editions")
print(choices[max(choices)])
PY
)
export DEVELOPER_DIR="$developer"
xcodebuild -version
xcrun swiftc --version
echo "DEVELOPER_DIR=$developer" >> "$GITHUB_ENV"
