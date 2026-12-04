$ErrorActionPreference="Stop"
$n=[Reflection.Assembly]::LoadFrom((Resolve-Path CodexNavigator.exe)).GetType("Navigator")
$f=[Reflection.BindingFlags]"NonPublic,Instance"
$s=[Reflection.BindingFlags]"NonPublic,Static"
$form=[Activator]::CreateInstance($n)
function Prop($k){return ,($n.GetField($k,$f).GetValue($form))}
function Call($k,$arglist){$n.GetMethod($k,$f).Invoke($form,$arglist)}
function Thumb($view){$view.Controls|Where-Object {$_.GetType().Name -eq "SlimThumb"}}
function Bar($t){$t.GetType().GetField("bar",$f).GetValue($t)}
try{
(Prop watch).Stop()
(Prop hoverClock).Stop()
$form.Show()
Call SetPanel @($true,$false)
$turns=Prop catalog
foreach($i in 1..94){$turns.Add($n.GetMethod("FromPrompt",$s).Invoke($null,@("test "+$i)))}
Call Filter @(-1)
[Windows.Forms.Application]::DoEvents()
$rows=Prop rows
$l=Prop listView
$l.Sync()
$t=Thumb $l
if((Bar $t).Width -ne 3){throw "list thumb"}
$t.GetType().GetMethod("MoveThumb",$f).Invoke($t,@(250))
if($rows.TopIndex -lt 2){throw "list drag"}
$rows.TopIndex=0
$dirty=New-Object System.Collections.ArrayList
$rows.add_Invalidated({param($sender,$e) [void]$dirty.Add($e.InvalidRect)})
$n.GetField("hovered",$f).SetValue($form,0)
Call HideBubble @()
Call InvalidateRow @(1)
if($dirty.Count -ne 2 -or ($dirty | Where-Object Height -gt 62)){throw "hover redraw: $dirty"}
$b=Prop bubble
$b.Size=New-Object Drawing.Size 330,220
$b.Body.Text=("long line"+[Environment]::NewLine)*300
$b.Show($form)
[Windows.Forms.Application]::DoEvents()
$b.View.Sync()
$t=Thumb $b.View
if((Bar $t).Width -ne 3){throw "preview thumb missing"}
$t.GetType().GetMethod("MoveThumb",$f).Invoke($t,@(180))
if($b.Body.GetCharIndexFromPosition([Drawing.Point]::Empty) -lt 100){throw "preview drag"}
$b.Body.Text="short"
[Windows.Forms.Application]::DoEvents()
$b.View.Sync()
if(!(Bar $t).IsEmpty){throw "short preview scrollbar"}
$b.Hide()
$rows.SelectedIndex=1
$m=Prop copyMenu
$m.Show($rows,10,40)
[Windows.Forms.Application]::DoEvents()
if(!$m.Visible -or $m.Renderer.GetType().Name -ne "CopyRenderer" -or (Prop copyTarget).Index -ne 1){throw "copy menu target"}
$m.Close()
$m.Show($rows,10,40)
[Windows.Forms.Application]::DoEvents()
$bmp=New-Object Drawing.Bitmap $m.Width,$m.Height
$m.DrawToBitmap($bmp,$m.ClientRectangle)
$item=$m.Items[0].Bounds
"menu=$($bmp.Size) item=$item"
$ys=for($y=1;$y -lt $bmp.Height-1;$y++){for($x=37;$x -lt $bmp.Width-5;$x++){$c=$bmp.GetPixel($x,$y);if($c.R -lt 130 -and $c.G -lt 150 -and $c.B -lt 170){$y;break}}}
if(!$ys){throw "missing menu text"}
$top=$ys[0];$bottom=$bmp.Height-1-$ys[-1]
"visible vertical padding $top/$bottom"
if([Math]::Abs($top-$bottom) -gt 3){throw "off center"}
$bmp.Dispose();$m.Close()
$state=$n.GetNestedType("JumpState",[Reflection.BindingFlags]"NonPublic")
Call Feedback @([Enum]::Parse($state,"Working"),1,"locating")
$progress=(Prop status).BackColor
Call Feedback @([Enum]::Parse($state,"Verified"),1,"verified")
if((Prop status).BackColor -eq $progress -or (Prop feedbackIndex) -ne 1 -or !(Prop status).Text.StartsWith([char]0x2713)){throw "completion feedback"}
Call Feedback @([Enum]::Parse($state,"Working"),2,"next")
if((Prop feedbackIndex) -ne 2 -or !(Prop rows).Enabled){throw "retarget feedback"}
(Prop status).Text="catalogue"
if((Prop feedbackIndex) -ne -1){throw "stale marker"}
$search=Prop search
$clear=Prop clearSearch
$search.Text="test 94"
if(!$clear.Visible -or $rows.Items.Count -ne 1){throw "clear affordance"}
$clear.PerformClick()
if($search.TextLength -ne 0 -or $clear.Visible -or $rows.Items.Count -ne 94){throw "restore catalog"}
if((Prop scan).Text -notmatch '补全'){throw "load label"}
$exeIcon=[Drawing.Icon]::ExtractAssociatedIcon((Resolve-Path CodexNavigator.exe))
if($null -eq $exeIcon -or $null -eq (Prop tray).Icon -or $null -eq $form.Icon){throw "icon missing"}
$exeIcon.Dispose()
Add-Type -AssemblyName WindowsBase
foreach($height in 240,460,870){
    $area=New-Object Windows.Rect 0,80,600,$height
    foreach($length in 50,($height-8),($height+140)){
        $box=New-Object Windows.Rect 0,55,460,$length
        $goal=$n.GetMethod("LandingTop",$s).Invoke($null,@($box,$area))
        $check=$n.GetMethod("FitsLanding",$s)
        if($check.Invoke($null,@($box,$area,[double]50))){throw "covered header accepted"}
        $box.Y=$goal
        if(!$check.Invoke($null,@($box,$area,[double]50))){throw "adaptive landing"}
    }
}
"Passed: clear search, explicit load action, icon presence and 9 adaptive landing cases"
"Passed: two row redraws, both thumb sizes and drags, short preview, copy target"
}finally{$form.Close();$form.Dispose()}

