using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace PowerShellGuiApp {
 internal enum ShadowMode { ViewOnly, Assist }

 internal static class Assistance {
  internal static bool Eligible(MachineEntry pc,InteractiveUser session){
   return pc!=null&&pc.DomainHost&&!pc.Fallback&&MachineEntry.ValidHost(pc.Host)&&
    session!=null&&session.Id>0&&session.State==0&&session.User.Length>0;
  }

  internal static void Verify(UserMatch selected,SessionReport fresh){
   if(selected==null||!selected.CanAssist)
    throw new InvalidOperationException("Choose an active session on a domain computer.");
   if(fresh==null||fresh.Named==null)
    throw new InvalidOperationException("Could not verify the session. "+(fresh==null?"Try again.":fresh.Detail));
   var expected=selected.Session;
   // Session IDs may be reused. Bind the active record to the original account and station.
   var same=fresh.Named.Where(s=>s!=null&&s.Id==expected.Id).ToArray();
   if(same.Length!=1||same[0].State!=0||
      !string.Equals(same[0].User,expected.User,StringComparison.OrdinalIgnoreCase)||
      !string.Equals(same[0].Domain,expected.Domain,StringComparison.OrdinalIgnoreCase)||
      !string.Equals(same[0].Station,expected.Station,StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("The session changed or ended. Refresh the list and check the user again.");
  }

  internal static string ClientPath{get{return Path.Combine(Environment.SystemDirectory,"mstsc.exe");}}
  internal static ProcessStartInfo Prepare(UserMatch selected,SessionReport fresh,ShadowMode mode){
   Verify(selected,fresh);
   if(mode!=ShadowMode.Assist&&mode!=ShadowMode.ViewOnly)throw new ArgumentOutOfRangeException("mode");
   // MSTSC requests the remote user's consent. Only control mode may add an option.
   string args="/v:"+selected.Computer.Host+" /shadow:"+selected.Session.Id.ToString(CultureInfo.InvariantCulture);
   if(mode==ShadowMode.Assist)args+=" /control";
   return new ProcessStartInfo(ClientPath,args){
    UseShellExecute=false,WorkingDirectory=Environment.SystemDirectory
   };
  }
  internal static string LaunchError(Win32Exception error){
   switch(error.NativeErrorCode){
    case 1223:return "Shadowing canceled on this PC.";
    case 740:return "Windows requires elevation on this PC (740). Reopen powershellGUI as an administrator.";
    case 5:case 1260:return "Windows blocked Remote Desktop on this PC ("+error.NativeErrorCode+"). Check app permissions.";
    default:return "Could not start Remote Desktop on this PC ("+error.NativeErrorCode+"). "+error.Message;
   }
  }
 }
 public partial class Dashboard {
  internal bool OfferingHelp{get;private set;}
  internal Action<ProcessStartInfo> StartAssistance=info=>{
   if(!File.Exists(info.FileName))throw new InvalidOperationException("Windows Remote Desktop (mstsc.exe) is missing on this PC.");
   using(var p=Process.Start(info)){
    if(p==null)throw new InvalidOperationException("Windows Remote Desktop could not start.");
   }
  };
  async void OfferHelp(UserMatch hit,ShadowMode mode,TextBlock note,Func<bool> stillVisible){
   if(OfferingHelp||hit==null||!hit.CanAssist||ending||!stillVisible())return;
   var batch=directoryRows;
   Func<bool> current=()=>!ending&&batch!=null&&directoryRows==batch&&!DirectoryBusy&&stillVisible();
   if(!current()||!batch.Contains(hit.Computer))return;
   OfferingHelp=true;
   string action=mode==ShadowMode.Assist?"Assist":"View Only";
   try{
    note.Text="Checking session "+hit.Session.Id+" for "+hit.Account+" on "+hit.Computer.Name+".";
    SessionReport fresh;
    await readSlots.WaitAsync();
    try{
     if(!current())return;
     fresh=await Task.Run(()=>ReadSessions(hit.Computer.Host));
    }finally{readSlots.Release();}
    if(!current()){
     if(!ending&&batch==directoryRows&&InLookup&&matches.Contains(hit))note.Text="Selection changed. Choose the intended session again.";
     return;
    }
    var request=Assistance.Prepare(hit,fresh,mode);
    try{StartAssistance(request);}
    catch(Win32Exception error){
     if(current())note.Text=Assistance.LaunchError(error);
     return;
    }
    note.Text=action+" opened for "+hit.Account+" on "+hit.Computer.Name+" (ID "+hit.Session.Id+"). Wait for the user to approve in Windows.";
   }catch(Exception ex){
    if(current())note.Text=action+" unavailable. "+ex.Message;
   }finally{OfferingHelp=false;}
  }
 }
}
