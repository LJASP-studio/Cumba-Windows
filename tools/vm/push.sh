#!/bin/zsh
# Copy the sources into the VM (C:\cumba\src) without bin/, obj/ and local files.
set -e
source "${0:A:h}/vm.sh"
cd "$REPO"
tmp=$(mktemp -d)
if [[ -n "${PUSH_TRACKED:-}" ]]; then
  # Only files git knows (committed or added), e.g. while other work in the folder is unfinished.
  git ls-files -- Directory.Build.props src tests tools | zip -q "$tmp/src.zip" -@
else
  zip -qr "$tmp/src.zip" Directory.Build.props src tests tools -x '*/bin/*' '*/obj/*' '*.DS_Store'
fi
vmps "New-Item -ItemType Directory -Force $GUEST | Out-Null"
utmctl file push "$VM" "$GUEST\\src.zip" < "$tmp/src.zip"
rm -rf "$tmp"
vmps "Remove-Item $GUEST\\src -Recurse -Force -ErrorAction SilentlyContinue; Expand-Archive $GUEST\\src.zip $GUEST\\src -Force; 'files=' + (Get-ChildItem $GUEST\\src -Recurse -File).Count"
