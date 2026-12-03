# Originated at BurgessServer. Preserves the watchdog script, arguments, triggers and identity.
[CmdletBinding(SupportsShouldProcess)]
param(
    [string]$TaskName = 'Windows Media Server Watchdog',
    [string]$TaskPath = '\'
)
$ErrorActionPreference = 'Stop'
$task = Get-ScheduledTask -TaskName $TaskName -TaskPath $TaskPath
$actions = @($task.Actions)
if ($actions.Count -ne 1) { throw 'Expected exactly one task action.' }
$old = $actions[0]
if ([IO.Path]::GetFileName($old.Execute) -notin @('powershell.exe', 'SilentPowerShellLauncher.exe')) {
    throw 'Expected a Windows PowerShell or existing silent-launcher action.'
}
if (!$old.WorkingDirectory -or !(Test-Path -LiteralPath $old.WorkingDirectory -PathType Container)) {
    throw 'The task needs an existing working directory.'
}
$source = Join-Path $PSScriptRoot 'SilentPowerShellLauncher.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) { throw '.NET Framework 64-bit C# compiler is missing.' }
$destination = Join-Path $old.WorkingDirectory 'SilentPowerShellLauncher.exe'
if (!$PSCmdlet.ShouldProcess($TaskPath + $TaskName, 'Build and install windowless launcher; replace only task action executable')) { return }

$backup = Join-Path $old.WorkingDirectory ('silent-launcher-backup-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
[void][IO.Directory]::CreateDirectory($backup)
Export-ScheduledTask -TaskName $TaskName -TaskPath $TaskPath | Set-Content -LiteralPath (Join-Path $backup 'task.xml') -Encoding Unicode
if (Test-Path -LiteralPath $destination) { Copy-Item -LiteralPath $destination -Destination $backup }
$build = Join-Path ([IO.Path]::GetTempPath()) ('silent-launcher-' + [guid]::NewGuid().ToString('N') + '.exe')
try {
    & $compiler /nologo /target:winexe /platform:x64 /optimize+ "/out:$build" $source
    if ($LASTEXITCODE -ne 0) { throw 'Silent launcher compilation failed.' }
    Copy-Item -LiteralPath $build -Destination $destination -Force
    $action = New-ScheduledTaskAction -Execute $destination -Argument $old.Arguments -WorkingDirectory $old.WorkingDirectory
    Set-ScheduledTask -TaskName $TaskName -TaskPath $TaskPath -Action $action | Out-Null
} finally {
    if (Test-Path -LiteralPath $build) { Remove-Item -LiteralPath $build }
}
Write-Output "Installed: $destination"
Write-Output "Previous task definition: $backup\task.xml"
