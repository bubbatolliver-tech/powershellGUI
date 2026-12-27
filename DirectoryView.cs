using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.DirectoryServices.Protocols;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
[assembly:System.Runtime.CompilerServices.InternalsVisibleTo("Tests")]
namespace PowerShellGuiApp {
 public sealed partial class MachineEntry {
  public string Name{get;private set;}
  public string OS{get;private set;}
  public string Host{get;private set;}
  public string PathText{get;private set;}
  public string Status{get;private set;}
  public bool Fallback{get;private set;}
  public bool CanConnect{get{return Host.Length!=0;}}
  public string HostLabel{get{return CanConnect?Host+(Fallback?"  (inferred)":""):"No usable DNS name";}}
  public int Kind{get;private set;}
  public string Icon{get{return Kind==1?"\uE968":"\uE7F4";}}
  public string StatusBg{get{return Status=="Enabled"?"#DEF5EC":Status=="Disabled"?"#FFF0E3":"#EAF0F8";}}
  public string StatusFg{get{return Status=="Enabled"?"#10634C":Status=="Disabled"?"#974913":"#516980";}}
  internal static bool ValidHost(string name){
   IPAddress addr;
   return !string.IsNullOrWhiteSpace(name)&&Job.ValidName(name)&&name.Contains(".")&&!IPAddress.TryParse(name,out addr)&&!name.EndsWith(".localhost",StringComparison.OrdinalIgnoreCase);
  }
  internal MachineEntry(string name,string dns,string sam,string os,string path,string flags,string domain){
   Name=string.IsNullOrWhiteSpace(name)?sam.TrimEnd('$'):name;
   PathText=path??"";
   OS=string.IsNullOrWhiteSpace(os)?"Unknown":os;
   Kind=OS.IndexOf("Server",StringComparison.OrdinalIgnoreCase)>=0?1:OS.StartsWith("Windows",StringComparison.OrdinalIgnoreCase)?2:3;
   int bits;Status=int.TryParse(flags,out bits)?((bits&2)==0?"Enabled":"Disabled"):"Unknown";
   string host=dns??"";
   if(host.EndsWith("."))host=host.Substring(0,host.Length-1);
   if(string.IsNullOrEmpty(host)){
    string shortName=string.IsNullOrEmpty(sam)?Name:sam.TrimEnd('$');
    if(Job.ValidName(shortName)&&!shortName.Contains(".")){host=shortName+"."+domain;Fallback=true;}
   }else if(!host.Contains(".")&&Job.ValidName(host)){host+="."+domain;Fallback=true;}
   Host=ValidHost(host)?host:"";
   DomainHost=Host.EndsWith("."+domain,StringComparison.OrdinalIgnoreCase);
  }
  public bool Matches(string q,int kind,bool enabled){
   if(enabled&&Status!="Enabled"||kind>0&&Kind!=kind)return false;
   return q.Length==0||Name.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0||OS.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0||Host.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0||PathText.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0;
  }
  internal ProcessStartInfo Desktop(){
   if(!CanConnect||!ValidHost(Host))throw new InvalidOperationException("This computer has no usable DNS name.");
   return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"mstsc.exe"),"/v:"+Host+" /prompt"){UseShellExecute=false,WorkingDirectory=Environment.SystemDirectory};
  }
 }
 internal static class AdInventory {
  static string Value(SearchResultEntry item,string name){
   var field=item.Attributes[name];if(field==null||field.Count==0)return "";
   return (string)field.GetValues(typeof(string))[0];
  }
  internal static List<MachineEntry> Read(string domain,string server,CancellationToken cancel){
   if(!Job.ValidName(domain)||!Job.ValidName(server)||!domain.Contains(".")||!server.EndsWith("."+domain,StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("Use Edit target to select a domain controller in the specified domain.");
   cancel.ThrowIfCancellationRequested();
   try{Dns.GetHostAddresses(server);}catch(System.Net.Sockets.SocketException){throw new IOException("DNS could not resolve "+server+". Check your domain network or VPN and DNS settings. Use Edit target to correct the server, then click Refresh.");}
   cancel.ThrowIfCancellationRequested();
   using(var ldap=new LdapConnection(new LdapDirectoryIdentifier(server,389,true,false))){
    ldap.AuthType=AuthType.Negotiate;ldap.Timeout=TimeSpan.FromSeconds(35);
    ldap.SessionOptions.ProtocolVersion=3;ldap.SessionOptions.Signing=true;ldap.SessionOptions.Sealing=true;
    ldap.SessionOptions.ReferralChasing=ReferralChasingOptions.None;
    ldap.Bind();
    var root=(SearchResponse)ldap.SendRequest(new SearchRequest("","(objectClass=*)",SearchScope.Base,"defaultNamingContext"));
    var baseDn=Job.DN(domain);
    if(root.Entries.Count!=1||!string.Equals(Value(root.Entries[0],"defaultNamingContext"),baseDn,StringComparison.OrdinalIgnoreCase))
      throw new InvalidOperationException("The controller reported a different domain. Verify the domain and server in Edit target.");
    var request=new SearchRequest(baseDn,"(&(objectCategory=computer)(objectClass=computer))",SearchScope.Subtree,
     "name","dNSHostName","sAMAccountName","operatingSystem","userAccountControl");
    var pages=new PageResultRequestControl(500){IsCritical=true};
    request.Controls.Add(pages);
    var results=new List<MachineEntry>();
    do{
     cancel.ThrowIfCancellationRequested();
     var reply=(SearchResponse)ldap.SendRequest(request);
     cancel.ThrowIfCancellationRequested();
     foreach(SearchResultEntry e in reply.Entries){
      results.Add(new MachineEntry(Value(e,"name"),Value(e,"dNSHostName"),Value(e,"sAMAccountName"),Value(e,"operatingSystem"),e.DistinguishedName,Value(e,"userAccountControl"),domain));
     }
     var page=reply.Controls.OfType<PageResultResponseControl>().FirstOrDefault();
     if(page==null)throw new InvalidOperationException("The controller did not return the expected paging information. Refresh to retry.");
     pages.Cookie=page.Cookie;
    }while(pages.Cookie!=null&&pages.Cookie.Length>0);
    results.Sort((a,b)=>StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name));
    return results;
   }
  }
 }
 public partial class Dashboard {
  internal const string DirectoryTab="AD computers";
  internal Action<ProcessStartInfo> StartClient=info=>{using(var p=Process.Start(info)){if(p==null)throw new InvalidOperationException("Remote Desktop did not start.");}};
  internal Func<string,string,CancellationToken,List<MachineEntry>> FetchDirectory=AdInventory.Read;
  internal bool DirectoryBusy {get{return loading!=null;}}
  CancellationTokenSource loading;
  List<MachineEntry> directoryRows;
  ListCollectionView directoryView;
  string failure="",updated="";
  DataGrid Machines{get{return Get<DataGrid>("Machines");}}
  bool InDirectory{get{return section==DirectoryTab;}}
  void InitDirectory(bool start){
   InitNetwork();InitDetails();InitLookup();
   Btn("ManualDesktop").Click+=(o,e)=>Start(jobs.First(j=>j.Desktop));
   Btn("SyncComputers").Click+=(o,e)=>{if(DirectoryBusy)CancelDirectory();else RefreshDirectory();};
   Btn("ClearDirectory").Click+=(o,e)=>Box("ComputerSearch").Clear();
   Box("ComputerSearch").TextChanged+=(o,e)=>FilterDirectory();
   Get<ComboBox>("OsFilter").SelectionChanged+=(o,e)=>FilterDirectory();
   var enabled=Get<CheckBox>("OnlyEnabled");enabled.Checked+=(o,e)=>FilterDirectory();enabled.Unchecked+=(o,e)=>FilterDirectory();
   Machines.SizeChanged+=(o,e)=>{
    if(!e.WidthChanged||e.NewSize.Width<480)return;
    double space=Math.Floor(e.NewSize.Width)-SystemParameters.VerticalScrollBarWidth-4;
    bool ip=space>=730,os=space>=970,account=space>=820||(!ip&&space>=630);
    Machines.Columns[1].Visibility=ip?Visibility.Visible:Visibility.Collapsed;
    Machines.Tag=ip?"Wide":"Compact";
    Machines.Columns[4].Visibility=os?Visibility.Visible:Visibility.Collapsed;
    Machines.Columns[5].Visibility=account?Visibility.Visible:Visibility.Collapsed;
    double rest=space-106-106-(ip?142:0)-(account?105:0);
    double osWidth=os?Math.Max(130,Math.Floor(rest*.29)):0;
    if(os)Machines.Columns[4].Width=new DataGridLength(osWidth);
    rest-=osWidth;
    double name=Math.Max(174,Math.Floor(rest*.54));
    Machines.Columns[0].Width=new DataGridLength(name);
    Machines.Columns[3].Width=new DataGridLength(Math.Max(140,rest-name));
   };
   Machines.SelectionChanged+=(o,e)=>Selection();
   Btn("ConnectSelected").Click+=(o,e)=>LaunchSelected();
   Machines.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler((o,e)=>{
    var button=e.OriginalSource as Button;
    if(button==null||(string)button.Tag!="LaunchDesktop")return;
    var entry=button.DataContext as MachineEntry;
    if(entry==null||directoryView==null||!directoryView.Contains(entry))return;
    Machines.SelectedItem=entry;e.Handled=true;LaunchSelected();
   }));
   Machines.PreviewKeyDown+=(o,e)=>{
    if(e.Key==Key.Enter&&!(Keyboard.FocusedElement is Button)){e.Handled=true;if(!e.IsRepeat)LaunchSelected();}
   };
   Win.Closing+=(o,e)=>{if(loading!=null){loading.Cancel();loading=null;}};
   if(start){section=DirectoryTab;Win.Loaded+=(o,e)=>RefreshDirectory();}
   Selection();
  }
  void DirectoryVisibility(){
   LookupVisibility();
   Get<Grid>("DirectoryView").Visibility=InDirectory?Visibility.Visible:Visibility.Collapsed;
   for(int i=1;i<5;i++)main.Children[i].Visibility=InDirectory||InLookup?Visibility.Hidden:Visibility.Visible;
   if((InDirectory||InLookup)&&directoryRows==null&&failure.Length==0&&!DirectoryBusy&&Win.IsLoaded)RefreshDirectory();
  }
  void CancelDirectory(){
   var c=loading;loading=null;if(c!=null)c.Cancel();
   failure="Loading stopped. Click Refresh to try again.";FilterDirectory();
  }
  void ClearDirectoryTarget(){
   EndLookup();
   if(loading!=null)CancelDirectory();
   failure="";updated="";directoryRows=null;directoryView=null;Machines.ItemsSource=null;
   Box("ComputerSearch").Clear();Get<ComboBox>("OsFilter").SelectedIndex=0;Get<CheckBox>("OnlyEnabled").IsChecked=false;
   RefreshDirectory();
  }
  internal async void RefreshDirectory(){
   if(DirectoryBusy)return;
   var request=loading=new CancellationTokenSource();var token=request.Token;
   string d=domain,dc=server;
   failure="";updated="";directoryRows=null;directoryView=null;Machines.ItemsSource=null;
   Label("DirectoryMessage").Text="Click a user for all sessions and IPs. Click a network status to recheck this computer.";Label("DirectoryMessage").Foreground=ColorOf("#536D8B");
   FilterDirectory();
   try{
    var rows=await Task.Run(()=>FetchDirectory(d,dc,token),token);
    if(request!=loading||token.IsCancellationRequested)return;
    directoryRows=rows;directoryView=new ListCollectionView(rows);Machines.ItemsSource=directoryView;
    updated=DateTime.Now.ToString("HH:mm:ss");
   }catch(Exception ex){
    if(request!=loading)return;
    failure=ex.Message;
    if(ex is LdapException||ex is DirectoryOperationException)failure+=" Check the server, domain connection and your Windows account's directory access, then click Refresh.";
   }finally{
    if(request==loading){loading=null;FilterDirectory();}
    request.Dispose();
   }
  }
  void FilterDirectory(){
   string q=Box("ComputerSearch").Text.Trim();var kind=Get<ComboBox>("OsFilter").SelectedIndex;
   bool enabled=Get<CheckBox>("OnlyEnabled").IsChecked==true;
   Label("DirectoryHint").Visibility=q.Length==0?Visibility.Visible:Visibility.Collapsed;
   Btn("ClearDirectory").Visibility=q.Length==0?Visibility.Collapsed:Visibility.Visible;
   if(directoryView!=null){
    Machines.SelectedItem=null;
    directoryView.Filter=obj=>((MachineEntry)obj).Matches(q,kind,enabled);
   }
   int total=directoryRows==null?0:directoryRows.Count,shown=directoryView==null?0:directoryView.Count;
   Label("SyncText").Text=DirectoryBusy?"Cancel":"Refresh";
   Label("DirectorySummary").Text=DirectoryBusy?"Loading from "+server:failure.Length>0?"Directory unavailable":string.Format("{0:N0} of {1:N0} computers   ·   Updated {2}",shown,total,updated);
   Get<StackPanel>("DirectoryNotice").Visibility=shown==0?Visibility.Visible:Visibility.Collapsed;
   Get<ProgressBar>("DirectoryProgress").Visibility=DirectoryBusy?Visibility.Visible:Visibility.Collapsed;
   Label("NoticeIcon").Text=DirectoryBusy?"\uE895":failure.Length>0?"\uE7BA":"\uE721";
   Label("NoticeTitle").Text=DirectoryBusy?"Reading Active Directory":failure.Length>0?"Couldn’t load computers":total==0?"No computer accounts returned":"No matching computers";
   Label("NoticeBody").Text=DirectoryBusy?"Retrieving computer accounts across all organizational units.":failure.Length>0?failure:total==0?"Verify the selected domain and your access, then click Refresh.":"Clear the search or change the filters.";
   Selection();if(InLookup)ReadyLookup();
  }
  void Selection(){
   Label("DirectoryMessage").Text="Click a user for all sessions and IPs. Click a network status to recheck this computer.";
   Label("DirectoryMessage").Foreground=ColorOf("#536D8B");
   var row=Machines.SelectedItem as MachineEntry;
   Btn("ConnectSelected").IsEnabled=!DirectoryBusy&&row!=null&&row.CanConnect;
   Label("SelectedName").Text=row==null?"Select a computer":row.Name+"   ·   "+row.HostLabel;
   Label("SelectedPath").Text=row==null?"Click Connect in a row to open Windows Remote Desktop.":row.PathText;
   Label("SelectedPath").ToolTip=row==null?null:row.PathText;Label("SelectedName").ToolTip=row==null?null:row.HostLabel;
  }
  void LaunchSelected(){
   var row=Machines.SelectedItem as MachineEntry;
   if(DirectoryBusy||row==null||!row.CanConnect||directoryView==null||!directoryView.Contains(row))return;
   var msg=Label("DirectoryMessage");
   try{
    StartClient(row.Desktop());
    msg.Foreground=ColorOf("#11654F");msg.Text="Remote Desktop opened for "+row.Host+". Complete sign-in in Windows.";
   }catch(Exception ex){msg.Foreground=ColorOf("#9C3327");msg.Text="Unable to launch Remote Desktop. "+ex.Message;}
  }
 }
}
