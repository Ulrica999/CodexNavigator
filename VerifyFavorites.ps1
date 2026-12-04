param($mode,$dir)
$ErrorActionPreference="Stop"
$n=[Reflection.Assembly]::LoadFrom((Resolve-Path CodexNavigator.exe)).GetType("Navigator")
$s=[Reflection.BindingFlags]"Static,NonPublic";$f=[Reflection.BindingFlags]"Instance,NonPublic"
$form=[Activator]::CreateInstance($n)
function Prop($k){return ,($n.GetField($k,$f).GetValue($form))}
function SetF($k,$v){$n.GetField($k,$f).SetValue($form,$v)}
function Call($k,$args1){$n.GetMethod($k,$f).Invoke($form,$args1)}
$turns=Prop catalog
foreach($msg in "first","again","again","last"){$turns.Add($n.GetMethod("FromPrompt",$s).Invoke($null,@($msg)))}
$args1=[object[]]::new(1);$args1[0]=$turns
SetF keys ($n.GetMethod("TurnKeys",$s).Invoke($null,$args1))
SetF folder $dir
SetF localHistory $true

if((Prop expanded) -or (Prop rail).Controls.Count -ne 4){throw "initial toolbar"}
Call SetPanel @($true,$false)
Call Render @(2)
(Prop search).Text="again"
if((Prop rows).Items.Count -ne 2 -or (Prop rows).Items[1].Index -ne 2){throw "filtered numbering"}
$turns[0].Answer="only-in-answer"
(Prop search).Text="only-in-answer"
if((Prop rows).Items.Count){throw "reply matched"}
(Prop search).Clear()
if($mode -eq "write"){Call ToggleStar @(2);if((Prop marked).Count -ne 1){throw "save failed"}}
Call SetPanel @($true,$true)
if($mode -eq "read"){if((Prop marked)[0] -ne 2 -or (Prop rows).Items.Count -ne 1){throw "restore failed"}; Call ToggleStar @(2);if((Prop rows).Items.Count){throw "remove failed"}}
if($mode -eq "empty" -and (Prop marked).Count){throw "empty expected"}
Call SetPanel @($false,$false)
if((Prop expanded) -or $form.Width -ne 52){throw "collapse failed"}
foreach($idx in 0,1,3){SetF current $idx;Call Buttons @();if((Prop prev).Enabled -ne ($idx -gt 0) -or (Prop next).Enabled -ne ($idx -lt 3)){throw "boundary mismatch"}}
"$mode passed"
$form.Dispose()
