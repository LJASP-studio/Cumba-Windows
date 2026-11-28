#!/bin/zsh
# Save a screenshot of the VM's display to shots/<name>.png: tools/vm/shot.sh <name>
source "${0:A:h}/vm.sh"
vmshot "$1"
