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
  .config \
  UserManagement.sln \
  README.md \
  README.de.md \
  IMPLEMENTATION_PLAN.md \
  swagger.json \
  Dockerfile \
  .dockerignore \
  docker-compose.yml \
  migrations \
  scripts \
  src \
  tests \
  client \
  -x "*/bin/*" \
  -x "*/obj/*" \
  -x "*/App_Data/*" \
  -x "*.db" \
  -x "*.db-*" \
  -x "client/node_modules/*" \
  -x "client/dist/*" \
  -x "client/.angular/*" \
  -x "*.DS_Store" \
  -x "*/.nuget/*"

echo "Created clean submission archive: ${ZIP_PATH}"
