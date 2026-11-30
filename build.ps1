$ErrorActionPreference = "Stop"
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$referenceRoot = Join-Path ${env:ProgramFiles(x86)} "Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if (-not (Test-Path (Join-Path $referenceRoot "mscorlib.dll"))) {
    throw "Install the .NET Framework 4.8 Developer Pack before building RightPanel."
}

$assemblies = "mscorlib","System","System.Core","System.Windows.Forms","System.Drawing","System.Xml","Accessibility"
$references = $assemblies | ForEach-Object {
    "/reference:" + (Join-Path $referenceRoot "$_.dll")
}

Push-Location $PSScriptRoot
try {
    & $csc /nologo /noconfig /nostdlib+ /target:winexe /platform:x64 /main:RightPanel.Program /optimize+ /out:RightPanel.exe @references Ccd.cs CcdTiming.cs Engine.cs UI.cs Language.cs Material.cs SetupWizard.cs FullscreenCalibration.cs DiagnosticLog.cs
    if ($LASTEXITCODE -ne 0) { throw "C# compiler failed with exit code $LASTEXITCODE" }
} finally {
    Pop-Location
}
