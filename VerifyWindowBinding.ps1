$ErrorActionPreference="Stop"
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class TestWindows {
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int cmd);
[DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
[DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int height,bool repaint);
[DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string cls,string name);
[DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent,IntPtr previous,string cls,string name);
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out RECT r);
[StructLayout(LayoutKind.Sequential)] public struct RECT {public int L,T,R,B;}
}
"@
$n=[Reflection.Assembly]::LoadFrom((Resolve-Path CodexNavigator.exe)).GetType("Navigator")
$f=[Reflection.BindingFlags]"NonPublic,Instance"
$form=[Activator]::CreateInstance($n)
function Field($k){return ,($n.GetField($k,$f).GetValue($form))}
function Call($k,$arglist){$n.GetMethod($k,$f).Invoke($form,$arglist)}
function Follow([IntPtr]$h){$null=Call FollowWindow @($h)}
function Check($condition,$name){if(!$condition){throw $name};$name}
function Within([IntPtr]$h){$r=New-Object TestWindows+RECT;[void][TestWindows]::GetWindowRect($h,[ref]$r);return [Drawing.Rectangle]::FromLTRB($r.L,$r.T,$r.R,$r.B).Contains($form.Bounds)}
$dir=New-Item -Type Directory (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
$testTitle="Fixture-"+[guid]::NewGuid()
$fixture=@"
using System.Windows.Forms;
class Program {
[System.STAThread]static void Main(){var f=new Form{Text="$testTitle"};Application.Run(f);}
}
"@
$src=Join-Path $dir 'Fixture.cs';$exe=Join-Path $dir 'Codex.exe'
Set-Content -LiteralPath $src -Value $fixture -Encoding UTF8
& "$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /target:winexe "/out:$exe" $src
if($LASTEXITCODE){throw 'fixture build failed'}
$p=Start-Process -FilePath $exe -PassThru -WindowStyle Hidden
$other=New-Object Windows.Forms.Form
try{
(Field watch).Stop();(Field hoverClock).Stop()
$h=[IntPtr]::Zero
for($i=0;$i -lt 60 -and $h -eq [IntPtr]::Zero;$i++){Start-Sleep -Milliseconds 60;$h=[TestWindows]::FindWindow($null,$testTitle)}
Check ($h -ne [IntPtr]::Zero) "fixture window found"
[void][TestWindows]::ShowWindow($h,4)
[void][TestWindows]::MoveWindow($h,20,20,800,560,$true)
Follow $h
Call SetPanel @($true,$true)
(Field search).Text='needle'
Check ($form.Visible -and (Field panel).Visible -and !$form.TopMost -and (Within $h)) "host active with panel"
$shell=[TestWindows]::FindWindow("Shell_TrayWnd",$null)
if($shell -ne [IntPtr]::Zero){Follow $shell;Check ($form.Visible -and (Field panel).Visible) "taskbar retains open panel"}else{"no system taskbar in this desktop"}
Follow $other.Handle
Check (!$form.Visible) "other app hides palette"
if($shell -ne [IntPtr]::Zero){Follow $shell;Check (!$form.Visible) "taskbar from unrelated app stays hidden"}
Follow $h
$before=$form.Location
[void][TestWindows]::MoveWindow($h,120,70,620,370,$true);Follow $h
Check ((Within $h) -and $form.Location -ne $before -and (Field panel).Visible) "move and resize"
[void][TestWindows]::MoveWindow($h,100,65,300,225,$true);Follow $h
Check ($form.Visible -and !(Field panel).Visible -and $form.Width -eq 52) "narrow host temporarily folds panel"
[void][TestWindows]::ShowWindow($h,6);Follow $shell
Check (!$form.Visible) "minimize hides palette"
Call Recall @()
for($i=0;$i -lt 40 -and [TestWindows]::IsIconic($h);$i++){Start-Sleep -Milliseconds 50}
Check (![TestWindows]::IsIconic($h)) "tray recall restores minimized host"
[void][TestWindows]::MoveWindow($h,20,20,800,560,$true);Follow $h
Check ($form.Visible -and (Field panel).Visible -and (Field savedTab) -and (Field search).Text -eq "needle") "restores panel tab and search"
$p.Kill();$p.WaitForExit();Follow $shell
Check (!$form.Visible) "closed host hides palette"
}finally{if(!$p.HasExited){$p.Kill()};$other.Dispose();$form.Close();$form.Dispose()}
