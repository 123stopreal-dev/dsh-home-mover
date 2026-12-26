@echo off
setlocal
cd /d "%~dp0.."

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" goto :nocsc
if not exist obj mkdir obj
if not exist obj\tmp mkdir obj\tmp
set "TEMP=%~dp0..\obj\tmp"
set "TMP=%~dp0..\obj\tmp"

"%CSC%" /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 ^
  /out:obj\DSH-Mover-Integration.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Management.dll /r:System.Web.Extensions.dll ^
  tests\TestStubDshProcesses.cs tests\IntegrationTest.cs ^
  src\MainForm.cs src\MainForm.Actions.cs src\MainForm.Workspaces.cs src\MainForm.PathAudit.cs ^
  src\DshEnvironment.cs src\DataMigrator.cs src\LongPath.cs ^
  src\StateStore.cs src\MoverStorage.cs src\SystemState.cs src\OptionalData.cs src\UiKit.cs src\RestartDialog.cs ^
  src\Relocator.cs src\WorkspaceRegistry.cs src\PathAudit.cs
if errorlevel 1 exit /b 1

obj\DSH-Mover-Integration.exe
exit /b %errorlevel%

:nocsc
echo .NET Framework 4.x compiler not found: %CSC%
echo Please install .NET Framework 4.8.
exit /b 1
