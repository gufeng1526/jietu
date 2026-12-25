#requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'Jietu\bin\Release\net8.0-windows10.0.19041.0'
$target = 'C:\Windows\Jietu'
$exe = Join-Path $target 'Jietu.exe'
$running = @(Get-CimInstance Win32_Process -Filter "Name = 'Jietu.exe'")
foreach ($process in $running) {
    Stop-Process -Id $process.ProcessId -Force -ErrorAction SilentlyContinue
    Wait-Process -Id $process.ProcessId -Timeout 10 -ErrorAction SilentlyContinue
}
New-Item -ItemType Directory -Force -Path $target | Out-Null
Copy-Item -Path (Join-Path $source '*') -Destination $target -Recurse -Force
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
New-Item -Path $runKey -Force | Out-Null
Set-ItemProperty -Path $runKey -Name 'Jietu' -Value ('"' + $exe + '"')
Start-Process -FilePath $exe -WorkingDirectory $target
Write-Host 'Deployment completed.'
Write-Host $exe
Write-Host 'Startup entry updated.'
