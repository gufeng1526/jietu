#requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'
$source = 'D:\jietu\Jietu\bin\Release\net8.0-windows10.0.19041.0'
$target = 'C:\Windows\Jietu'
New-Item -ItemType Directory -Force -Path $target | Out-Null
Copy-Item -Path (Join-Path $source '*') -Destination $target -Recurse -Force
$exe = Join-Path $target 'Jietu.exe'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
New-Item -Path $runKey -Force | Out-Null
Set-ItemProperty -Path $runKey -Name 'Jietu' -Value ('"' + $exe + '"')
Start-Process -FilePath $exe -WorkingDirectory $target
Write-Host "已部署到 $exe"
Write-Host "已设置当前用户开机启动"
