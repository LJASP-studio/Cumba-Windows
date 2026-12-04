#!/bin/zsh
# Build a trial package for an x64 PC: one folder, no installer, .NET and the Windows App SDK
# inside, nothing to install on the target. Published in the VM from the local NuGet cache,
# zipped there with tools/package/OKU.txt and copied to paket/ and dist/ on this Mac. The zip
# stays local; paket/ is where it is picked up to send to a test PC.
# tools/vm/package-x64.sh  ->  paket/ and dist/Cumba-<version>-win-x64.zip
set -e
source "${0:A:h}/vm.sh"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$REPO/Directory.Build.props")
name="Cumba-$version-win-x64"
pkg="$GUEST\\pkg"

"$REPO/tools/vm/push.sh" >/dev/null

out=$(vmps "\$env:NUGET_PACKAGES='$NUGET'; \$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'; \$env:DOTNET_NOLOGO='1'
Remove-Item $pkg -Recurse -Force -ErrorAction SilentlyContinue
& 'C:\\Program Files\\dotnet\\dotnet.exe' publish $GUEST\\src\\src\\Cumba\\Cumba.csproj -c Release -p:Platform=x64 -r win-x64 --self-contained true --source '$NUGET' --source '$FEED' -o $pkg\\Cumba -v:q -nologo 2>&1 | Select-Object -Last 30
\"publish exit=\$LASTEXITCODE\"")
print -r -- "$out"
[[ "$out" == *"publish exit=0"* ]] || { echo "publish failed" >&2; exit 1; }

# The read-me with Windows line endings and a BOM, so every Notepad shows it right.
{ printf '\xEF\xBB\xBF'; perl -pe 's/\n/\r\n/' "$REPO/tools/package/OKU.txt"; } |
  utmctl file push "$VM" "$pkg\\Cumba\\OKU.txt"

# Windows's own tar writes a standard zip that Explorer opens.
vmps "Remove-Item $pkg\\$name.zip -ErrorAction SilentlyContinue
tar.exe -a -c -f $pkg\\$name.zip -C $pkg Cumba
'files=' + (Get-ChildItem $pkg\\Cumba -Recurse -File).Count + ' folder=' + [int]((Get-ChildItem $pkg\\Cumba -Recurse -File | Measure-Object Length -Sum).Sum / 1MB) + 'MB zip=' + [int]((Get-Item $pkg\\$name.zip).Length / 1MB) + 'MB'"

mkdir -p "$REPO/paket" "$REPO/dist"
utmctl file pull "$VM" "$pkg\\$name.zip" > "$REPO/paket/$name.zip"
unzip -tq "$REPO/paket/$name.zip"
cp "$REPO/paket/$name.zip" "$REPO/dist/$name.zip"
ls -l "$REPO/paket/$name.zip"
