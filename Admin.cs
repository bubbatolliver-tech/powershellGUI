using System;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Collections.Generic;
namespace PowerShellGuiApp {
public partial class Job {
 public string[] Fields;
 public bool Secret,Custom,Desktop;
 public bool Remote {get{return Group=="Servers & services";}}
 public const string Mine="My buttons", Admin="Manage accounts", Servers="Servers & services", Policy="Manage GPOs";
 public const string Login="User logon name (sAMAccountName)", GroupName="Group logon name (sAMAccountName)", Unit="OU distinguished name", Machine="Windows host (use localhost for this PC)", Service="Exact service name, e.g. Spooler", GpoName="GPO display name", Full="Full name", Email="Email address";
 public string[] Inputs {get{return Fields??(Prompt==null?new string[0]:new[]{Prompt});}}
 public static string DN(string d){return string.Join(",",d.Split('.').Select(x=>"DC="+x));}
 public string[] Examples(string domain){
  return Inputs.Select(f=>f==Unit?"OU=EXAMPLE,"+DN(domain):f==Machine||Desktop?"server.example.org":f==Service?"Spooler":f==Email?"example@example.org":f==GroupName?"ExampleGroup":"EXAMPLE").ToArray();
 }
 public string Compose(string d,string s,string[] values) {
  if(Custom)return Script;
  if(Fields==null)return Build(d,s,values.FirstOrDefault()??"");
  if(values.Length!=Fields.Length || !ValidName(d)||!ValidName(s)||!s.EndsWith("."+d,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Verify the directory target and fields.");
  for(int i=0;i<values.Length;i++){
   string x=values[i],f=Fields[i];Quote(x);
   if(string.IsNullOrWhiteSpace(x)||x.Length>512)throw new ArgumentException("Complete each field with 1–512 characters.");
   if((f==Login||f==GroupName)&& !Regex.IsMatch(x,@"\A[\p{L}\p{N}._$ '-]+\z"))throw new ArgumentException("Use a logon name without a domain or backslash.");
   if(f==Unit && (!x.StartsWith("OU=",StringComparison.OrdinalIgnoreCase)||!x.EndsWith(","+DN(d),StringComparison.OrdinalIgnoreCase)))throw new ArgumentException("Choose an OU under "+DN(d)+". Copy it from Organizational units.");
   if(Desktop){
    System.Net.IPAddress address;
    if(!ValidName(x)||x.Equals("localhost",StringComparison.OrdinalIgnoreCase)||(Regex.IsMatch(x,@"^[0-9.]+$")&&(!System.Net.IPAddress.TryParse(x,out address)||address.ToString()!=x||System.Net.IPAddress.IsLoopback(address))))throw new ArgumentException("Enter a remote computer name or a valid IPv4 address, without switches or spaces.");
   }
   if(f==Machine&&!ValidName(x))throw new ArgumentException("Enter one Windows computer name or localhost.");
   if(f==Service&&!Regex.IsMatch(x,@"\A[\p{L}\p{N}._$ -]+\z"))throw new ArgumentException("Use the exact service name, without wildcards.");
   if(f==Email&&!Regex.IsMatch(x,@"\A[^@\s]+@[^@\s]+\.[^@\s]+\z"))throw new ArgumentException("Check the email address.");
   if(f==Login && Title=="Create user" && (x.Length>20||x.Contains(" ")))throw new ArgumentException("Use up to 20 characters without spaces for the new logon name.");
  }
  return Regex.Replace(Script,@"@dc\b|@domain\b|@[0-9]\b",m=>m.Value=="@dc"?Quote(s):m.Value=="@domain"?Quote(d):Quote(values[int.Parse(m.Value.Substring(1))]));
 }
 public static Job Personal(string title,string script) {
  if(!Regex.IsMatch(title,@"\A[\p{L}\p{N}][\p{L}\p{N} ._()\-]{0,42}\z")||String.IsNullOrWhiteSpace(script)||script.Length>10000||script.Contains("\0")||Regex.IsMatch(script,@"[\u202a-\u202e\u2066-\u2069]"))
   throw new ArgumentException("Use a short, unique title (up to 43 characters) and 1–10,000 characters of PowerShell.");
  return new Job(Mine,title,"Custom  ·  Review before running","\uE756",script,null,false,"Run this saved PowerShell with your current Windows permissions? Check the entire script and any remote targets."){Custom=true};
 }
 static Job Form(string category,string title,string desc,string command,string change,params string[] fields) {
  return new Job(category,title,desc,category==Admin?"\uE77B":category==Policy?"\uE8A5":"\uE968",command,fields.FirstOrDefault(),false,change){Fields=fields};
 }
 public static IEnumerable<Job> More(){
  const string ad=" -Server @dc -ErrorAction Stop";
  const string gp=" -Domain @domain"+ad;
  const string guard="if ((Get-ADDomain"+ad+").DNSRoot -ne @domain) { throw 'Domain mismatch. No change made.' };\r\n";
  const string user=guard+"$u = Get-ADUser -Identity @0"+ad+"; if ($u.SamAccountName -ne @0) { throw 'User mismatch.' };\r\n";
  const string group=user+"$g = Get-ADGroup -Identity @1"+ad+"; if ($g.SamAccountName -ne @1) { throw 'Group mismatch.' };\r\n";
  const string verify=";\r\nGet-ADUser -Identity $u.ObjectGUID"+ad+" | Format-List SamAccountName,Name,Enabled";
  const string folder="$base = [Environment]::GetFolderPath('LocalApplicationData'); $dir = Join-Path $base ('powershellGUI\\GPO-Backups\\' + [guid]::NewGuid().ToString()); New-Item -ItemType Directory -Path $dir -ErrorAction Stop | Out-Null; 'Backup folder  ' + $dir;\r\n";
  yield return Form(Admin,"Reset password","Enter and confirm a new password",user+"Set-ADAccountPassword -Identity $u.ObjectGUID -Reset -NewPassword $NewAccountPassword"+ad+"; 'Password reset for ' + $u.SamAccountName","Reset this user's password? This immediately replaces their password. Account status and the change-at-logon flag are not modified.",Login).WithPassword();
  yield return Form(Admin,"Create user","New disabled account in an OU",guard+"$ou = Get-ADOrganizationalUnit -Identity @2"+ad+";\r\nNew-ADUser -Name @1 -DisplayName @1 -SamAccountName @0 -UserPrincipalName (@0+'@'+@domain) -Path $ou.DistinguishedName -Enabled $false -PassThru"+ad+" | Format-List Name,SamAccountName,Enabled,DistinguishedName","Create this disabled account? Set a password and enable it separately after verification.",Login,Full,Unit);
  foreach(string action in new[]{"Enable","Disable"}){
   yield return Form(Admin,action+" user",action+" domain sign-in",user+action+"-ADAccount -Identity $u.ObjectGUID"+ad+verify,action+" sign-in for this account?",Login);
  }
  yield return Form(Admin,"Update user email","Set the AD mail attribute",user+"Set-ADUser -Identity $u.ObjectGUID -EmailAddress @1"+ad+"; Get-ADUser -Identity $u.ObjectGUID -Properties mail"+ad+" | Format-List SamAccountName,Mail","Replace this user's directory email address? This does not provision a mailbox.",Login,Email);
  foreach(bool add in new[]{true,false}){
   string verb=add?"Add":"Remove";
   yield return Form(Admin,add?"Add to group":"Remove from group","Direct user membership",group+verb+"-ADGroupMember -Identity $g.ObjectGUID -Members $u "+(add?"":"-Confirm:$false")+ad+";\r\n(Get-ADGroup -Identity $g.ObjectGUID -Properties member"+ad+").member -contains $u.DistinguishedName | ForEach-Object { 'Direct member after change  ' + $_ }",verb+" this user's direct group membership? This may change access.",Login,GroupName);
  }
  yield return Form(Policy,"Create GPO","Create an unlinked policy","New-GPO -Name @0"+gp+" | Format-List DisplayName,Id,GpoStatus","Create an empty, unlinked policy in this domain?",GpoName);
  yield return Form(Policy,"Link GPO to OU","Enabled link, not enforced",guard+"$ou = Get-ADOrganizationalUnit -Identity @1"+ad+"; $g = Get-GPO -Name @0"+gp+";\r\nNew-GPLink -Guid $g.Id -Target $ou.DistinguishedName -LinkEnabled Yes -Enforced No"+gp+" | Format-List DisplayName,Target,Enabled,Enforced,Order","Create an enabled link to this OU? Policy settings can affect users and computers in the OU and its children.",GpoName,Unit);
  yield return Form(Policy,"Back up GPO","One policy to a new local folder",folder+"Backup-GPO -Name @0 -Path $dir"+gp+" | Format-List DisplayName,GpoId,Id,CreationTime","Save this policy to a new local folder under %LOCALAPPDATA%\\powershellGUI\\GPO-Backups?",GpoName);
  yield return Form(Policy,"Back up all GPOs","All policies to a new local folder",folder+"Backup-GPO -All -Path $dir"+gp+" | Format-Table DisplayName,GpoId,Id -Wrap","Back up all policies locally? This may use substantial disk space. The output shows the new folder.");
  yield return new Job(Servers,"Remote Desktop","Connect to a Windows PC via RDP","\uE7F4","Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\\mstsc.exe') -ArgumentList ('/v:' + @0 + ' /prompt') -ErrorAction Stop; 'Remote Desktop launched for ' + @0 + '. Complete sign-in in the Windows client.'","Computer name or IPv4 address",true){Desktop=true,Fields=new[]{"Computer name or IPv4 address"}};
  yield return Form(Servers,"Server overview","Windows version, boot time and RAM",OnHost("Get-CimInstance Win32_OperatingSystem | Select-Object CSName,Caption,Version,LastBootUpTime,@{n='Free RAM GB';e={[math]::Round($_.FreePhysicalMemory/1MB,2)}}")+" | Format-List CSName,Caption,Version,LastBootUpTime,'Free RAM GB'",null,Machine);
  yield return Form(Servers,"Server disk space","Free space on fixed drives",OnHost("Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' | Select-Object DeviceID,@{n='Free GB';e={[math]::Round($_.FreeSpace/1GB,1)}}")+" | Format-Table DeviceID,'Free GB' -AutoSize",null,Machine);
  yield return Form(Servers,"System errors","Latest 20 system errors",OnHost("Get-WinEvent -FilterHashtable @{LogName='System';Level=2} -MaxEvents 20 | Select-Object TimeCreated,ProviderName,Id,Message")+" | Format-List TimeCreated,ProviderName,Id,Message",null,Machine);
  yield return Form(Servers,"List services","Name, status and startup type",OnHost("Get-Service | Select-Object Name,DisplayName,Status,StartType")+" | Sort-Object Name | Format-Table Name,Status,StartType,DisplayName -Wrap",null,Machine);
  foreach(string verb in new[]{"Start","Stop","Restart"}){
   string body="$s = Get-Service -Name @1 -ErrorAction Stop; if ($s.Name -ne @1) { throw 'Service mismatch.' }; "+verb+"-Service -InputObject $s -ErrorAction Stop; Get-Service -Name @1 | Select-Object Name,Status,DisplayName";
   yield return Form(Servers,verb+" service","Local or remote Windows service",OnHost(body)+" | Format-List Name,Status,DisplayName",verb+" this service on the specified host? Users may lose access. No force option will be used.",Machine,Service);
  }
 }
 Job WithPassword(){Secret=true;return this;}
 static string OnHost(string body) {
  return "$task = { $ErrorActionPreference='Stop'; "+body+" };\r\n$items = if (@0 -in @('localhost',$env:COMPUTERNAME)) { & $task } else { Invoke-Command -ComputerName @0 -ScriptBlock $task -ErrorAction Stop }; $items";
 }
}
}
