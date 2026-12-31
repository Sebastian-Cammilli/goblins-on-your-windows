# Builds the standalone game, tests that exact file, and zips it into .\release
# -CI: for build servers. Skips the live test, which needs a real desktop, and runs the rest one at a time.
param([switch]$CI)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$version = ([xml](Get-Content GoblinsOnYourWindows.csproj)).Project.PropertyGroup.Version
if (Get-Process GoblinsOnYourWindows -ErrorAction SilentlyContinue) { throw 'Close the game first.' }

dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist
if ($LASTEXITCODE) { throw 'Build failed.' }

# Test a copy, so test results don't end up in the package
$test = Join-Path ([IO.Path]::GetTempPath()) "GoblinsOnYourWindows-test-$PID"
New-Item -ItemType Directory $test | Out-Null
try {
    Copy-Item dist\GoblinsOnYourWindows.exe $test
    $tests = '--selftest rules', '--selftest idle', '--selftest buying', '--selftest dual'
    if (-not $CI) { $tests += '--livetest' }
    $runs = $tests | ForEach-Object {
        $p = Start-Process "$test\GoblinsOnYourWindows.exe" $_ -PassThru; $null = $p.Handle   # keeps the exit code readable
        if ($CI) { $null = $p.WaitForExit(70000) }
        [pscustomobject]@{ Name = $_; Process = $p }
    }
    $failed = foreach ($r in $runs) {
        if (-not $r.Process.WaitForExit(70000)) { $r.Process.Kill(); $r.Process.WaitForExit(); "$($r.Name) (timed out)" }
        elseif ($r.Process.ExitCode -ne 0) { $r.Name }
    }
    if ($failed) { Get-Content "$test\*.txt" | Select-String FAIL; throw "Tests failed: $($failed -join ', ')" }
    Write-Host "Passed: $((Get-Content "$test\*.txt" | Select-String '^PASS').Count) checks"
} finally { Remove-Item $test -Recurse -Force }

New-Item -ItemType Directory release -Force | Out-Null
$zip = "release\GoblinsOnYourWindows-$version-win-x64.zip"
Compress-Archive dist\GoblinsOnYourWindows.exe, README.md, CHANGELOG.md, LICENSE.txt $zip -Force
$hash = (Get-FileHash $zip).Hash.ToLower()
"$hash  $(Split-Path $zip -Leaf)" | Set-Content "$zip.sha256" -Encoding ascii
Write-Host "Ready: $zip ($([math]::Round((Get-Item $zip).Length / 1MB)) MB)"
