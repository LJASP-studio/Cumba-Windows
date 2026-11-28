#!/bin/zsh
# UI Automation in the user's session: tools/vm/uia.sh <command> [target] [value] (see uia.ps1).
# Arguments with spaces work; single quotes don't.
source "${0:A:h}/vm.sh"
args=""
for a in "$@"; do args+=" \"$a\""; done
vmps "Remove-Item $GUEST\\uia.txt -ErrorAction SilentlyContinue" >/dev/null
vmuser conhost.exe "--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File $GUEST\\src\\tools\\vm\\uia.ps1$args" --wait | grep -v "result=0"
vmps "Get-Content -Encoding UTF8 $GUEST\\uia.txt -ErrorAction SilentlyContinue"
