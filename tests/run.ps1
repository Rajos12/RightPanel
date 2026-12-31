param([string[]]$Clips=@())
$ErrorActionPreference="Stop"
$compiler=Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$test=Join-Path $env:TEMP ("RightPanel-test-"+[guid]::NewGuid().ToString("N")+".exe")
try {
    & $compiler /nologo /codepage:65001 /platform:x64 /main:RightPanel.ReplaysTest "/out:$test" "$PSScriptRoot\ReplaysTest.cs" "$PSScriptRoot\..\*.cs"
    if($LASTEXITCODE -ne 0) { throw "Compilation failed." }
    & $test @Clips
    if($LASTEXITCODE -ne 0) { throw "Tests failed." }
} finally {
    if(Test-Path -LiteralPath $test) { Remove-Item -LiteralPath $test }
}
