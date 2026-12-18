#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT_DIR="${ROOT_DIR}/dist"
ZIP_PATH="${OUT_DIR}/UserManagement-Submission.zip"

mkdir -p "${OUT_DIR}"
rm -f "${ZIP_PATH}"

cd "${ROOT_DIR}"

zip -r "${ZIP_PATH}" \
  .gitignore \
  .github \
  README.md \
  backend \
  frontend \
  devops \
  readme \
  -x "*/bin/*" \
  -x "*/obj/*" \
  -x "*/App_Data/*" \
  -x "*.db" \
  -x "*.db-*" \
  -x "frontend/node_modules/*" \
  -x "frontend/dist/*" \
  -x "frontend/.angular/*" \
  -x "*.DS_Store" \
  -x "*/.nuget/*" \
  -x "*/.idea/*" \
  -x "*.user" \
  -x "readme/IMPLEMENTATION_PLAN.md"

echo "Created clean submission archive: ${ZIP_PATH}"
