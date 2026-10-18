param([string]$Output = 'docs/screenshots')
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    dotnet restore SerialLink.sln --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'NuGet 锁定还原失败' }
    dotnet build SerialLink.sln -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw '构建失败' }
    $targetOutput = [IO.Path]::GetFullPath($Output)
    $exe = Join-Path $PWD 'src/SerialLink.App/bin/Release/net10.0-windows/SerialLink.App.exe'
    $process = Start-Process -FilePath $exe -ArgumentList '--verify', ('"' + $targetOutput + '"') -WindowStyle Hidden -PassThru
    if (!$process.WaitForExit(60000)) { Stop-Process -Id $process.Id; throw '验证超时（60 秒）' }
    $process.Refresh()
    $result = Get-Content (Join-Path $targetOutput 'validation-results.json') -Raw | ConvertFrom-Json
    if ($process.ExitCode -ne 0 -or @($result.results | Where-Object { $_.pass -eq $false -or $_.fatal }).Count -gt 0) { throw '宿主回归失败，请查看 validation-results.json' }
    $passed = @($result.results | Where-Object { $_.pass -eq $true }).Count
    Write-Output "宿主断言通过：$passed；SUI 已知能力缺口另见报告，不计作通过。"
} finally { Pop-Location }
