using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace PowerShellGuiApp {
 public sealed class SessionReport {
  internal InteractiveUser[] Named;
  public string Caption{get;private set;}
  public string Summary{get;private set;}
  public string Detail{get;private set;}
  public string Ink{get;private set;}
  public string Tip{get{return Detail+"\nClick for IP addresses and session details.";}}
  internal SessionReport(string title,string summary,string info,string ink="#243F60"){
   Caption=title;Summary=summary;Detail=info;Ink=ink;
  }
  internal static readonly SessionReport Pending=new SessionReport("Pending","","Waiting for the network check.");
  internal static readonly SessionReport Reading=new SessionReport("Checking…","","Requesting Windows sessions.");
  internal static readonly SessionReport Missing=new SessionReport("Unavailable","No DNS name","This account has no usable host name.");
  internal static SessionReport Error(string label,string detail){
   return new SessionReport(label,"Unverified",detail,"#975011");
  }
  internal static SessionReport FromError(int code){
   if(code==5||code==1314)return Error("Access denied","Your Windows account could not query the remote sessions. Check session query permissions.");
   return Error("Unavailable","Windows could not return sessions (error "+code+"). Check the computer and its remote session service.");
  }
  internal static SessionReport Format(IEnumerable<InteractiveUser> users){
   var rows=users.Where(x=>x.Id!=0&&!string.IsNullOrWhiteSpace(x.User)).OrderBy(x=>x.State==0?0:x.State==4?2:1).ThenBy(x=>x.Id).ToArray();
   if(rows.Length==0)return new SessionReport("None visible","No sessions","Windows returned no named interactive sessions visible to your account.","#536B89"){Named=rows};
   string info=string.Join("\r\n",rows.Select(x=>x.Account+"   •   "+x.Status+"   •   "+(x.Station.Length==0?"Session":x.Station)+" #"+x.Id));
   string title=rows[0].User+(rows.Length>1?"  +"+(rows.Length-1):"");
   string status=rows.Length==1?rows[0].Status:rows.Count(x=>x.State==0)+" active / "+rows.Length+" sessions";
   return new SessionReport(title,status,info,rows[0].State==0?"#154A81":"#536B89"){Named=rows};
  }
 }
 internal sealed class InteractiveUser {
  internal readonly int Id,State;
  internal readonly string User,Domain,Station;
  internal InteractiveUser(int id,int state,string user,string domain,string station){
   Id=id;State=state;User=Clean(user);Domain=Clean(domain);Station=Clean(station);
  }
  static string Clean(string x){return new string((x??"").Where(c=>!char.IsControl(c)).ToArray()).Trim();}
  internal string Account{get{return Domain.Length==0?User:Domain+"\\"+User;}}
  internal string Status{get{
   switch(State){case 0:return "Active";case 1:return "Connected";case 2:return "Connecting";case 3:return "Shadowing";case 4:return "Disconnected";case 5:return "Idle";default:return "Other";}
  }}
 }
 internal static class WindowsSessions {
  [StructLayout(LayoutKind.Sequential)]
  struct SessionInfo {
   public int EnvironmentId,State,SessionId;
   public IntPtr Station,Host,User,Domain,Farm;
  }
  [DllImport("wtsapi32.dll",ExactSpelling=true,CharSet=CharSet.Unicode,SetLastError=true)]
  static extern IntPtr WTSOpenServerW(string server);
  [DllImport("wtsapi32.dll",ExactSpelling=true)]
  static extern void WTSCloseServer(IntPtr server);
  [DllImport("wtsapi32.dll",ExactSpelling=true,SetLastError=true)]
  static extern bool WTSEnumerateSessionsExW(IntPtr server,ref int level,int filter,out IntPtr data,out int count);
  [DllImport("wtsapi32.dll",ExactSpelling=true)]
  static extern bool WTSFreeMemoryExW(int type,IntPtr data,int count);
  internal static SessionReport ReadWindows(string host){
   bool local=string.Equals(host,"localhost",StringComparison.OrdinalIgnoreCase);
   if(!local&&!MachineEntry.ValidHost(host))return SessionReport.Missing;
   IntPtr handle=IntPtr.Zero,data=IntPtr.Zero;int level=1,count=0;
   try{
    if(!local){
     handle=WTSOpenServerW(host);
     if(handle==IntPtr.Zero||handle==new IntPtr(-1))return SessionReport.FromError(Marshal.GetLastWin32Error());
    }
    if(!WTSEnumerateSessionsExW(handle,ref level,0,out data,out count))return SessionReport.FromError(Marshal.GetLastWin32Error());
    if(level!=1||count<0||(data==IntPtr.Zero&&count!=0))return SessionReport.Error("Unavailable","Windows returned an invalid session list.");
    var sessions=new List<InteractiveUser>();int stride=Marshal.SizeOf(typeof(SessionInfo));
    for(int i=0;i<count;i++){
     var row=(SessionInfo)Marshal.PtrToStructure(IntPtr.Add(data,checked(i*stride)),typeof(SessionInfo));
     if(row.SessionId==0||row.User==IntPtr.Zero)continue;
     sessions.Add(new InteractiveUser(row.SessionId,row.State,Marshal.PtrToStringUni(row.User),Marshal.PtrToStringUni(row.Domain),Marshal.PtrToStringUni(row.Station)));
    }
    return SessionReport.Format(sessions);
   }finally{
    if(data!=IntPtr.Zero)WTSFreeMemoryExW(2,data,count);
    if(!local&&handle!=IntPtr.Zero&&handle!=new IntPtr(-1))WTSCloseServer(handle);
   }
  }
  // The native remote call can stall on an unreachable computer. A short-lived
  // copy of powershellGUI lets the parent enforce a deadline without hanging WPF.
  internal static void WriteResult(BinaryWriter writer,SessionReport result){
   writer.Write(result.Caption);writer.Write(result.Summary);writer.Write(result.Detail);writer.Write(result.Ink);
   writer.Write(result.Named==null?-1:result.Named.Length);
   if(result.Named!=null)foreach(var row in result.Named){
    writer.Write(row.Id);writer.Write(row.State);writer.Write(row.User);writer.Write(row.Domain);writer.Write(row.Station);
   }
  }
  internal static SessionReport ReadResult(BinaryReader reader){
   var report=new SessionReport(reader.ReadString(),reader.ReadString(),reader.ReadString(),reader.ReadString());
   int n=reader.ReadInt32();
   if(n < -1 || n > 100000)throw new InvalidDataException("Invalid session count.");
   if(n>=0){
    report.Named=new InteractiveUser[n];
    for(int i=0;i<n;i++)report.Named[i]=new InteractiveUser(reader.ReadInt32(),reader.ReadInt32(),reader.ReadString(),reader.ReadString(),reader.ReadString());
   }
   return report;
  }
  internal static void Worker(string host){
   try{
    var result=ReadWindows(host);
    using(var writer=new BinaryWriter(Console.OpenStandardOutput(),Encoding.UTF8)){
     WriteResult(writer,result);
    }
   }catch{Environment.ExitCode=2;}
  }
  internal static SessionReport ReadBounded(string host){
   if(host!="localhost"&&!MachineEntry.ValidHost(host))return SessionReport.Missing;
   var info=new ProcessStartInfo(typeof(WindowsSessions).Assembly.Location,"--session-report "+host){
    UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,WorkingDirectory=Environment.SystemDirectory
   };
   using(var p=new Process{StartInfo=info}){
    p.Start();
    using(var buffer=new MemoryStream()){
     var read=p.StandardOutput.BaseStream.CopyToAsync(buffer);
     if(!p.WaitForExit(8000)){
      try{p.Kill();}catch(InvalidOperationException){}
      p.WaitForExit(1000);
      return SessionReport.Error("Timed out","Windows did not return session information within eight seconds.");
     }
     if(!read.Wait(1000)||p.ExitCode!=0||buffer.Length==0)return SessionReport.Error("Unavailable","Windows session information is not available.");
     buffer.Position=0;
     using(var reader=new BinaryReader(buffer,Encoding.UTF8)){
      return ReadResult(reader);
     }
    }
   }
  }
 }
 public sealed partial class MachineEntry {
  SessionReport sessions=SessionReport.Pending;
  internal int Generation;
  internal bool DomainHost;
  public SessionReport Sessions{get{return CanConnect?sessions:SessionReport.Missing;}
   internal set{sessions=value;Notify("Sessions");}}
  public string ComputerTip{get{return HostLabel+"\n"+OS+"  ·  AD account "+Status+"\n"+PathText;}}
  void Notify(string name){var handler=PropertyChanged;if(handler!=null)handler(this,new PropertyChangedEventArgs(name));}
  internal void ResetCheck(){Generation++;Sessions=SessionReport.Pending;Network=NetworkResult.Waiting;}
 }
 public partial class Dashboard {
  internal Func<string,SessionReport> ReadSessions=WindowsSessions.ReadBounded;
  int activeReads;
  void QueueSession(MachineEntry item){
   if(activeReads>=3||item.Sessions!=SessionReport.Pending||item.Network.Busy||item.Network==NetworkResult.Waiting)return;
   if(!item.DomainHost){item.Sessions=SessionReport.Error("Outside domain","The computer DNS name is outside the selected domain. Automatic session lookup was skipped.");return;}
   if(!item.Network.Resolved){item.Sessions=SessionReport.Error("Unavailable","The name did not resolve. Verify the DNS entry and retry.");return;}
   ReadOne(item,directoryRows,item.Generation);
  }
  async void ReadOne(MachineEntry item,List<MachineEntry> batch,int version){
   var reader=ReadSessions;
   activeReads++;item.Sessions=SessionReport.Reading;
   SessionReport report;
   await readSlots.WaitAsync();
   try{
    if(ending||batch!=directoryRows||item.Generation!=version)return;
    report=await Task.Run(()=>reader(item.Host));
   }catch(Exception){report=SessionReport.Error("Unavailable","Could not complete the Windows session query.");}
   finally{activeReads--;readSlots.Release();}
   if(ending||batch!=directoryRows||item.Generation!=version)return;
   item.Sessions=new SessionReport(report.Caption,report.Summary,report.Detail+"\r\n\r\nSession check   "+DateTime.Now.ToString("HH:mm:ss"),report.Ink){Named=report.Named};
  }
  void InitDetails(){
   Machines.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler((o,e)=>{
    var button=e.OriginalSource as Button;
    if(button==null||(string)button.Tag!="SessionDetails")return;
    e.Handled=true;var row=button.DataContext as MachineEntry;
    if(row==null||directoryView==null||!directoryView.Contains(row))return;
    Machines.SelectedItem=row;
    StackPanel panel;var w=Dialog(row.Name,out panel);
    Paragraph(panel,row.ComputerTip);
    Paragraph(panel,"IP addresses from DNS","#1755AD");
    var addresses=Entry(panel,row.Network.AddressDetail,64,true);addresses.IsReadOnly=true;
    Paragraph(panel,"Windows sessions","#1755AD");
    var people=Entry(panel,row.Sessions.Detail,158,true);people.IsReadOnly=true;
    AddShadowActions(row,panel,w);
    var close=ActionButton("Close");close.IsCancel=true;close.HorizontalAlignment=HorizontalAlignment.Right;Place(panel,close);
    w.ShowDialog();
   }));
  }
  internal void AddShadowActions(MachineEntry row,StackPanel panel,Window w){
   var active=(row.Sessions.Named??new InteractiveUser[0]).Where(s=>Assistance.Eligible(row,s)).ToArray();
   if(active.Length==0){
    Paragraph(panel,"Shadowing requires an active session and a full DNS name from AD.");
    return;
   }
   var note=Paragraph(panel,"Windows asks the user for permission. Assist requests control. View Only lets you watch without controlling the keyboard or mouse.");
   foreach(var session in active){
    var hit=new UserMatch(row,session);
    Paragraph(panel,hit.Account+"   ·   "+hit.Station,"#174C92").FontWeight=FontWeights.SemiBold;
    var actions=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,2,0,12)};
    Place(panel,actions);
    var assist=ActionButton("Assist");assist.Margin=new Thickness(0);
    assist.Background=ColorOf("#096A60");assist.ToolTip=hit.AssistTip;
    var view=ActionButton("View Only",false);view.ToolTip=hit.ViewTip;
    var checks=ActionButton("Check Assist",false);
    Func<bool> visible=()=>w.IsVisible&&InDirectory;
    assist.Click+=(sender,args)=>OfferHelp(hit,ShadowMode.Assist,note,visible);
    view.Click+=(sender,args)=>OfferHelp(hit,ShadowMode.ViewOnly,note,visible);
    checks.Click+=(sender,args)=>ShowAssistChecks(hit,w);
    Place(actions,assist);Place(actions,view);Place(actions,checks);
   }
  }
 }
}
