#!/bin/zsh
# Shared helpers for driving the "Cumba Windows 11" UTM machine from this Mac.
# Source it: `source tools/vm/vm.sh`.
export PATH="/opt/homebrew/bin:$PATH"
VM="Cumba Windows 11"
REPO="${0:A:h:h:h}"
# In the guest: sources, build output, logs of the tools. The NuGet cache from the Faz 0 trial
# is the only package source, so a build never downloads anything.
GUEST='C:\cumba'
NUGET='C:\faz0\nuget'
# Packages added after Faz 0 (System.Management for brightness), each approved before download.
FEED='C:\cumba\feed'
# The Faz 0 harness (synthetic input inside the VM, full-screen window, theme and scale switches).
PROBETOOL='C:\faz0\out\ProbeTool\ProbeTool.exe'

# Run PowerShell in the guest as SYSTEM through the QEMU guest agent and print its output.
vmps() {
  local enc
  enc=$(printf '%s' "\$ProgressPreference='SilentlyContinue'; $1" | iconv -f UTF-8 -t UTF-16LE | base64)
  utmctl exec "$VM" --cmd powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand "$enc"
}

# Save the guest's primary display, even when the UTM window is not visible.
vmshot() {
  local out="$REPO/shots/$1.png"
  mkdir -p "${out:h}"
  local i
  for i in 1 2 3 4 5 6; do
    osascript -e "set f to POSIX file \"$out\"" \
      -e "tell application \"UTM\" to capture screen (virtual machine named \"$VM\") to f" >/dev/null 2>&1 && break
    sleep 1
  done
  # UTM's capture comes out sRGB-encoded a second time (GDI's #070512 reads as #2E264B), so
  # every color looks washed out; undo that curve so the file shows what a display shows.
  /opt/anaconda3/bin/python3 "$REPO/tools/vm/shot-fix.py" "$out" 2>/dev/null || true
  echo "$out"
}

# Run a program in the signed-in user's session (not as SYSTEM) through a scheduled task.
# vmuser <exe> [arguments] [--wait]
vmuser() {
  local exe="$1" args="${2:-}" wait="${3:-}"
  local w='$false'; [[ "$wait" == "--wait" ]] && w='$true'
  vmps "& $GUEST\\src\\tools\\vm\\user-run.ps1 -Exe '$exe' -Arguments '$args' -Wait:$w"
}

# Run a harness command in the user's session and print what it wrote.
probe() {
  vmps 'Remove-Item C:\faz0\results\probetool.txt -ErrorAction SilentlyContinue' >/dev/null
  vmuser "$PROBETOOL" "$*" --wait >/dev/null
  vmps 'Get-Content C:\faz0\results\probetool.txt -ErrorAction SilentlyContinue'
}

# Start the silent test player (tools/vm/media/silent.html) in Edge with a fresh profile.
# The speaker stays muted; the page plays only zero samples.
testplayer() {
  vmps "& $GUEST\\src\\tools\\vm\\test-player.ps1 reset; & $GUEST\\src\\tools\\vm\\audio.ps1 mute" >/dev/null
  vmuser 'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe' "--user-data-dir=C:\\cumba\\edge-test --no-first-run --no-default-browser-check --autoplay-policy=no-user-gesture-required --window-position=80,300 --window-size=760,420 file:///C:/cumba/src/tools/vm/media/silent.html${1:+?$1}" >/dev/null
}

# Send a sample hook event (tools/vm/hooks/<sample>.json) through Cumba.exe --hook in the
# user's session and print what the hook printed: hook <claude|codex> <sample>
hook() {
  vmps "Remove-Item $GUEST\\hook.txt -ErrorAction SilentlyContinue" >/dev/null
  vmuser conhost.exe "--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File $GUEST\\src\\tools\\vm\\hook-test.ps1 $1 $2" ${3:---wait} >/dev/null
  vmps "Get-Content -Encoding UTF8 $GUEST\\hook.txt -ErrorAction SilentlyContinue"
}
