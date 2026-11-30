#!/bin/zsh
# Restore from the local NuGet cache only, build the app (ARM64) and run the Core tests in the VM.
# tools/vm/build.sh [--no-tests] [--no-app]
set -e
source "${0:A:h}/vm.sh"
tests=1; app=1
for a in "$@"; do [[ "$a" == --no-tests ]] && tests=0; [[ "$a" == --no-app ]] && app=0; done
vmps "\$env:NUGET_PACKAGES='$NUGET'; \$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'; \$env:DOTNET_NOLOGO='1'; \$env:TESTINGPLATFORM_TELEMETRY_OPTOUT='1'
\$dotnet = 'C:\\Program Files\\dotnet\\dotnet.exe'
\$sw = [Diagnostics.Stopwatch]::StartNew()
if ($tests -eq 1) {
  & \$dotnet build $GUEST\\src\\tests\\Cumba.Core.Tests\\Cumba.Core.Tests.csproj -c Release --source '$NUGET' --source '$FEED' -o $GUEST\\out\\tests -v:q -nologo 2>&1 | Select-Object -Last 30
  \"tests build exit=\$LASTEXITCODE s=\$([int]\$sw.Elapsed.TotalSeconds)\"
  if (\$LASTEXITCODE -eq 0) { & \$dotnet $GUEST\\out\\tests\\Cumba.Core.Tests.dll 2>&1 | Select-Object -Last 40; \"tests exit=\$LASTEXITCODE\" }
}
if ($app -eq 1) {
  Stop-Process -Name Cumba -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 400
  \$sw.Restart()
  & \$dotnet build $GUEST\\src\\src\\Cumba\\Cumba.csproj -c Release -p:Platform=ARM64 -r win-arm64 --source '$NUGET' --source '$FEED' -o $GUEST\\out\\app -v:q -nologo 2>&1 | Select-Object -Last 40
  \"app build exit=\$LASTEXITCODE s=\$([int]\$sw.Elapsed.TotalSeconds)\"
}"
