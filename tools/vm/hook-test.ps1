# Sends a sample hook event through Cumba.exe --hook, as Claude Code or Codex would, and
# writes what the hook printed and its exit code to C:\cumba\hook.txt. Runs in the user's session.
#   hook-test.ps1 <claude|codex> <sample name in tools\vm\hooks>
param([string] $Agent = 'claude', [string] $Sample = 'stop')
$exe = 'C:\cumba\out\app\Cumba.exe'
$json = Get-Content -Raw -Encoding UTF8 "C:\cumba\src\tools\vm\hooks\$Sample.json"
$info = New-Object System.Diagnostics.ProcessStartInfo $exe
$info.Arguments = "--hook $Agent"
$info.RedirectStandardInput = $true
$info.RedirectStandardOutput = $true
$info.UseShellExecute = $false
$watch = [System.Diagnostics.Stopwatch]::StartNew()
$p = [System.Diagnostics.Process]::Start($info)
$bytes = [System.Text.UTF8Encoding]::new($false).GetBytes($json)
$p.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
$p.StandardInput.Close()
$out = $p.StandardOutput.ReadToEnd()
$p.WaitForExit()
"exit=$($p.ExitCode) ms=$($watch.ElapsedMilliseconds) out=$out" | Set-Content -Encoding UTF8 C:\cumba\hook.txt
