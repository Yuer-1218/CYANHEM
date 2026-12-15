#Requires -Version 7.4
param([switch]$LiveSmoke)
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'build.ps1') -Test
$testExe=Join-Path $PSScriptRoot 'tests\Workflow.Tests.exe'
if($LiveSmoke) { & $testExe --live-smoke } else { & $testExe }
$code=$LASTEXITCODE
if($code -ne 0) { throw "Tests failed with exit code $code." }
