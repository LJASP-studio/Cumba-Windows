# Samples a process's private working set and CPU once per second (run as SYSTEM in the VM).
# CPU is the share of the whole machine (all cores = 100 %).
param(
  [string] $Process = 'Cumba',
  [int] $Seconds = 60,
  [string] $Out = 'C:\cumba\results\measure.csv'
)
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
$cores = (Get-CimInstance Win32_ComputerSystem).NumberOfLogicalProcessors
$counters = "\Process($Process)\Working Set - Private", "\Process($Process)\% Processor Time"
"time,private_ws_mb,cpu_percent" | Set-Content $Out
$cpuStart = (Get-Process $Process).TotalProcessorTime
$sw = [Diagnostics.Stopwatch]::StartNew()
$samples = Get-Counter -Counter $counters -SampleInterval 1 -MaxSamples $Seconds
foreach ($s in $samples) {
  $ws = ($s.CounterSamples | Where-Object Path -like '*working set - private').CookedValue / 1MB
  $cpu = ($s.CounterSamples | Where-Object Path -like '*% processor time').CookedValue / $cores
  '{0},{1:F1},{2:F2}' -f $s.Timestamp.ToString('HH:mm:ss'), $ws, $cpu | Add-Content $Out
}
$proc = Get-Process $Process
$cpuUsed = ($proc.TotalProcessorTime - $cpuStart).TotalSeconds
'private_bytes={0:F1}MB working_set={1:F1}MB threads={2} handles={3}' -f ($proc.PrivateMemorySize64 / 1MB), ($proc.WorkingSet64 / 1MB), $proc.Threads.Count, $proc.HandleCount
$rows = Import-Csv $Out
$ws = $rows | ForEach-Object { [double]$_.private_ws_mb }
'samples={0} ws_min={1:F1}MB ws_max={2:F1}MB ws_last={3:F1}MB cpu_avg={4:F3}% cpu_seconds={5:F3} over {6:F0}s cores={7}' -f `
  $rows.Count, ($ws | Measure-Object -Minimum).Minimum, ($ws | Measure-Object -Maximum).Maximum, $ws[-1], `
  (100 * $cpuUsed / $sw.Elapsed.TotalSeconds / $cores), $cpuUsed, $sw.Elapsed.TotalSeconds, $cores
