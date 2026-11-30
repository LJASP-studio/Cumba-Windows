# The silent test player's Edge (its own profile in C:\cumba\edge-test): count or stop it.
# test-player.ps1 count | stop
param([string] $Action = 'count')
$mine = Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'msedge.exe' -and $_.CommandLine -like '*edge-test*' }
if ($Action -eq 'stop') {
  $mine | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
  Start-Sleep 2
  $mine = Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'msedge.exe' -and $_.CommandLine -like '*edge-test*' }
}
"test player processes: $(@($mine).Count)"
