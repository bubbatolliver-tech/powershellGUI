$ErrorActionPreference='Stop'
$env:ADPS_LoadDefaultDrive='0'
$file='check.txt'
if ($PSVersionTable.PSVersion.Major -eq 7) { $file='native.txt' }
else { Import-Module GroupPolicy }
Import-Module ActiveDirectory
$count = 0
foreach ($line in ((Get-Content -LiteralPath "$PSScriptRoot\$file" -Raw) -split '###NEXT###')) {
    $count++
    $errlist = $null
    $tokens = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseInput($line,[ref]$tokens,[ref]$errlist)
    if ($errlist.Count -gt 0) { throw "Parse failure $count $errlist" }
    foreach ($call in $ast.FindAll({param($n) $n -is [System.Management.Automation.Language.CommandAst]},$true)) {
        $name = $call.GetCommandName()
        if (!$name) { continue }
        $cmd = Get-Command -Name $name -ErrorAction Stop
        $parameters = @($call.CommandElements | Where-Object { $_ -is [System.Management.Automation.Language.CommandParameterAst] } | ForEach-Object { $_.ParameterName })
        foreach ($p in $parameters) {
            $matchesParam = @($cmd.Parameters.Values | Where-Object { $_.Name -eq $p -or $_.Aliases -contains $p })
            if (!$matchesParam.Count) { throw "Command $count $name does not recognize -$p" }
        }
    }
}
if($count -lt 1){throw "Empty command fixtures"}
Write-Output "PowerShell $($PSVersionTable.PSVersion) parsed $count commands and verified named cmdlet parameters."
