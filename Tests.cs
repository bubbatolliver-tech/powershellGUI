using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Windows.Threading;
using System.Security.Principal;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using PowerShellGuiApp;
class Tests {
 static Dashboard dash;
 static void Snap(string path,int w,int h){
  var root=(Grid)dash.Win.Content;root.Width=w;root.Height=h;
  root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));root.UpdateLayout();
  var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(root);
  var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using(var file=File.Create(path))png.Save(file);
 }
 static int step=-4,netStep,probeCount;
 static int sessionChecks;
 static SessionReport FakeSessions(string host){
  System.Threading.Interlocked.Increment(ref sessionChecks);
  if(host=="lab-old-01.example.org")throw new Exception("Unexpected missing DNS lookup");
  if(host=="lab-dc-01.example.org")return SessionReport.FromError(5);
  if(host=="lab-app-05.example.org")return SessionReport.Format(new[]{
    new InteractiveUser(3,4,"mchen","LAB",""),new InteractiveUser(2,0,"jsmith","LAB","RDP-Tcp#1")});
  if(host=="lab-print-01.example.org"||host=="ws-1247.example.org")return SessionReport.Format(new InteractiveUser[0]);
  if(host=="lab-desk-02.example.org"||host=="ws-1248.example.org")return SessionReport.Format(new[]{new InteractiveUser(5,4,"mrivera","LAB","")});
  return SessionReport.Format(new[]{new InteractiveUser(1,0,"akhan","LAB","Console")});
 }
 static int lookupStep,queried;
 static int preparedLookup;
 static bool LookupLayout(DataGrid grid,int w,int h){
  // WPF recalculates star column widths on the dispatcher after a resize.
  if(preparedLookup!=lookupStep){
   var root=(Grid)dash.Win.Content;root.Width=w;root.Height=h;
   root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));root.UpdateLayout();
   preparedLookup=lookupStep;return false;
  }
  if(grid.Columns.Sum(c=>c.ActualWidth)>grid.ActualWidth+1)throw new Exception("Connect column is out of view");
  return true;
 }
 static SessionReport LookupSessions(string host){
  host=host.ToLowerInvariant();
  System.Threading.Interlocked.Increment(ref queried);
  if(host=="ws-0975.example.org")return SessionReport.Format(new[]{
    new InteractiveUser(7,0,"MCHEN","LAB","Console"),new InteractiveUser(2,4,"mchen","LAB","")});
  if(host=="ws-1249.example.org")return SessionReport.Format(new[]{new InteractiveUser(4,0,"mchen","OTHER","RDP-Tcp#3")});
  if(host=="ws-0567.example.org")return SessionReport.Format(new[]{new InteractiveUser(2,0,"mchen2","LAB","Console")});
  if(host=="lab-old-01.example.org")return SessionReport.Error("Timed out","Test timeout");
  if(host=="lab-dc-01.example.org")return SessionReport.FromError(5);
  if(host=="lab-app-05.example.org")return FakeSessions(host);
  return SessionReport.Format(new InteractiveUser[0]);
 }
 static void TestNames(){
  var q=new AccountQuery("  lab\\McHen  ");var person=new InteractiveUser(3,0,"mchen","LAB","");
  for(int state=1;state<=9;state++)
   if(q.Matches(new InteractiveUser(3,state,"mchen","LAB","")))throw new Exception("Inactive state matched "+state);
  if(!q.Matches(person)||new AccountQuery("TEST\\mchen").Matches(person)||new AccountQuery("mc").Matches(person)||!new AccountQuery("MCHEN").Matches(person))throw new Exception("Lookup name matching");
  foreach(string bad in new[]{" ","*","LAB\\","a\\b\\c","user@example.org","?","\\name"}){
   try{new AccountQuery(bad);throw new Exception("Bad query accepted");}catch(ArgumentException){}
  }
  using(var m=new MemoryStream()){
   var w=new BinaryWriter(m);
   WindowsSessions.WriteResult(w,LookupSessions("lab-app-05.example.org"));
   WindowsSessions.WriteResult(w,SessionReport.FromError(5));
   WindowsSessions.WriteResult(w,SessionReport.Format(new InteractiveUser[0]));
   w.Flush();m.Position=0;var rd=new BinaryReader(m);
   var rows=WindowsSessions.ReadResult(rd).Named;
   if(rows.Length!=2||rows.Any(q.Matches)||!rows.Any(new AccountQuery("jsmith").Matches)||WindowsSessions.ReadResult(rd).Named!=null||WindowsSessions.ReadResult(rd).Named.Length!=0)throw new Exception("Structured session records");
  }
  Console.WriteLine("Verified exact names, domain handling, secondary sessions and structured records.");
 }
 static int assistPhase,offers,reads;
 static Window diagnostic;
 static int checks;
 static void TestDiagnosticPanel(Button button){
  new System.Windows.Interop.WindowInteropHelper(dash.Win).EnsureHandle();
  dash.RunAssistChecks=pc=>{
   if(pc.Name!="WS-0975")throw new Exception("Wrong diagnostic target");
   checks++;
   return System.Threading.Tasks.Task.FromResult("Simulated shadow policy");
  };
  dash.PresentAssistChecks=dialog=>{
   diagnostic=dialog;
   dialog.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
  };
  Click(button);
 }
 static async System.Threading.Tasks.Task TestAssistChecks(){
  var pc=new MachineEntry("Desk","desk.example.org","Desk$","Windows","","4096","example.org");
  var skip=new MachineEntry("Other","desk.external.org","Other$","Windows","","4096","example.org");
  if(!AssistChecks.Evaluate(1).Contains("control with")||
     !AssistChecks.Evaluate(3).Contains("View Only")||
     !AssistChecks.Evaluate(2).Contains("without consent")||
     !AssistChecks.Evaluate(4).Contains("without consent")||
     !AssistChecks.Evaluate(0).Contains("disables")||
     !AssistChecks.Evaluate(-1).Contains("No computer"))throw new Exception("Shadow policy reporting");
  int calls=0;
  Func<string,int> read=h=>{calls++;return h=="desk.example.org"?1:0;};
  await AssistChecks.Remote(skip,read);
  if(calls!=0)throw new Exception("Unexpected remote policy query");
  var result=await AssistChecks.Remote(pc,h=>{throw new UnauthorizedAccessException();});
  if(!result.Contains("unverified"))throw new Exception("Registry denial");
  result=await AssistChecks.Remote(pc,h=>{throw new IOException();});
  if(!result.Contains("unverified"))throw new Exception("Unavailable registry");
  result=await AssistChecks.Remote(pc,read);
  if(calls!=1||!result.Contains("control with"))throw new Exception("Wrong target policy");
  Console.WriteLine("Checked shadow modes, unavailable registry and invalid targets.");
 }
 static void TestAssistance(){
  var pc=new MachineEntry("Desk","desk.example.org","Desk$","Windows","","4096","example.org");
  var user=new InteractiveUser(19,0,"test","LAB","Console");
  var hit=new UserMatch(pc,user);
  var ok=SessionReport.Format(new[]{user});
  var multi=SessionReport.Format(new[]{new InteractiveUser(9,0,"guest","LAB","RDP"),user});
  foreach(var mode in new[]{ShadowMode.Assist,ShadowMode.ViewOnly}){
   var offer=Assistance.Prepare(hit,multi,mode);
   var exact="/v:desk.example.org /shadow:19"+(mode==ShadowMode.Assist?" /control":"");
   if(offer.FileName!=Path.Combine(Environment.SystemDirectory,"mstsc.exe")||offer.UseShellExecute||
      offer.WorkingDirectory!=Environment.SystemDirectory||offer.Arguments!=exact)throw new Exception("Incorrect shadow command");
  }
  try{Assistance.Prepare(hit,ok,(ShadowMode)9);throw new Exception("Invalid mode");}catch(ArgumentOutOfRangeException){}
  foreach(int code in new[]{5,740,1260}){
   var error=Assistance.LaunchError(new System.ComponentModel.Win32Exception(code));
   if(!error.Contains("this PC")||!error.Contains(code.ToString()))throw new Exception("Missing local launch diagnostics");
  }
  Action<UserMatch,SessionReport> reject=(choice,report)=>{
   foreach(var mode in new[]{ShadowMode.Assist,ShadowMode.ViewOnly})try{Assistance.Prepare(choice,report,mode);throw new Exception("Unsafe offer");}catch(InvalidOperationException){}
  };
  reject(hit,null);reject(hit,SessionReport.FromError(5));reject(hit,SessionReport.Format(new InteractiveUser[0]));
  reject(hit,SessionReport.Format(new[]{user,new InteractiveUser(19,0,"guest","LAB","RDP")}));
  reject(new UserMatch(pc,new InteractiveUser(0,0,"test","LAB","Console")),ok);
  foreach(var changed in new[]{new InteractiveUser(19,4,"test","LAB","Console"),new InteractiveUser(19,0,"other","LAB","Console"),
   new InteractiveUser(18,0,"test","LAB","Console"),new InteractiveUser(19,0,"test","OTHER","Console"),new InteractiveUser(19,0,"test","LAB","RDP")})
   reject(hit,SessionReport.Format(new[]{changed}));
  reject(new UserMatch(pc,new InteractiveUser(19,4,"test","LAB","Console")),ok);
  foreach(string host in new[]{"bad /other","desk.other.org","localhost","desk.example.org /x"})
   reject(new UserMatch(new MachineEntry("X",host,"X$","Windows","","4096","example.org"),user),ok);
  Console.WriteLine("Assistance refused changed, ambiguous, inactive, unverified and out-of-domain targets.");
 }
 static void LookupTests(){
  var listing=(DataGrid)dash.Win.FindName("UserResults");
  var q=(TextBox)dash.Win.FindName("SessionQuery");
  var go=(Button)dash.Win.FindName("FindNow");
  var scope=(ComboBox)dash.Win.FindName("LookupScope");
  if(dash.Looking)return;
  if(lookupStep==1){
   if((assistPhase==0&&queried!=1256)||listing.Items.Count!=2||listing.Items.Cast<UserMatch>().Any(r=>r.State!="Active"))throw new Exception("Off-screen active matches expected 2, got "+listing.Items.Count+" ("+queried+" checks)");
   string coverage=((TextBlock)dash.Win.FindName("UserCoverage")).Text;
   if(!coverage.Contains("1 access denied")||!coverage.Contains("1 unavailable")||!coverage.Contains("1 skipped"))throw new Exception(coverage);
   if(!LookupLayout(listing,1150,790))return;
   if(dash.OfferingHelp)return;
   var assist=Find<Button>(listing,b=>(string)b.Tag=="AssistMatch"&&((UserMatch)b.DataContext).Computer.Name=="WS-0975");
   if(assistPhase==0){
    listing.SelectedIndex=0;
    Snap("lookup.png",1150,790);
    TestDiagnosticPanel((Button)dash.Win.FindName("CheckAssist"));
    assistPhase=-2;return;
   }
   if(assistPhase==-2){
    if(checks==0)return;
    var panel=(StackPanel)((ScrollViewer)diagnostic.Content).Content;
    if(checks!=1||!panel.Children.OfType<TextBlock>().Any(t=>t.Text=="Simulated shadow policy")||offers!=0||launches!=3)throw new Exception("Check Assist result");
    diagnostic.Close();
    var view=Find<Button>(listing,b=>(string)b.Tag=="ViewMatch"&&((UserMatch)b.DataContext).Computer.Name=="WS-1249");
    dash.ReadSessions=h=>{reads++;return LookupSessions(h);};
    Click(view);Click(view);assistPhase=-1;return;
   }
   if(assistPhase==-1){
    if(offers!=1||reads!=1||launches!=3)throw new Exception("View Only target or duplicate suppression");
    if(!((TextBlock)dash.Win.FindName("UserNote")).Text.Contains("View Only opened"))throw new Exception("View Only status");
    Click(assist);Click(assist);assistPhase=1;return;
   }
   if(offers!=2||launches!=3)throw new Exception("Unexpected assistance or RDP launch");
   if(assistPhase==1){
    if(reads!=2)throw new Exception("Duplicate query or stale session");
    dash.ReadSessions=h=>SessionReport.FromError(5);
    Click(assist);assistPhase++;return;
   }
   if(assistPhase==2){
    if(!((TextBlock)dash.Win.FindName("UserNote")).Text.Contains("unavailable"))throw new Exception("Missing denied status");
    dash.ReadSessions=LookupSessions;
    dash.StartAssistance=info=>{throw new System.ComponentModel.Win32Exception(1223);};
    Click(assist);assistPhase++;return;
   }
   if(assistPhase==3){
    if(!((TextBlock)dash.Win.FindName("UserNote")).Text.Contains("canceled on this PC"))throw new Exception("Windows cancellation missing");
    dash.StartAssistance=info=>{throw new System.ComponentModel.Win32Exception(740);};
    Click(assist);assistPhase++;return;
   }
   if(assistPhase==4){
    if(!((TextBlock)dash.Win.FindName("UserNote")).Text.Contains("this PC (740)"))throw new Exception("Elevation diagnostics missing");
    Console.WriteLine("Verified direct MSTSC launch, local error 740 and Windows cancellation with no fallback.");
    dash.StartAssistance=info=>{offers++;};
    dash.ReadSessions=h=>{System.Threading.Thread.Sleep(200);return LookupSessions(h);};
    Click(assist);assistPhase++;
   }
   var top=(UserMatch)listing.Items[0];var last=(UserMatch)listing.Items[1];
   if(top.State!="Active"||last.State!="Active"||last.Computer.Name!="WS-1249")throw new Exception("Active-only ordering");
   q.Text="LAB\\mchen";if(listing.Items.Count!=0)throw new Exception("Stale matches");
   lookupStep=10;return;
  }
  if(lookupStep==10){
   if(dash.OfferingHelp)return;
   if(offers!=2||launches!=3)throw new Exception("Late assistance after search changed");
   Console.WriteLine("Verified Assist and View Only buttons, correct host, fresh read, duplicate suppression, denied access and cancellation. Launch intercepted.");
   dash.ReadSessions=LookupSessions;lookupStep=1;
   Click(go);lookupStep++;return;
  }
  if(lookupStep==2){
   if(listing.Items.Count!=1||listing.Items.Cast<UserMatch>().Any(r=>!r.Account.StartsWith("LAB\\")||r.State!="Active"))throw new Exception("Qualified name handling");
   if(!LookupLayout(listing,875,585))return;
   listing.SelectedIndex=0;Snap("lookup-small.png",875,585);
   Click(Find<Button>(listing,b=>(string)b.Tag=="ConnectMatch"&&((UserMatch)b.DataContext).Computer.Name=="WS-0975"));
   if(captured!="/v:ws-0975.example.org /prompt"||launches!=4)throw new Exception("Off-screen RDP routing");
   q.Text="mchen";scope.SelectedIndex=1;queried=0;Click(go);lookupStep++;return;
  }
  if(lookupStep==3){
   if(listing.Items.Count!=1||queried!=10||((UserMatch)listing.Items[0]).Computer.Name!="WS-1249")throw new Exception("Filtered scope "+listing.Items.Count+" "+queried);
   Click(Find<Button>(listing,b=>(string)b.Tag=="ConnectMatch"&&((UserMatch)b.DataContext).State=="Active"));
   if(captured!="/v:ws-1249.example.org /prompt"||launches!=5)throw new Exception("Filtered RDP target");
   q.Text="nobody";Click(go);lookupStep++;return;
  }
  if(lookupStep==4){
   if(listing.Items.Count!=0||!((TextBlock)dash.Win.FindName("UserEmptyTitle")).Text.Contains("No active"))throw new Exception("Empty results");
   scope.SelectedIndex=0;q.Text="mchen";
   dash.ReadSessions=h=>{System.Threading.Thread.Sleep(60);return FakeSessions("lab-app-05.example.org");};
   Click(go);Click(go);if(dash.Looking)throw new Exception("Stop failed");lookupStep++;return;
  }
  if(listing.Items.Count!=0||!((TextBlock)dash.Win.FindName("UserProgress")).Text.Contains("Stopped"))throw new Exception("Late result after stop");
  Click((Button)dash.Win.FindName("BackToComputers"));
  if(q.Text!=""||listing.Items.Count!=0)throw new Exception("Lookup data not cleared");
  ((TextBox)dash.Win.FindName("ComputerSearch")).Clear();Click(Nav("Quick access"));dash.ReadSessions=FakeSessions;
  Console.WriteLine("Verified 1,257 records, partial coverage, active-only, qualified and filtered results, no matches, stop, stale results, and one-click RDP. All launches intercepted.");
  lookupStep=0;step=0;
 }
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
 static extern IntPtr FindResource(IntPtr module,IntPtr name,IntPtr type);
 [DllImport("kernel32.dll")] static extern IntPtr LoadResource(IntPtr module,IntPtr resource);
 [DllImport("kernel32.dll")] static extern IntPtr LockResource(IntPtr data);
 [DllImport("kernel32.dll")] static extern int SizeofResource(IntPtr module,IntPtr resource);
 [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
 static void TestAdministratorManifest(){
  // Read the actual RT_MANIFEST resource in the compiled app without starting it.
  var module=LoadLibraryEx(typeof(Dashboard).Assembly.Location,IntPtr.Zero,2);
  if(module==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
  try{
   var resource=FindResource(module,new IntPtr(1),new IntPtr(24));
   if(resource==IntPtr.Zero)throw new Exception("Missing application manifest");
   var bytes=new byte[SizeofResource(module,resource)];
   var ptr=LockResource(LoadResource(module,resource));
   if(bytes.Length==0||ptr==IntPtr.Zero)throw new Exception("Cannot read application manifest");
   Marshal.Copy(ptr,bytes,0,bytes.Length);
   var doc=new System.Xml.XmlDocument();
   using(var stream=new MemoryStream(bytes))doc.Load(stream);
   var levels=doc.GetElementsByTagName("requestedExecutionLevel","urn:schemas-microsoft-com:asm.v3");
   if(levels.Count!=1||levels[0].Attributes["level"].Value!="requireAdministrator"||levels[0].Attributes["uiAccess"].Value!="false")
    throw new Exception("Unexpected execution level");
   Console.WriteLine("Verified embedded Windows manifest: requireAdministrator, uiAccess=false.");
  }finally{FreeLibrary(module);}
 }
 static void TestSessions(){
  TestAdministratorManifest();
  TestAssistChecks().GetAwaiter().GetResult();
  TestAssistance();
  TestNames();
  var r=FakeSessions("lab-app-05.example.org");
  if(!r.Detail.Contains("LAB\\mchen")||!r.Detail.Contains("LAB\\jsmith")||!r.Caption.StartsWith("jsmith")||r.Summary!="1 active / 2 sessions")throw new Exception("Multiple session handling");
  if(SessionReport.Format(new[]{new InteractiveUser(0,0,"service","LAB","Services"),new InteractiveUser(1,0,"","","")}).Caption!="None visible")throw new Exception("Unexpected interactive logon");
  if(SessionReport.FromError(5).Caption!="Access denied"||SessionReport.FromError(1722).Caption!="Unavailable")throw new Exception("Error reporting");
  var noDns=new MachineEntry("App","out.other.example","APP$","Windows Server","","4096","example.org");
  if(noDns.DomainHost)throw new Exception("Domain boundary");
  // A non-elevated test runner cannot start the admin-only worker directly.
  // Verify the Windows elevation boundary without bringing up a UAC dialog.
  bool elevated=new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
  if(!elevated){
   try{WindowsSessions.ReadBounded("localhost");throw new Exception("Expected Windows to require elevation");}
   catch(System.ComponentModel.Win32Exception ex){
    if(ex.NativeErrorCode!=740)throw;
    Console.WriteLine("Windows requires elevation for the compiled EXE (740). Elevated worker integration not run.");
   }
  }else{
   var direct=WindowsSessions.ReadWindows("localhost");var child=WindowsSessions.ReadBounded("localhost");
   Console.WriteLine("Local session query returned "+(child.Summary=="Unverified"?"unverified ("+child.Caption+")":"a Windows session result")+". Names withheld.");
   if(direct.Caption!=child.Caption||direct.Summary!=child.Summary||direct.Detail!=child.Detail)throw new Exception("Windows session helper output mismatch");
  }
  sessionChecks=0;
 }
 static NetworkResult FakePing(string host){
  System.Threading.Interlocked.Increment(ref probeCount);
  System.Threading.Thread.Sleep(25);
  if(host=="lab-desk-01.example.org"||host.StartsWith("ws-1248"))return NetworkResult.Silent().WithAddresses("192.0.2.151");
  if(host.StartsWith("lab-old-",StringComparison.OrdinalIgnoreCase))return NetworkResult.Unknown("DNS unavailable.");
  if(host=="lab-app-05.example.org")return NetworkResult.Success(3).WithAddresses("192.0.2.225","2001:db8::1");
  if(host=="lab-dc-01.example.org")return NetworkResult.Success(1).WithAddresses("192.0.2.229");
  if(host=="lab-desk-02.example.org")return NetworkResult.Success(2).WithAddresses("192.0.2.152");
  return NetworkResult.Success(3).WithAddresses("192.0.2.99");
 }
 static void TestNetwork(){
  int count=0;
  var red=NetworkResult.TryTwice(n=>{count++;return null;});
  if(count!=2||red.Label!="No reply"||red.Dot!="#DC3545")throw new Exception("Retry status failed");
  var green=NetworkResult.TryTwice(n=>n==0?null:NetworkResult.Success(1));
  if(green.Label!="Online"||green.Dot!="#0BA669")throw new Exception("Retry success failed");
  if(NetworkResult.TryTwice(n=>{throw new System.Net.NetworkInformation.PingException("Test");}).Label!="Unknown")throw new Exception("Local ping error was marked offline");
  if(NetworkResult.PingHost("invalid name").Label!="Unknown")throw new Exception("Invalid host");
  Console.WriteLine("Network states, retry logic and invalid DNS input verified.");
 }
 static List<MachineEntry> Samples(){
  var r=new List<MachineEntry>();
  Action<string,string,string,string,string> add=(name,host,os,ou,uac)=>r.Add(new MachineEntry(name,host,name+"$",os,"CN="+name+",OU="+ou+",DC=example,DC=org",uac,"example.org"));
  add("LAB-APP-05","lab-app-05.example.org","Windows Server 2022","Servers","4096");
  add("LAB-DC-01","lab-dc-01.example.org","Windows Server 2025","Domain Controllers","8192");
  add("LAB-DESK-01","lab-desk-01.example.org","Windows 11 Enterprise","Operations","4096");
  add("LAB-DESK-02","lab-desk-02.example.org","Windows 10 Pro","Retired","4098");
  add("LAB-PRINT-01","lab-print-01.example.org","Windows Server 2019","Servers","4096");
  add("LAB-OLD-01","","","ColdStorage","4098");
  add("INVALID","bad /v:other","Unknown","Test","4096");
  for(int i=0;i<1250;i++)add("WS-"+i.ToString("D4"),"ws-"+i.ToString("D4")+".example.org","Windows 11 Pro","Sales","4096");
  return r;
 }
 static T Find<T>(DependencyObject node,Predicate<T> accept) where T:DependencyObject {
  var own=node as T;if(own!=null&&accept(own))return own;
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){
   T result=Find<T>(VisualTreeHelper.GetChild(node,i),accept);if(result!=null)return result;
  }return null;
 }
 static string captured;static int launches;
 static void Click(Button button){if(button==null||!button.IsEnabled)throw new Exception("Button unavailable.");button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
 static Button Nav(string title){return ((StackPanel)dash.Win.FindName("Nav")).Children.OfType<Button>().Single(b=>(string)b.ToolTip==title);}
 static void DirectoryTests(){
  var grid=(DataGrid)dash.Win.FindName("Machines");
  var search=(TextBox)dash.Win.FindName("ComputerSearch");
  var enabled=(CheckBox)dash.Win.FindName("OnlyEnabled");var kinds=(ComboBox)dash.Win.FindName("OsFilter");
  var select=(Button)dash.Win.FindName("ConnectSelected");
  if(step==-4){
   dash.StartAssistance=info=>{
    var expected=offers==0?"/v:ws-1249.example.org /shadow:4":"/v:ws-0975.example.org /shadow:7 /control";
    if(info.FileName!=Path.Combine(Environment.SystemDirectory,"mstsc.exe")||info.Arguments!=expected||info.UseShellExecute)throw new Exception("Wrong shadow command "+info.Arguments);
    offers++;
   };
   dash.ReadSessions=FakeSessions;dash.CheckComputer=FakePing;
   dash.FetchDirectory=(d,s,t)=>new List<MachineEntry>();
   var details=new StackPanel();
   var pc=Samples()[0];
   pc.Sessions=SessionReport.Format(new[]{new InteractiveUser(5,0,"alex","LAB","Console"),new InteractiveUser(12,0,"mchen","LAB","RDP-Tcp#3"),new InteractiveUser(9,4,"guest","LAB","")});
   dash.AddShadowActions(pc,details,dash.Win);
   var actions=details.Children.OfType<StackPanel>().ToList();
   if(actions.Count!=2||actions.Any(a=>!a.Children.OfType<Button>().Select(b=>b.Content.ToString()).SequenceEqual(new[]{"Assist","View Only","Check Assist"})))throw new Exception("Detail actions");
   Console.WriteLine("Verified separate computer details controls for each active session.");
   dash.StartClient=info=>{captured=info.Arguments;launches++;if(info.FileName!=Path.Combine(Environment.SystemDirectory,"mstsc.exe")||info.UseShellExecute)throw new Exception("Wrong launch path");};
   Click(Nav(Dashboard.DirectoryTab));dash.RefreshDirectory();step++;return;
  }
  if(dash.DirectoryBusy)return;
  if(step==-3){
   Console.WriteLine("Read-only directory query: "+((TextBlock)dash.Win.FindName("DirectorySummary")).Text);
   if(grid.Items.Count==0)Snap("notice.png",1030,695);
   dash.FetchDirectory=(d,s,t)=>Samples();Click((Button)dash.Win.FindName("SyncComputers"));step++;return;
  }
  if(step==-2){
   if(grid.Items.Count!=1257)throw new Exception("Unexpected count "+grid.Items.Count);
   if(netStep==0){
    grid.SelectedIndex=1;Snap("before.png",1150,790);
    dash.CheckVisible();netStep=1;return;
   }
   var online=(MachineEntry)grid.Items[0];var offline=(MachineEntry)grid.Items[2];var unknown=(MachineEntry)grid.Items[5];
   if(netStep==1){
    dash.CheckVisible();
    if(online.Network.Label!="Online"||offline.Network.Label!="No reply"||unknown.Network.Label!="Unknown")return;
    if(probeCount>9||((MachineEntry)grid.Items[1240]).Network.Label!="Pending")throw new Exception("Background checks outside visible rows");
    var dc=(MachineEntry)grid.Items[1];var disconnected=(MachineEntry)grid.Items[3];var empty=(MachineEntry)grid.Items[4];
    if(new[]{online,offline,unknown,dc,disconnected,empty}.Any(x=>x.Sessions==SessionReport.Pending||x.Sessions==SessionReport.Reading))return;
    if(online.Network.Address!="192.0.2.225"||!online.Network.AddressDetail.Contains("2001:db8::1")||!online.Sessions.Caption.Contains("+1"))throw new Exception("Address and multiple user display");
    if(offline.Sessions.Caption!="akhan"||dc.Sessions.Caption!="Access denied"||unknown.Sessions.Caption!="Unavailable"||empty.Sessions.Caption!="None visible"||disconnected.Sessions.Summary!="Disconnected")throw new Exception("Session display states");
    if(sessionChecks>8||((MachineEntry)grid.Items[1240]).Sessions!=SessionReport.Pending)throw new Exception("Background session scope");
    Snap("directory.png",1320,790);
    Console.WriteLine("Session results verified for visible rows including no-ping, denied, disconnected, active and multiple users.");
    var check=Find<Button>(grid,b=>(string)b.Tag=="CheckNetwork"&&b.DataContext==offline);
    dash.CheckComputer=h=>NetworkResult.Success(7).WithAddresses("192.0.2.155");
    Click(check);if(launches!=0)throw new Exception("Status launched RDP");
    netStep++;return;
   }
   if(offline.Network.Label!="Online"||offline.Network.Address!="192.0.2.155")throw new Exception("Manual status refresh");
   Console.WriteLine("Visible checks, manual refresh and updated status verified.");
   dash.CheckComputer=FakePing;
   var row=Find<Button>(grid,b=>(string)b.Tag=="LaunchDesktop"&&((MachineEntry)b.DataContext).Name=="LAB-APP-05");
   Click(row);
   if(launches!=1||captured!="/v:lab-app-05.example.org /prompt"||grid.SelectedIndex!=0)throw new Exception("Row routing "+captured);
   enabled.IsChecked=true;if(grid.Items.Count!=1255)throw new Exception("Enabled only");
   enabled.IsChecked=false;kinds.SelectedIndex=1;if(grid.Items.Count!=3)throw new Exception("Server filter");
   kinds.SelectedIndex=0;search.Text="coldstorage";if(grid.Items.Count!=1||select.IsEnabled)throw new Exception("OU filter or stale selection");
   grid.SelectedIndex=0;Click(select);if(captured!="/v:LAB-OLD-01.example.org /prompt")throw new Exception("Fallback");
   search.Text="INVALID";grid.SelectedIndex=0;if(select.IsEnabled)throw new Exception("Unsafe host");
   search.Text="missing host";if(grid.Items.Count!=0||select.IsEnabled)throw new Exception("Empty search");
   search.Text="ws-124";grid.Items.SortDescriptions.Add(new System.ComponentModel.SortDescription("Name",System.ComponentModel.ListSortDirection.Descending));
   if(grid.Items.Count!=10)throw new Exception("Large set");
   grid.SelectedIndex=0;Snap("compact.png",875,585);dash.CheckVisible();
   step++;return;
  }
  dash.CheckVisible();if(((MachineEntry)grid.Items[0]).Sessions==SessionReport.Pending||((MachineEntry)grid.Items[0]).Sessions==SessionReport.Reading)return;
  Snap("filtered.png",875,585);
  var first=Find<Button>(grid,b=>(string)b.Tag=="LaunchDesktop"&&((MachineEntry)b.DataContext).Name=="WS-1249");
  Click(first);if(captured!="/v:ws-1249.example.org /prompt"||launches!=3)throw new Exception("Sorted row routing "+captured);
  dash.ReadSessions=LookupSessions;queried=0;Click((Button)dash.Win.FindName("FindAccount"));
  ((TextBox)dash.Win.FindName("SessionQuery")).Text="mchen";
  Click((Button)dash.Win.FindName("FindNow"));lookupStep=1;
 }
 static DateTime started=DateTime.UtcNow;
 static void Check(object sender,EventArgs args){
  var state=((TextBlock)dash.Win.FindName("State")).Text;
  if((DateTime.UtcNow-started).TotalSeconds>120)throw new Exception("UI timeout");
  if(lookupStep>0){LookupTests();return;}
  if(step<0){DirectoryTests();return;}
  if(state=="Running")return;
  if(step==0){
   Snap("sample.png",1150,790);
   var search=(TextBox)dash.Win.FindName("Search");search.Text="Get-GPO";
   if(((Panel)dash.Win.FindName("Tiles")).Children.Count<2)throw new Exception("search");
   search.Clear();
   var tiles=(Panel)dash.Win.FindName("Tiles");
   var button=tiles.Children.Cast<Border>().Select(t=>(Button)((Grid)t.Child).Children[0]).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Check setup");
   Console.WriteLine("Click: "+System.Windows.Automation.AutomationProperties.GetName(button));
   step++;button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));return;
  }
  Console.WriteLine(state);
  string output=((TextBox)dash.Win.FindName("Output")).Text;
  Console.WriteLine(output.Replace(Environment.UserName,"<user>"));
  if((state!="Completed"&&state!="Needs attention")||!output.Contains("GroupPolicy  Ready")||!output.Contains("ActiveDirectory  Ready")||!output.Contains("DNS  ")) Environment.ExitCode=1;
  Snap("small.png",880,590);
  var nav=(StackPanel)dash.Win.FindName("Nav");
  foreach(var b in nav.Children.OfType<Button>()){
    b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    var tasks=(Panel)dash.Win.FindName("Tiles");
    if((string)b.ToolTip==Dashboard.DirectoryTab||(string)b.ToolTip==Dashboard.LookupTab)continue;
    if(tasks.Children.Count<1&&(string)b.ToolTip!=Job.Mine)throw new Exception("Empty category: "+b.ToolTip);
    if((string)b.ToolTip=="Run history"){
       ((Button)tasks.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
       if(((TextBox)dash.Win.FindName("Output")).Text!=output)throw new Exception("History");
    }
  }
  var expand=(Button)dash.Win.FindName("Expand");
  expand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  expand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Console.WriteLine("All categories, output expansion and run history verified.");
  ((DispatcherTimer)sender).Stop();Application.Current.Shutdown();
 }
 static void TestEngines(List<Job> jobs){
  var desktop=ShellEngine.Desktop;
  if(ShellEngine.Choose(null,"7")!=desktop)throw new Exception("5.1 fallback failed");
  int legacy=0;
  foreach(var job in jobs){
   bool gpo=System.Text.RegularExpressions.Regex.IsMatch(job.Script,@"\b[A-Za-z]+-GP[A-Za-z]+\b");
   if(gpo)legacy++;
   if(desktop.For(job)!=desktop)throw new Exception("Incorrect classic route");
   if(ShellEngine.Core!=null&&ShellEngine.Core.For(job)!=(gpo?desktop:ShellEngine.Core))
    throw new Exception("Wrong engine for "+job.Title);
  }
  Console.WriteLine("Engine mapping: "+(jobs.Count-legacy)+" selected-engine commands, "+legacy+" Windows PowerShell Group Policy commands.");
  if(ShellEngine.Choose(ShellEngine.Core,"5.1")!=desktop)throw new Exception("Saved engine preference");
  foreach(var engine in new[]{ShellEngine.Core,desktop}.Where(x=>x!=null)){
   bool ok;
   var script=engine.IsCore?"$null ?? ('PS7 OK ' + $PSVersionTable.PSVersion.Major)":"'PS5 OK ' + $PSVersionTable.PSVersion.Major";
   var marker=engine.IsCore?"PS7 OK 7":"PS5 OK 5";
   var real=Job.Personal("Syntax check",script);
   var result=new Runner(engine.For(real)).Run(real.Script,out ok);
   if(!ok||!result.Contains(marker))throw new Exception("Engine smoke test: "+result);
   var msg=new Runner(engine).Run("'Text: Ω — 你好'; throw 'Intentional failure'",out ok);
   if(ok||!msg.Contains("Intentional failure")||!msg.Contains("Ω — 你好"))throw new Exception("Unicode and errors: "+msg);
   Console.WriteLine("Verified "+engine.Label+" syntax, custom routing, Unicode and error handling.");
  }
  var root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
  var old=Path.Combine(root,"FalconPowerShell");
  var current=Path.Combine(root,"powershellGUI");
  Directory.CreateDirectory(old);Directory.CreateDirectory(current);
  try{
   foreach(string name in new[]{"preferences.txt","buttons.xml"}){
    var a=Path.Combine(old,name);var b=Path.Combine(current,name);
    File.WriteAllText(a,"previous");
    if(UserData.ReadPath(b)!=a)throw new Exception("Legacy settings not found");
    File.WriteAllText(b,"current");
    if(UserData.ReadPath(b)!=b||File.ReadAllText(a)!="previous")throw new Exception("User data precedence");
    File.Delete(a);File.Delete(b);
   }
  }finally{Directory.Delete(old);Directory.Delete(current);Directory.Delete(root);}
  Console.WriteLine("Verified previous preference and button lookup with separate synthetic profiles.");
 }
 static GitHubRelease FakeRelease(string tag,bool draft=false,bool preview=false){
  string json="{\"draft\":"+(draft?"true":"false")+",\"prerelease\":"+(preview?"true":"false")+
   ",\"html_url\":\"https://example.invalid/untrusted\",\"tag_name\":\""+tag+"\"}";
  using(var data=new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)))return GitHubRelease.Parse(data);
 }
 static void TestUpdates(Dashboard ui){
  var check=(Button)ui.Win.FindName("CheckUpdates");
  var automatic=(CheckBox)ui.Win.FindName("AutoUpdates");
  var link=(Button)ui.Win.FindName("OpenRelease");
  var note=(TextBlock)ui.Win.FindName("UpdateStatus");
  var savedFetch=ui.FetchRelease;
  var savedVisit=ui.VisitRelease;
  int requests=0;
  string opened=null;
  var preference=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".txt");
  try{
   if(Dashboard.StartupEnabled(preference))throw new Exception("Unexpected startup request");
   File.WriteAllText(preference,"enabled");
   if(!Dashboard.StartupEnabled(preference))throw new Exception("Update preference ignored");
   File.WriteAllText(preference,"invalid");
   if(Dashboard.StartupEnabled(preference))throw new Exception("Unexpected opt-in");
   if(FakeRelease("v3.10").Number<=FakeRelease("v3.9.99").Number||
      FakeRelease("v3.1").Number!=FakeRelease("v3.1.0.0").Number||
      FakeRelease("v3.1.1").Number<=FakeRelease("v3.1").Number)throw new Exception("Version ordering");
   foreach(string bad in new[]{"v2","v3.2-rc.1","v3.4/../../","v1.2?next","v1.2.3.4.5","v2.3\\n","draft","preview"}){
    try{
     FakeRelease(bad=="draft"||bad=="preview"?"v5.0":bad,bad=="draft",bad=="preview");
     throw new Exception("Accepted invalid release "+bad);
    }catch(InvalidDataException){}
   }
   ui.VisitRelease=url=>opened=url;
   ui.FetchRelease=token=>{requests++;return Task.FromResult(FakeRelease("v99.10"));};
   ui.CheckOnStartup(null,EventArgs.Empty);
   if(requests!=0||automatic.IsChecked!=false)throw new Exception("Update checks must default off");
   automatic.IsChecked=true;
   ui.CheckOnStartup(null,EventArgs.Empty);
   if(requests!=1||opened!=null||link.Visibility!=Visibility.Visible||!note.Text.Contains("99.10"))throw new Exception("Startup update notification");
   link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   if(opened!="https://github.com/bubbatolliver-tech/powershellGUI/releases/tag/v99.10")throw new Exception("Unexpected browser destination");
   automatic.IsChecked=false;
   ui.FetchRelease=token=>Task.FromResult(FakeRelease("v"+GitHubRelease.Installed));
   check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   if(!note.Text.Contains("Up to date")||link.Visibility!=Visibility.Collapsed)throw new Exception("Current release check");
   ui.FetchRelease=token=>Task.FromResult(FakeRelease("v1.0"));
   ui.CheckForUpdates().GetAwaiter().GetResult();
   if(!note.Text.Contains("newer")||link.Visibility!=Visibility.Collapsed)throw new Exception("Downgrade offered");
   foreach(var error in new Exception[]{new IOException(),new TaskCanceledException(),new GitHubRelease.LimitedException(),new InvalidDataException()}){
    ui.FetchRelease=token=>{throw error;};
    ui.CheckForUpdates().GetAwaiter().GetResult();
    if(!check.IsEnabled||link.Visibility!=Visibility.Collapsed||note.Visibility!=Visibility.Visible||
       note.Text.Contains("Up to date")||note.Text.Contains("newer"))throw new Exception("Failure did not allow retry");
   }
   Console.WriteLine("Update controls, offline default, version checks, trusted links and failure recovery passed.");
  }finally{
   ui.FetchRelease=savedFetch;ui.VisitRelease=savedVisit;
   automatic.IsChecked=false;note.Visibility=Visibility.Collapsed;
   if(File.Exists(preference))File.Delete(preference);
  }
 }
 [STAThread]static int Main(string[] args){
  try{
   if(args.Length==1 && args[0]=="--live-updates"){
    var latest=GitHubRelease.Latest(System.Threading.CancellationToken.None).GetAwaiter().GetResult();
    Console.WriteLine("GitHub latest stable release: "+latest.Tag+" at "+latest.Url);
    return 0;
   }
   if(args.Length==1 && args[0]=="--updates"){
    new Application();
    TestUpdates(new Dashboard(false));
    return 0;
   }
   TestSessions();TestNetwork();var jobs=Job.Catalog();Console.WriteLine(jobs.Count+" commands");
   TestEngines(jobs);
   var native=new List<string>();
   var lines=new List<string>();var xml=new System.Xml.XmlDocument();var cases=xml.CreateElement("cases");xml.AppendChild(cases);
   foreach(var j in jobs){
    var cmd=j.Compose("example.org","dc.example.org",j.Examples("example.org"));
    if(cmd.Contains("@value")||cmd.Contains("@domain")||cmd.Contains("@dc")||cmd.Contains("@dn"))throw new Exception(j.Title);
    if(j.Change!=null && j.Fields!=null){
     var node=xml.CreateElement("job");node.SetAttribute("title",j.Title);node.InnerText=cmd;cases.AppendChild(node);
    }
    var wrapped=Runner.Wrap((j.Secret?PasswordPipe.Prefix:"")+cmd);
    lines.Add(wrapped);
    if(ShellEngine.Core!=null&&ShellEngine.Core.For(j).IsCore)native.Add(wrapped);
   }
   xml.Save("simulation.xml");
   File.WriteAllText("native.txt",string.Join("\r\n###NEXT###\r\n",native),System.Text.Encoding.UTF8);
   File.WriteAllText("check.txt",string.Join("\r\n###NEXT###\r\n",lines),System.Text.Encoding.UTF8);
   var rdp=jobs.Single(x=>x.Desktop);
   foreach(string host in new[]{"APP-01","APP-01.example.invalid","192.0.2.225"}){
    var cmd=rdp.Compose("example.org","dc.example.org",new[]{host});
    if(!cmd.Contains("mstsc.exe")||!cmd.Contains("'/v:' + '"+host+"' + ' /prompt'"))throw new Exception("RDP syntax");
   }
   foreach(string bad in new[]{"","localhost","127.0.0.1","999.1.1.1","host /admin","a;b","a'","a:123"}){
    try{rdp.Compose("example.org","dc.example.org",new[]{bad});throw new Exception("Bad RDP host accepted");}catch(ArgumentException){}
   }
   Console.WriteLine("RDP input and launch template verified without connecting.");
   var phrases=new Dictionary<string,string>{
    {"remote into another computer","Remote Desktop"},{"connect via RDP","Remote Desktop"},
    {"show locked out accounts","Locked accounts"},{"reset user password","Reset password"},
    {"back up all GPOs","Back up all GPOs"},{"backup a GPO","Back up GPO"},
    {"restart print spooler","Restart service"},{"list all group policies","List all GPOs"},
    {"enable a user","Enable user"},{"add user to group","Add to group"},{"remove user from group","Remove from group"},
    {"check replication failures","Replication failures"},{"show me free disk space on a server","Server disk space"},
    {"create new user","Create user"},{"link a GPO to an OU","Link GPO to OU"},{"show group members","Group members"},
    {"who is in a group","Group members"},{"which groups does a user belong to","User memberships"},
    {"start a service","Start service"},{"stop a service","Stop service"},{"show domain controllers","Domain controllers"}
   };
   int wrong=0;
   foreach(var test in phrases){
    var matches=LocalAssistant.Find(test.Key,jobs);
    if(matches.Length==0||matches[0].Title!=test.Value){Console.WriteLine(test.Key+" -> "+string.Join(", ",matches.Select(j=>j.Title)));wrong++;}
   }
   Console.WriteLine(phrases.Count+" examples, wrong: "+wrong);
   var tmp=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".xml");
   try{
    var custom=Job.Personal("Local check","Get-Date\r\n'Hello & <world>'");
    ButtonStore.Write(tmp,new[]{custom});var saved=ButtonStore.Read(tmp,jobs);
    if(saved.Count!=1||saved[0].Script.Replace("\r","")!=custom.Script.Replace("\r","")||!saved[0].Custom||LocalAssistant.Find("local check",saved).Length!=0)throw new Exception("Custom persistence");
    ButtonStore.Write(tmp,new Job[0]);if(ButtonStore.Read(tmp,jobs).Count!=0)throw new Exception("Removal");
   }finally{if(File.Exists(tmp))File.Delete(tmp);}
   foreach(string action in new[]{"Restart service","Link GPO to OU","Add to group"}){
    var j=jobs.First(x=>x.Title==action);var v=j.Examples("example.org");v[1]="*";
    try{j.Compose("example.org","dc.example.org",v);throw new Exception("Invalid field was allowed");}catch(ArgumentException){}
   }
   using(var demo=new System.Security.SecureString()){
    foreach(char ch in "UnitTest\u03A9")demo.AppendChar(ch);
    bool ok;var result=new Runner().Run("if ($NewAccountPassword.Length -ne 9) { throw 'Input length mismatch' }; 'PIPE OK'",out ok,demo);
    if(!ok||!result.Contains("PIPE OK"))throw new Exception("Password input failed "+result);
    Console.WriteLine("Private input channel tested with synthetic data.");
   }
   bool worked;
   var local=jobs.First(x=>x.Title=="List services").Compose("example.org","dc.example.org",new[]{"localhost"});
   string localResult=new Runner().Run(local,out worked);
   Console.WriteLine("Local service read: "+worked);
   if(!worked)Console.WriteLine(localResult.Substring(0,Math.Min(300,localResult.Length)));
   var greeting=new Runner().Run("$msg = \"First\"\r\n$msg\r\n'Second'",out worked);
   if(!worked||!greeting.Contains("First")||!greeting.Contains("Second"))throw new Exception("Script quoting "+greeting);
   if(wrong>0)Environment.ExitCode=1;
   if(Job.Quote("O'Brien")!="'O''Brien'")throw new Exception("Literal handling");
   if(Job.ValidName("dc;invalid")||Job.ValidName("dc..org"))throw new Exception("Target validation");
   foreach(var text in new[]{"bad\ninput","bad\"input","bad\u2019input"}){
    try{Job.Quote(text);throw new Exception("Expected rejection.");}catch(ArgumentException){}
   }
   var app=new Application();dash=new Dashboard(false);
   TestUpdates(dash);
   ((TextBlock)dash.Win.FindName("Account")).Text="Windows user";
   var engineBox=(ComboBox)dash.Win.FindName("EngineChoice");
   if(!dash.Win.Title.StartsWith("powershellGUI")||engineBox.SelectedItem!=(ShellEngine.Core??ShellEngine.Desktop))throw new Exception("Startup or branding");
   if(ShellEngine.Core!=null){
    var user=jobs.Single(j=>j.Title=="Find a user");
    engineBox.SelectedItem=ShellEngine.Desktop;
    if(dash.EngineFor(user)!=ShellEngine.Desktop)throw new Exception("5.1 selector");
    engineBox.SelectedItem=ShellEngine.Core;
    if(!dash.EngineFor(user).IsCore||dash.EngineFor(jobs.Single(j=>j.Title=="List all GPOs")).IsCore)throw new Exception("7 selector");
   }
   var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(150)};timer.Tick+=Check;timer.Start();app.Run();
   return Environment.ExitCode;
  }catch(Exception ex){Console.WriteLine(ex);return 1;}
 }
}
