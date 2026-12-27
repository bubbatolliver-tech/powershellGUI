# Offline test. Replace all administration commands in the generated fixtures with local stubs.
$ErrorActionPreference = 'Stop'
Import-Module Microsoft.PowerShell.Management,Microsoft.PowerShell.Utility
$PSModuleAutoLoadingPreference = 'None'
$expected = @{
 'Reset password'='Set-ADAccountPassword'
 'Create user'='New-ADUser'
 'Enable user'='Enable-ADAccount'
 'Disable user'='Disable-ADAccount'
 'Add to group'='Add-ADGroupMember'
 'Remove from group'='Remove-ADGroupMember'
 'Update user email'='Set-ADUser'
 'Create GPO'='New-GPO'
 'Link GPO to OU'='New-GPLink'
 'Back up GPO'='Backup-GPO'
 'Back up all GPOs'='Backup-GPO'
 'Start service'='Start-Service'
 'Stop service'='Stop-Service'
 'Restart service'='Restart-Service'
}
$fixture=[xml][IO.File]::ReadAllText((Join-Path $PSScriptRoot 'simulation.xml'))
$script:domain='example.org'
$script:seen=''
$NewAccountPassword = [Security.SecureString]::new()
function Mock-Get-ADDomain { @{DNSRoot=$script:domain} }
function Mock-Get-ADUser { @{ObjectGUID='dummy-user';SamAccountName='EXAMPLE';DistinguishedName='CN=EXAMPLE,DC=example,DC=org'} }
function Mock-Get-ADGroup { @{ObjectGUID='dummy-group';SamAccountName='ExampleGroup';member=@()} }
function Mock-Get-ADOrganizationalUnit { @{DistinguishedName='OU=EXAMPLE,DC=example,DC=org'} }
function Mock-Get-GPO { @{Id='dummy-policy'} }
function Mock-Get-Service { @{Name='Spooler';Status='Running'} }
function Mock-Invoke-Command { param($ComputerName,$ScriptBlock,$ErrorAction)
 if ($ComputerName -ne 'server.example.org'){ throw 'Unexpected remote target' }
 & $ScriptBlock
}
function Mock-New-Item { }
function Mock-Action {
 param($Identity,$Server,$Domain,$Members,$InputObject,$Name,$Path,$Target,$NewPassword,$LinkEnabled,$Guid,[switch]$Confirm,[switch]$All,[switch]$PassThru,[switch]$Reset,$ErrorAction,$Enabled,$Enforced,$EmailAddress,$SamAccountName,$DisplayName,$UserPrincipalName)
 $script:seen=$MyInvocation.InvocationName.Substring(5)
 if($Server -and $Server -ne 'dc.example.org'){throw 'Wrong server'}
 if($script:seen -match 'GroupMember' -and ($Members.SamAccountName -ne 'EXAMPLE' -or $Identity -ne 'dummy-group')){throw 'Wrong member'}
 if($script:seen -match '-Service' -and $InputObject.Name -ne 'Spooler'){throw 'Wrong service'}
 if($script:seen -eq 'Set-ADAccountPassword' -and ($Identity -ne 'dummy-user' -or !$Reset -or $NewPassword -isnot [Security.SecureString])){throw 'Wrong reset arguments'}
 if($script:seen -eq 'New-ADUser' -and ($Enabled -ne $false -or $UserPrincipalName -ne 'EXAMPLE@example.org')){throw 'Wrong account defaults'}
 if($script:seen -eq 'New-GPLink' -and ($LinkEnabled -ne 'Yes' -or $Guid -ne 'dummy-policy' -or $Target -notlike 'OU=EXAMPLE,*')){throw 'Wrong policy link'}
}
foreach($name in $expected.Values){ Set-Alias -Name "Mock-$name" -Value Mock-Action -Scope Script }
$stubs = @('Get-ADDomain','Get-ADUser','Get-ADGroup','Get-ADOrganizationalUnit','Get-GPO','Get-Service','Invoke-Command','New-Item') + @($expected.Values)
$basic = @('Format-List','Format-Table','ForEach-Object','Out-Null','Join-Path','Select-Object')
$count=0
foreach($case in $fixture.cases.job){
 $title=$case.title
 if(!$expected.ContainsKey($title)){throw "Unexpected case $title"}
 $code=$case.InnerText
 $tokens=$null
 $parseErrors=$null
 $ast=[System.Management.Automation.Language.Parser]::ParseInput($code,[ref]$tokens,[ref]$parseErrors)
 if($parseErrors.Count){throw 'Fixture parse failure'}
 $positions=@()
 foreach($command in $ast.FindAll({param($x) $x -is [System.Management.Automation.Language.CommandAst]},$true)){
  $name=$command.GetCommandName()
  if($name -in $basic -or $command.Extent.Text -eq '& $task'){continue}
  if(!$name -or $name -notin $stubs){throw "Unknown command in simulation $name"}
  $positions+=$command.Extent.StartOffset
 }
 [array]::Sort($positions)
 [array]::Reverse($positions)
 foreach($n in $positions){$code=$code.Insert($n,'Mock-')}
 $script:seen=''
 $block=[ScriptBlock]::Create($code)
 & $block | Out-Null
 if($script:seen -ne $expected[$title]){throw "Incorrect simulated action for $title ($script:seen)"}
 if($title -eq 'Reset password'){
  $script:domain='other.example.org'
  $script:seen=''
  try{& $block | Out-Null;throw 'Wrong domain accepted'}catch{if($_.Exception.Message -notlike 'Domain mismatch*'){throw}}
  if($script:seen){throw 'Action reached after target mismatch'}
  $script:domain='example.org'
 }
 $count++
}
if($count -ne $expected.Count){throw "Missing fixtures ($count)"}
Write-Output "$count simulated changes passed. Wrong-domain reset rejected."
