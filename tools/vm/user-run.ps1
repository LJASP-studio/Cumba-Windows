# Runs a program in the signed-in user's interactive session from SYSTEM (guest agent).
# GUI apps must not run as SYSTEM: they would land on a desktop nobody sees.
param(
  [Parameter(Mandatory)] [string] $Exe,
  [string] $Arguments = '',
  [switch] $Wait,
  [int] $TimeoutSec = 400,
  [string] $Name = ''
)
# A fresh task per call: a still-running earlier task (the notch itself) must not look like this one.
if (-not $Name) { $Name = 'cumba-' + [IO.Path]::GetFileNameWithoutExtension($Exe) + '-' + (Get-Random) }
$user = (Get-CimInstance Win32_ComputerSystem).UserName
if (-not $user) { throw 'Nobody is signed in to Windows.' }
$action = if ($Arguments) { New-ScheduledTaskAction -Execute $Exe -Argument $Arguments } else { New-ScheduledTaskAction -Execute $Exe }
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
  -ExecutionTimeLimit (New-TimeSpan -Seconds 0) -MultipleInstances Parallel
Register-ScheduledTask -TaskName $Name -Action $action -Principal $principal -Settings $settings -Force | Out-Null
Start-ScheduledTask -TaskName $Name
if ($Wait) {
  $deadline = (Get-Date).AddSeconds($TimeoutSec)
  do {
    Start-Sleep -Milliseconds 300
    $state = (Get-ScheduledTask -TaskName $Name).State
  } while ($state -eq 'Running' -and (Get-Date) -lt $deadline)
  $info = Get-ScheduledTaskInfo -TaskName $Name
  "task=$Name state=$state result=$($info.LastTaskResult)"
  Unregister-ScheduledTask -TaskName $Name -Confirm:$false
} else {
  "task=$Name started for $user"
}
