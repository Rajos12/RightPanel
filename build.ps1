$ErrorActionPreference = "Stop"
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$referenceRoot = Join-Path ${env:ProgramFiles(x86)} "Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if (-not (Test-Path (Join-Path $referenceRoot "mscorlib.dll"))) {
    # The in-box x64 compiler can also reference an installed 4.8+ runtime.
    $release = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release
    if ($release -lt 528040) { throw "Install the .NET Framework 4.8 Developer Pack before building RightPanel." }
    $referenceRoot = Split-Path -Parent $csc
}

$assemblies = "mscorlib","System","System.Core","System.Windows.Forms","System.Drawing","System.Xml","Accessibility"
$references = $assemblies | ForEach-Object {
    "/reference:" + (Join-Path $referenceRoot "$_.dll")
}

Push-Location $PSScriptRoot
try {
    & $csc /nologo /codepage:65001 /noconfig /nostdlib+ /target:winexe /platform:x64 /main:RightPanel.Program /optimize+ /out:RightPanel.exe @references Ccd.cs CcdTiming.cs Engine.cs UI.cs Language.cs Material.cs SetupWizard.cs FullscreenCalibration.cs DiagnosticLog.cs ReplayAvc.cs ReplayMp4.cs ReplayCheck.cs Replays.cs
    if ($LASTEXITCODE -ne 0) { throw "C# compiler failed with exit code $LASTEXITCODE" }
} finally {
    Pop-Location
}
