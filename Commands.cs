using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Linq;
namespace PowerShellGuiApp {
public partial class Job {
 public string Group, Title, Detail, Icon, Script, Prompt, Change;
 public bool Favorite;
 public Job(string group,string title,string detail,string icon,string script,string prompt=null,bool favorite=false,string change=null) {
  Group=group;Title=title;Detail=detail;Icon=icon;Script=script;Prompt=prompt;Favorite=favorite;Change=change;
 }
 public bool Local {get{return !Script.Contains("@dc")&&!Script.Contains("@domain");}}
 public static bool ValidName(string name) {
  return name.Length<=253 && name.Split('.').All(x=>Regex.IsMatch(x,@"\A[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\z"));
 }
 public static string Quote(string x) {
  if(x.Any(c=>Char.IsControl(c) || "\"\u2018\u2019\u201a\u201b\u201c\u201d\u201e\u201f".Contains(c))) throw new ArgumentException("Use plain text without double quotes, smart quotes or line breaks.");
  return "'"+x.Replace("'","''")+"'";
 }
 public string Build(string d,string s,string input) {
  if(!ValidName(d)||!ValidName(s)) throw new ArgumentException("Enter a valid DNS domain and server.");
  if(Prompt!=null && (String.IsNullOrWhiteSpace(input)||input.Length>512)) throw new ArgumentException("Enter a value between 1 and 512 characters.");
  if(Prompt!=null && (Prompt.StartsWith("User")||Prompt.StartsWith("Computer")) && !Regex.IsMatch(input,@"\A[\p{L}\p{N}._$'-]+\z")) throw new ArgumentException("Use the account name only, without a domain or backslash.");
  return Script.Replace("@dc",Quote(s)).Replace("@domain",Quote(d)).Replace("@dn",Quote(String.Join(",",d.Split('.').Select(p=>"DC="+p)))).Replace("@value",Quote(input));
 }
 public static List<Job> Catalog() {
  const string users="Users & groups", machines="Computers & OUs", health="Domain health", policy="Policies & links", results="Policy results", local="This PC";
  const string ad=" -Server @dc -ErrorAction Stop", gp=" -Domain @domain -Server @dc -ErrorAction Stop";
  const string user="User logon name (sAMAccountName)", group="Group name (sAMAccountName) or distinguished name", ou="OU or domain distinguished name", gpo="Exact GPO display name";
  const string u="\uE77B",g="\uE716",pc="\uE7F4",folder="\uE8B7",file="\uE8A5",lockIcon="\uE72E",server="\uE968",find="\uE721",link="\uE71B",check="\uE73E",sync="\uE895";
  return new List<Job>{
   new Job(policy,"List all GPOs","Names, status and last change",file,"Get-GPO -All"+gp+" | Sort-Object DisplayName | Format-Table DisplayName,GpoStatus,ModificationTime,Id -AutoSize -Wrap",null,true),
   new Job(users,"Find a user","Account, lockout and password details",find,"Get-ADUser -Identity @value -Properties LockedOut,LastLogonDate,PasswordLastSet,PasswordExpired,PasswordNeverExpires,Mail"+ad+" | Format-List Name,SamAccountName,Enabled,LockedOut,Mail,LastLogonDate,PasswordLastSet,PasswordExpired,PasswordNeverExpires,DistinguishedName",user,true),
   new Job(users,"Locked accounts","Users currently locked out",lockIcon,"Search-ADAccount -LockedOut -UsersOnly"+ad+" | Sort-Object Name | Format-Table Name,SamAccountName,Enabled,DistinguishedName -AutoSize -Wrap",null,true),
   new Job(health,"Domain controllers","Servers, sites and IP addresses",server,"Get-ADDomainController -Filter *"+ad+" | Format-Table HostName,IPv4Address,Site,IsGlobalCatalog,IsReadOnly -AutoSize -Wrap",null,true),
   new Job(users,"Group members","List direct members of a group",g,"Get-ADGroupMember -Identity @value"+ad+" | Sort-Object Name | Format-Table Name,SamAccountName,ObjectClass -AutoSize -Wrap",group,true),
   new Job(policy,"Domain GPO links","Link order, enabled and enforced",link,"(Get-GPInheritance -Target @dn"+gp+").GpoLinks | Format-Table DisplayName,Order,Enabled,Enforced -AutoSize -Wrap",null,true),
   new Job(users,"User memberships","Groups for a user account",u,"Get-ADPrincipalGroupMembership -Identity @value"+ad+" | Sort-Object Name | Format-Table Name,GroupScope,GroupCategory -AutoSize -Wrap",user,true),
   new Job(local,"Check setup","Admin tools and controller DNS",check,@"'PowerShell  ' + $PSVersionTable.PSVersion.ToString() + '  (' + $PSVersionTable.PSEdition + ')'
try {
 $m=Import-Module ActiveDirectory -PassThru -ErrorAction Stop
 'ActiveDirectory  Ready  ' + $m.Version
} catch { 'ActiveDirectory  Unavailable. Check RSAT. ' + $_.Exception.Message }
try {
 if ($PSVersionTable.PSVersion.Major -eq 5) {
  $gpVersion=(Import-Module GroupPolicy -PassThru -ErrorAction Stop).Version.ToString()
 } else {
  $exe=Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
  $gpVersion=& $exe -NoLogo -NoProfile -NonInteractive -Command '(Import-Module GroupPolicy -PassThru -ErrorAction Stop).Version.ToString()'
  if ($LASTEXITCODE -ne 0 -or !$gpVersion) { throw 'Check Windows PowerShell 5.1 and the Group Policy management tools.' }
 }
 'GroupPolicy  Ready  ' + $gpVersion + '  (Windows PowerShell 5.1)'
} catch { $global:LASTEXITCODE=0; 'GroupPolicy  Unavailable. ' + $_.Exception.Message }
try { 'DNS  ' + @dc + '  ' + ([System.Net.Dns]::GetHostAddresses(@dc).IPAddressToString -join ', ') } catch { 'DNS  Could not resolve ' + @dc; 'Check Edit target, your domain network or VPN, and the DNS settings on this PC.' }",null,true),
   new Job(users,"Disabled accounts","List disabled domain users",u,"Search-ADAccount -AccountDisabled -UsersOnly"+ad+" | Sort-Object Name | Format-Table Name,SamAccountName,DistinguishedName -AutoSize -Wrap"),
   new Job(users,"Expired passwords","Users whose password has expired",lockIcon,"Search-ADAccount -PasswordExpired -UsersOnly"+ad+" | Format-Table Name,SamAccountName,Enabled -AutoSize"),
   new Job(users,"All groups","Group names, scope and type",g,"Get-ADGroup -Filter *"+ad+" | Sort-Object Name | Format-Table Name,SamAccountName,GroupCategory,GroupScope -AutoSize -Wrap"),
   new Job(users,"Unlock user","Requires delegated permission","\uE785","if ((Get-ADDomain"+ad+").DNSRoot -ne @domain) { throw 'Domain mismatch. No changes made.' }; $u = Get-ADUser -Identity @value -Properties LockedOut"+ad+"; if ($u.SamAccountName -ne @value) { throw 'Account name mismatch. No changes made.' }; if ($u.LockedOut) { Unlock-ADAccount -Identity $u.ObjectGUID"+ad+"; Get-ADUser -Identity $u.ObjectGUID -Properties LockedOut"+ad+" | Format-List Name,SamAccountName,LockedOut } else { 'This account is already unlocked.' }",user,false,"Unlock the specified account on the selected domain controller? Verify the identity and authorization first."),
   new Job(machines,"Find a computer","OS, location and last logon",pc,"Get-ADComputer -Identity @value -Properties OperatingSystem,LastLogonDate"+ad+" | Format-List Name,Enabled,DNSHostName,OperatingSystem,LastLogonDate,DistinguishedName","Computer name without the DNS suffix"),
   new Job(machines,"All computers","Inventory by operating system",pc,"Get-ADComputer -Filter * -Properties OperatingSystem"+ad+" | Sort-Object Name | Format-Table Name,Enabled,OperatingSystem,DNSHostName -AutoSize -Wrap"),
   new Job(machines,"Organizational units","Names and distinguished names",folder,"Get-ADOrganizationalUnit -Filter *"+ad+" | Sort-Object Name | Format-Table Name,DistinguishedName -AutoSize -Wrap"),
   new Job(machines,"Inactive computers","No recorded logon in 90 days",find,"Search-ADAccount -AccountInactive -ComputersOnly -TimeSpan (New-TimeSpan -Days 90)"+ad+" | Format-Table Name,Enabled,LastLogonDate -AutoSize"),
   new Job(health,"Domain overview","DNS root, domain mode and roles",server,"Get-ADDomain -Identity @domain"+ad+" | Format-List DNSRoot,NetBIOSName,DomainMode,PDCEmulator,RIDMaster,InfrastructureMaster,DistinguishedName"),
   new Job(health,"Replication failures","Failures reported by this DC",sync,"Get-ADReplicationFailure -Target @dc -Scope Server -ErrorAction Stop | Format-List Server,Partner,FailureCount,FirstFailureTime,LastError"),
   new Job(health,"Replication partners","Last successful inbound replication",sync,"Get-ADReplicationPartnerMetadata -Target @dc -Scope Server -ErrorAction Stop | Format-Table Partner,LastReplicationSuccess,LastReplicationResult,ConsecutiveReplicationFailures -Wrap"),
   new Job(health,"Password policy","Domain password and lockout rules",lockIcon,"Get-ADDefaultDomainPasswordPolicy -Identity @domain"+ad+" | Format-List MinPasswordLength,ComplexityEnabled,MaxPasswordAge,PasswordHistoryCount,LockoutThreshold,LockoutDuration"),
   new Job(health,"DC services","AD DS, DNS, time and replication",server,"$wanted='NTDS','ADWS','DFSR','DNS','Netlogon','KDC','W32Time'; $services=[System.ServiceProcess.ServiceController]::GetServices(@dc); try { $services | Where-Object { $_.ServiceName -in $wanted } | Sort-Object ServiceName | Format-Table ServiceName,Status,DisplayName -AutoSize; $missing=$wanted | Where-Object { $_ -notin $services.ServiceName }; if ($missing) { throw ('Services not found: ' + ($missing -join ', ')) } } finally { foreach ($svc in $services) { $svc.Dispose() } }"),
   new Job(health,"Resolve controller","Look up the DC with local DNS",find,"Resolve-DnsName -Name @dc -Type A -ErrorAction Stop | Format-Table Name,Type,IPAddress -AutoSize"),
   new Job(policy,"Find a GPO","Owner, ID, versions and status",find,"Get-GPO -Name @value"+gp+" | Format-List DisplayName,Id,Owner,GpoStatus,CreationTime,ModificationTime,UserVersion,ComputerVersion,Description",gpo),
   new Job(policy,"OU inheritance","Direct and inherited policy links",folder,"$p = Get-GPInheritance -Target @value"+gp+"; $p | Format-List Path,GpoInheritanceBlocked; 'Direct links'; $p.GpoLinks | Format-Table DisplayName,Order,Enabled,Enforced -Wrap; 'Effective links'; $p.InheritedGpoLinks | Format-Table DisplayName,Target,Enforced -Wrap",ou),
   new Job(policy,"GPO permissions","Trustees and access levels",lockIcon,"Get-GPPermission -Name @value -All"+gp+" | Select-Object @{n='Trustee';e={$_.Trustee.Name}},Permission,Inherited | Format-Table -AutoSize -Wrap",gpo),
   new Job(policy,"Recently changed","Last 15 modified GPOs",sync,"Get-GPO -All"+gp+" | Sort-Object ModificationTime -Descending | Select-Object -First 15 | Format-Table DisplayName,ModificationTime,GpoStatus -AutoSize -Wrap"),
   new Job(policy,"Disabled GPO settings","Policies with either section disabled",file,"Get-GPO -All"+gp+" | Where-Object { $_.GpoStatus -ne 'AllSettingsEnabled' } | Format-Table DisplayName,GpoStatus -AutoSize -Wrap"),
   new Job(results,"User policy results","Applied policies for this PC and user",u,@"& ""$env:SystemRoot\System32\gpresult.exe"" /Scope User /R"),
   new Job(results,"Computer policy results","This PC • may need elevation",pc,@"& ""$env:SystemRoot\System32\gpresult.exe"" /Scope Computer /R"),
   new Job(results,"GPO report","Display one policy as XML",file,"Get-GPOReport -Name @value -ReportType Xml"+gp,gpo),
   new Job(results,"Refresh local policy","Reapply policy on this PC",sync,@"& ""$env:SystemRoot\System32\gpupdate.exe"" /force /wait:60",null,false,"Reapply user and computer policies on this PC? This may change local settings. No restart or sign-out is requested by powershellGUI."),
   new Job(local,"Current identity","Windows user and PC name",u,"[System.Security.Principal.WindowsIdentity]::GetCurrent().Name; $env:COMPUTERNAME"),
   new Job(local,"Network settings","Local IP, gateway and DNS",pc,"Get-NetIPConfiguration -ErrorAction Stop | Format-List InterfaceAlias,IPv4Address,IPv4DefaultGateway,DNSServer"),
   new Job(local,"Disk space","Free and used space on local disks",server,"Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' -ErrorAction Stop | Select-Object DeviceID,@{n='Free GB';e={[math]::Round($_.FreeSpace/1GB,1)}},@{n='Total GB';e={[math]::Round($_.Size/1GB,1)}} | Format-Table -AutoSize")
  }.Concat(More()).ToList();
 }
}
}
