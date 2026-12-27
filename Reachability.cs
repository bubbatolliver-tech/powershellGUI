using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace PowerShellGuiApp {
 public sealed class NetworkResult {
  string[] addresses=new string[0];
  internal bool Resolved{get{return addresses.Length!=0;}}
  public string Address{get{return Resolved?addresses[0]:Busy||Label=="Pending"?"Checking…":"Unavailable";}}
  public string AddressNote{get{return !Resolved?"":addresses.Length>1?"+"+(addresses.Length-1)+" more":addresses[0].Contains(":")?"IPv6":"IPv4";}}
  public string AddressDetail{get{return Resolved?string.Join("\r\n",addresses):Tip;}}
  internal NetworkResult WithAddresses(params string[] values){var copy=(NetworkResult)MemberwiseClone();copy.addresses=values;return copy;}
  public string Label {get;private set;}
  public string Dot {get;private set;}
  public string Ink {get;private set;}
  public string Tip {get;private set;}
  internal readonly DateTime CheckedUtc;
  internal readonly bool Busy;
  NetworkResult(string label,string dot,string ink,string tip,bool busy,bool done){
   Label=label;Dot=dot;Ink=ink;Busy=busy;
   CheckedUtc=done?DateTime.UtcNow:DateTime.MinValue;
   Tip=tip+(done?"\nChecked "+CheckedUtc.ToLocalTime().ToString("HH:mm:ss")+". Click to check again.":"");
  }
  internal static readonly NetworkResult Waiting=new NetworkResult("Pending","#97A5B8","#546781","Waiting for a ping check.",false,false);
  internal static readonly NetworkResult Checking=new NetworkResult("Checking","#879BB7","#546781","Checking for an ICMP echo reply.",true,false);
  internal static readonly NetworkResult Missing=new NetworkResult("Unknown","#98A4B4","#596B80","No usable DNS name in Active Directory.",false,false);
  internal static NetworkResult Success(long ms){return new NetworkResult("Online","#0BA669","#086442","Ping reply in "+ms+" ms. RDP access is checked by Windows when you connect.",false,true);}
  internal static NetworkResult Silent(){return new NetworkResult("No reply","#DC3545","#AC2336","No ping reply after two attempts. This computer may be offline or blocking ping.",false,true);}
  internal static NetworkResult Unknown(string reason){return new NetworkResult("Unknown","#98A4B4","#596B80",reason,false,true);}
  internal static NetworkResult PingHost(string host){
   if(!MachineEntry.ValidHost(host))return Missing;
   IPAddress[] ips;
   try{ips=Dns.GetHostAddresses(host);}
   catch(SocketException){return Unknown("DNS could not resolve this computer.");}
   var targets=ips.Where(a=>a.AddressFamily==AddressFamily.InterNetwork || a.AddressFamily==AddressFamily.InterNetworkV6)
       .OrderBy(a=>a.AddressFamily==AddressFamily.InterNetwork?0:1).Distinct().ToArray();
   if(targets.Length==0)return Unknown("No usable network address was returned.");
   var names=targets.Select(x=>x.ToString()).ToArray();
   try{using(var ping=new Ping()){
    return TryTwice(attempt=>{
     var reply=ping.Send(targets[attempt%targets.Length],1200);
     if(reply==null)return null;
     switch(reply.Status){
      case IPStatus.Success:return Success(reply.RoundtripTime);
      case IPStatus.TimedOut:case IPStatus.DestinationHostUnreachable:case IPStatus.DestinationNetworkUnreachable:return null;
      default:return Unknown("Windows reported "+reply.Status+".");
     }
    }).WithAddresses(names);
   }}catch(Exception){return Unknown("Ping unavailable.").WithAddresses(names);}
  }
  internal static NetworkResult TryTwice(Func<int,NetworkResult> probe){
   NetworkResult error=null;
   for(int i=0;i<2;i++){
    try{
     var reply=probe(i);
     if(reply!=null){if(reply.Label=="Online")return reply;error=reply;}
    }catch(PingException){error=Unknown("Windows could not send a ping. Check local permissions and network access.");}
   }
   return error??Silent();
  }
 }
 public sealed partial class MachineEntry : INotifyPropertyChanged {
  public event PropertyChangedEventHandler PropertyChanged;
  NetworkResult network=NetworkResult.Waiting;
  public NetworkResult Network {
   get{return CanConnect?network:NetworkResult.Missing;}
   internal set{
    network=value;
    var handler=PropertyChanged;if(handler!=null)handler(this,new PropertyChangedEventArgs("Network"));
   }
  }
 }
 public partial class Dashboard {
  const int MaxChecks=4;
  readonly HashSet<DataGridRow> realized=new HashSet<DataGridRow>();
  readonly DispatcherTimer heartbeat=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(450)};
  int activeChecks;
  bool ending;
  internal Func<string,NetworkResult> CheckComputer=NetworkResult.PingHost;
  void InitNetwork(){
   Machines.LoadingRow+=(o,e)=>realized.Add(e.Row);
   Machines.UnloadingRow+=(o,e)=>realized.Remove(e.Row);
   Machines.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler((o,e)=>{
    var b=e.OriginalSource as Button;
    if(b==null||(string)b.Tag!="CheckNetwork")return;
    e.Handled=true;
    var item=b.DataContext as MachineEntry;
    if(item==null||!item.CanConnect||item.Network.Busy||directoryView==null||!directoryView.Contains(item))return;
    Machines.SelectedItem=item;
    item.ResetCheck();
    CheckVisible();
   }));
   heartbeat.Tick+=(o,e)=>CheckVisible();
   Win.Loaded+=(o,e)=>heartbeat.Start();
   Win.Closing+=(o,e)=>{ending=true;heartbeat.Stop();realized.Clear();};
  }
  internal void CheckVisible(){
   if(ending||!InDirectory||DirectoryBusy||directoryView==null||Win.WindowState==WindowState.Minimized)return;
   var selected=Machines.SelectedItem as MachineEntry;
   var candidates=new List<MachineEntry>();
   foreach(var row in realized){
    var item=row.Item as MachineEntry;
    if(item==null||!item.CanConnect||item.Network.Busy||!Machines.IsAncestorOf(row)||row.ActualHeight<1)continue;
    double y=row.TranslatePoint(new Point(0,0),Machines).Y;
    if(y>=Machines.ActualHeight||y+row.ActualHeight<=Machines.ColumnHeaderHeight)continue;
    if(item.Network.CheckedUtc!=DateTime.MinValue){
     var age=DateTime.UtcNow-item.Network.CheckedUtc;
     if(age.TotalSeconds>=0&&age.TotalSeconds<60){QueueSession(item);continue;}
     item.ResetCheck();
    }
    if(item==selected)candidates.Insert(0,item);else candidates.Add(item);
   }
   foreach(var item in candidates){
    if(activeChecks>=MaxChecks)break;
    if(!item.Network.Busy)CheckOne(item,directoryRows);
   }
  }
  async void CheckOne(MachineEntry item,List<MachineEntry> batch){
   item.Network=NetworkResult.Checking;activeChecks++;
   NetworkResult result;
   var check=CheckComputer;
   try{result=await Task.Run(()=>check(item.Host));}
   catch(Exception){result=NetworkResult.Unknown("Network check unavailable on this PC.");}
   finally{activeChecks--;}
   if(ending||!ReferenceEquals(batch,directoryRows))return;
   item.Network=result??NetworkResult.Unknown("No status available.");
  }
 }
}
