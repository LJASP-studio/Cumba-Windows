#!/bin/zsh
# Print Cumba's log from the VM: tools/vm/log.sh [lines]
source "${0:A:h}/vm.sh"
vmps "Get-Content C:\\Users\\*\\AppData\\Local\\Cumba\\Logs\\cumba.log -Tail ${1:-60} -ErrorAction SilentlyContinue"
