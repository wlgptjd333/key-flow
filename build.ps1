# KeyFlow 빌드 스크립트
# Windows 에 기본으로 들어 있는 .NET Framework 4.x C# 컴파일러(csc.exe)만 사용해요. 별도 설치 필요 없음.
#   .\build.ps1          → dist\KeyFlow.exe
#   .\build.ps1 -Test    → 빌드 + 테스트 실행 (데스크톱 입력 테스트 포함)
#   .\build.ps1 -Test -CI → 화면/입력이 필요 없는 테스트만 (CI 용)
param([switch]$Test, [switch]$CI)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$fw = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path "$fw\csc.exe")) { $fw = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319" }
$csc = Join-Path $fw "csc.exe"
if (-not (Test-Path $csc)) { throw "csc.exe 를 찾을 수 없어요 (.NET Framework 4.x 필요)" }

$dist = Join-Path $root "dist"
New-Item -ItemType Directory -Force $dist | Out-Null
$refs = @("/r:System.Windows.Forms.dll", "/r:System.Drawing.dll", "/r:$fw\System.Web.Extensions.dll")
$src = Get-ChildItem -Path (Join-Path $root "src") -Recurse -Filter *.cs | ForEach-Object { $_.FullName }

& $csc /nologo /codepage:65001 /optimize+ /target:winexe /platform:anycpu "/win32icon:$root\assets\icon.ico" "/out:$dist\KeyFlow.exe" @refs @src
if ($LASTEXITCODE -ne 0) { throw "빌드 실패" }
Write-Host "빌드 완료: $dist\KeyFlow.exe"

if ($Test) {
    $core = Get-ChildItem -Path (Join-Path $root "src\Core") -Filter *.cs | ForEach-Object { $_.FullName }
    $tests = Get-ChildItem -Path (Join-Path $root "tests") -Filter *.cs | ForEach-Object { $_.FullName }
    $testOut = Join-Path $root "dist\test"
    New-Item -ItemType Directory -Force $testOut | Out-Null
    & $csc /nologo /codepage:65001 /target:exe "/out:$testOut\KeyFlow.Tests.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll "/r:$fw\System.Web.Extensions.dll" @core @tests
    if ($LASTEXITCODE -ne 0) { throw "테스트 빌드 실패" }
    Push-Location $testOut
    try {
        if ($CI) { & ".\KeyFlow.Tests.exe" --ci } else { & ".\KeyFlow.Tests.exe" }
        if ($LASTEXITCODE -ne 0) { throw "테스트 실패 ($LASTEXITCODE)" }
    } finally { Pop-Location }
}
