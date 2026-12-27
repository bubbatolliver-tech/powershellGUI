using System;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace PowerShellGuiApp {
 internal static class AssistChecks {
  const string KeyPath=@"SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services";
  static readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
  internal static string Evaluate(int shadow){
   switch(shadow){
    case 0:return "Computer policy disables session shadowing.";
    case 1:return "Computer policy allows control with the user’s permission.";
    case 3:return "Computer policy allows only viewing with permission. Choose View Only.";
    case 2:case 4:return "This policy permits access without consent. Ask your administrator to require the user’s permission. powershellGUI always requests consent.";
    case -1:return "No computer Shadow policy is configured. Windows checks effective settings and your permissions when you request access.";
    default:return "Unrecognized Shadow setting. Verify the effective policy on the target computer.";
   }
  }
  static int Policy(string host){
   using(var machine=RegistryKey.OpenRemoteBaseKey(RegistryHive.LocalMachine,host))
   using(var key=machine.OpenSubKey(KeyPath,false)){
    var value=key==null?null:key.GetValue("Shadow",null,RegistryValueOptions.DoNotExpandEnvironmentNames);
    return value==null?-1:value is int?(int)value:-2;
   }
  }
  // A policy hint is optional. Shadowing does not require the Remote Registry service.
  internal static async Task<string> Remote(MachineEntry target,Func<string,int> policy,int timeout=6000){
   if(target==null||!target.DomainHost||target.Fallback||!MachineEntry.ValidHost(target.Host))
    return "Select a computer with a full DNS name supplied by Active Directory.";
   if(!gate.Wait(0))return "An earlier policy check is still finishing. Try again shortly.";
   var probe=Task.Run(()=>{
    try{return Evaluate(policy(target.Host));}
    catch(UnauthorizedAccessException){return "Policy unverified. Windows denied the registry read. Shadowing permissions may differ.";}
    catch(Exception){return "Policy unverified. Remote Registry is unavailable. You can still request a session.";}
    finally{gate.Release();}
   });
   if(await Task.WhenAny(probe,Task.Delay(timeout))!=probe)
    return "Policy check timed out. You can still request a session.";
   return await probe;
  }
  internal static Task<string> Run(MachineEntry target){
   return Remote(target,Policy);
  }
 }
 public partial class Dashboard {
  internal Func<MachineEntry,Task<string>> RunAssistChecks=AssistChecks.Run;
  internal Action<Window> PresentAssistChecks=window=>window.ShowDialog();
  internal void ShowAssistChecks(UserMatch hit,Window owner){
   if(hit==null||!hit.CanAssist||ending||OfferingHelp)return;
   StackPanel panel;var w=Dialog("Check Assist",out panel);w.Owner=owner;
   Paragraph(panel,hit.Computer.Host+"   ·   "+hit.Account+"   ·   "+hit.Station,"#174C92").FontWeight=FontWeights.SemiBold;
   using(var me=WindowsIdentity.GetCurrent())Paragraph(panel,"Helper account   "+me.Name);
   Paragraph(panel,"RDP session shadowing","#133552").FontWeight=FontWeights.SemiBold;
   Paragraph(panel,File.Exists(Assistance.ClientPath)?"Remote Desktop client found on this PC.":"Remote Desktop client (mstsc.exe) is missing on this PC.");
   var session=Paragraph(panel,"Checking the active session…","#1755AD");
   var result=Paragraph(panel,"Waiting to check the target’s computer policy…","#1755AD");
   Paragraph(panel,"This check reads session and policy information. It sends no request and changes no settings.");
   Paragraph(panel,"If Windows refuses the request","#133552").FontWeight=FontWeights.SemiBold;
   Paragraph(panel,"Verify that your account has permission to shadow this session. On the target PC, check the Remote Desktop shadowing firewall rule and the following Remote Desktop Services policy.");
   Paragraph(panel,"Set rules for remote control of Remote Desktop Services user sessions","#174C92");
   Paragraph(panel,"Choose Full Control with user’s permission for both buttons, or View Session with user’s permission for viewing only. The user can decline each request.");
   var command=Entry(panel,@"reg query ""HKLM\SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services"" /v Shadow",65,true);
   command.IsReadOnly=true;
   var close=ActionButton("Close");close.IsCancel=true;close.HorizontalAlignment=HorizontalAlignment.Right;Place(panel,close);
   bool pending=true;
   w.Closed+=(o,e)=>pending=false;
   w.Loaded+=async(o,e)=>{
    try{
     await readSlots.WaitAsync();
     SessionReport fresh;
     try{
      if(!pending||ending)return;
      fresh=await Task.Run(()=>ReadSessions(hit.Computer.Host));
     }finally{readSlots.Release();}
     if(!pending||ending)return;
     Assistance.Verify(hit,fresh);
     session.Text="Verified active session "+hit.Session.Id+" for "+hit.Account+".";
    }catch(Exception ex){
     if(pending){session.Text=ex.Message;result.Text="Policy check skipped.";}
     return;
    }
    result.Text="Reading the target’s shadowing policy…";
    try{
     string verdict=await RunAssistChecks(hit.Computer);
     if(pending&&!ending)result.Text=verdict;
    }catch(Exception){if(pending)result.Text="Policy unverified. Check the target computer.";}
   };
   PresentAssistChecks(w);
  }
 }
}
