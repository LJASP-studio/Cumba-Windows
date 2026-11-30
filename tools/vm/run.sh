#!/bin/zsh
# Restart Cumba in the user's session, launched by the shell (Win+R) so it has the foreground
# rights it needs to join the always-on-top band. tools/vm/run.sh [arguments, e.g. --lang tr]
# Always --silent: no sound plays from the VM.
source "${0:A:h}/vm.sh"
vmps 'Stop-Process -Name Cumba -Force -ErrorAction SilentlyContinue
Get-ScheduledTask -TaskName "cumba-*" -ErrorAction SilentlyContinue | Unregister-ScheduledTask -Confirm:$false' >/dev/null
vmuser "$PROBETOOL" "rundialog $GUEST\\out\\app\\Cumba.exe --silent $*" --wait
