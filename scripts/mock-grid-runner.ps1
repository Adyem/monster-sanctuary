# Copied over the battle runner only inside the isolated test-battle-support directory.
param([ValidateSet('Control','Underworld')][string]$Region, $Practice, $QueueSource, [switch]$StageOnly,
    $Team, $Variants, $Seed, $BattleSeed, $Rival, $RivalVariant, $ResumeFrom, [switch]$VerifyOnly, [hashtable[]]$Queue)
if ($VerifyOnly) { return }
if (!$Queue -or [bool]$Practice -eq [bool]$QueueSource) { throw 'Expected one queue and one disposable input' }
$Queue.Count | Add-Content "$PSScriptRoot/launches.txt"
for ($i=0;$i -lt $Queue.Count;$i++) {
    [pscustomobject]@{capture=if ($QueueSource) {"reused:$QueueSource"} else {'story-'+(('abcd'[$i].ToString())*32)}
        outcome=if ($i -eq 2) {'loss'} else {'win'}}
}
