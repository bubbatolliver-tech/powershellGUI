using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Principal;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
[assembly: AssemblyTitle("powershellGUI")]
[assembly: AssemblyProduct("powershellGUI")]
[assembly: AssemblyFileVersion("3.1.0.0")]
[assembly: AssemblyVersion("3.1.0.0")]
namespace PowerShellGuiApp {
public class Runner {
 readonly ShellEngine engine;
 public Runner():this(ShellEngine.Core??ShellEngine.Desktop){}
 internal Runner(ShellEngine selected){engine=selected;}
 public volatile bool Cancelled;
 public int TimeoutSeconds=100;
 public static string Wrap(string cmd) {
  return "[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false); $ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; $env:ADPS_LoadDefaultDrive='0'; $global:LASTEXITCODE=0; try { & { \r\n"+cmd+"\r\n } | Out-String -Width 240 -Stream; if ($LASTEXITCODE -ne 0) { throw ('Command returned exit code ' + $LASTEXITCODE) }; exit 0 } catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }";
 }
 public string Run(string command,out bool ok,System.Security.SecureString password=null) {
  if(password!=null)command=PasswordPipe.Prefix+command;
  ok=false;
  var sys=Environment.SystemDirectory;
  if(!File.Exists(engine.PathName))return engine.Label+" is unavailable. Check "+engine.PathName+".";
  var psi=new ProcessStartInfo(engine.PathName,
   "-NoLogo -NonInteractive -NoProfile -Command \""+PasswordPipe.Escape(Wrap(command))+"\"");
  psi.RedirectStandardInput=password!=null;
  psi.WorkingDirectory=sys; psi.UseShellExecute=false; psi.CreateNoWindow=true; psi.RedirectStandardOutput=true; psi.RedirectStandardError=true;
  psi.StandardOutputEncoding=psi.StandardErrorEncoding=new UTF8Encoding(false);
  var output=new StringBuilder(); var errors=new StringBuilder();
  using(var p=new Process{StartInfo=psi}) {
   p.OutputDataReceived+=(o,e)=>Append(output,e.Data); p.ErrorDataReceived+=(o,e)=>Append(errors,e.Data);
   if(Cancelled) return "Cancelled.";
   p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
   if(password!=null) PasswordPipe.Send(password,p.StandardInput.BaseStream);
   var watch=Stopwatch.StartNew();
   while(!p.WaitForExit(120)) {
    if(Cancelled || watch.Elapsed.TotalSeconds>=TimeoutSeconds) {
     try{p.Kill();}catch(InvalidOperationException){}
     return (Cancelled?"Stopped waiting.":"Timed out after "+TimeoutSeconds+" seconds.")+" An operation already submitted may still complete.";
    }
   }
   p.WaitForExit(); ok=p.ExitCode==0;
   string result=output.ToString().TrimEnd(); string err=errors.ToString().Trim();
   if(!ok && err.Length==0) err="PowerShell exited with code "+p.ExitCode+".";
   if(err.Length>0) result=ok?result+"\r\n\r\nPowerShell warning\r\n"+err:"PowerShell error\r\n"+err+"\r\n\r\n"+result;
   if(!ok && err.IndexOf("not recognized",StringComparison.OrdinalIgnoreCase)>=0) result+="\r\nOpen This PC and run Check setup to verify the required modules.";
   if(!ok && command.Contains("Invoke-Command -ComputerName"))result+="\r\nVerify the selected host, your service permissions and, for a remote host, Windows PowerShell remoting.";
   if(!ok && (command.Contains("-Server ")||command.Contains("-Target "))) result+="\r\nCheck the target, domain connectivity and your Windows permissions.";
   return String.IsNullOrWhiteSpace(result)?"Completed. No matching items were returned.":result.TrimEnd();
  }
 }
 static void Append(StringBuilder data,string line) {
  const int limit=2000000;
  if(line==null||data.Length>=limit)return;
  data.AppendLine(line.Substring(0,Math.Min(line.Length,limit-data.Length)));
  if(data.Length>=limit)data.AppendLine("[Output truncated at 2 million characters.]");
 }
}
public partial class Dashboard {
 public Window Win;
 T Get<T>(string name) where T:class {return (T)Win.FindName(name);}
 Button Btn(string name){return Get<Button>(name);}
 TextBlock Label(string name){return Get<TextBlock>(name);}
 TextBox Box(string name){return Get<TextBox>(name);}
 static Brush ColorOf(string s){return (Brush)new BrushConverter().ConvertFromString(s);}
 static Thickness Pad(double a,double b){return new Thickness(a,b,a,b);}
 static TextBlock Txt(string s,double n,string color,bool bold=false) {
  return new TextBlock{Text=s,FontSize=n,Foreground=ColorOf(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
 }
 static TextBlock Glyph(string g,double size,string color) {
  var t=Txt(g,size,color);t.FontFamily=new FontFamily("Segoe MDL2 Assets");t.HorizontalAlignment=HorizontalAlignment.Center;return t;
 }
 static void Place(Panel parent,UIElement child,int col=0){Grid.SetColumn(child,col);parent.Children.Add(child);}
 static Grid Row(params double[] sizes) {
  var row=new Grid();
  foreach(var x in sizes) row.ColumnDefinitions.Add(new ColumnDefinition{Width=x==0?new GridLength(1,GridUnitType.Star):new GridLength(x)});
  return row;
 }
 string domain="example.invalid", server="dc01.example.invalid", section="Quick access";
 readonly string config=Path.Combine(UserData.Root,"preferences.txt");
 List<Job> jobs=Job.Catalog();
 class Record {public string Title,Cmd,Output,Status,Info,Target;}
 List<Record> history=new List<Record>();
 Dictionary<string,Button> nav=new Dictionary<string,Button>();
 Runner running;
 DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
 Stopwatch clock=new Stopwatch();
 bool expanded;
 Grid main;
 GridLength oldHeight;
 string lastTitle="Output";
 [STAThread] public static void Main(string[] args) {
  if(args.Length>0&&args[0]=="--session-report"){
   if(args.Length==2)WindowsSessions.Worker(args[1]);else Environment.ExitCode=2;
   return;
  }
  try{var app=new Application();var ui=new Dashboard();app.Run(ui.Win);}
  catch(Exception ex){MessageBox.Show(ex.Message,"powershellGUI could not start");}
 }
 public Dashboard(bool usePrefs=true) {
  using(var f=typeof(Dashboard).Assembly.GetManifestResourceStream("Main.xaml"))Win=(Window)XamlReader.Load(f);
  main=(Grid)((Grid)Win.Content).Children[1];
  Win.Width=Math.Min(Win.Width,SystemParameters.WorkArea.Width);Win.Height=Math.Min(Win.Height,SystemParameters.WorkArea.Height);
  using(var stream=typeof(Dashboard).Assembly.GetManifestResourceStream("PowerShell.ico")){
   var icons=new System.Windows.Media.Imaging.IconBitmapDecoder(stream,System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
   Win.Icon=icons.Frames.OrderByDescending(frame=>frame.PixelWidth).First();
  }
  InitEngine(usePrefs);
  InitUpdates(usePrefs);
  if(usePrefs)LoadPersonal();
  if(usePrefs)try{
   string readConfig=UserData.ReadPath(config);
   if(File.Exists(readConfig)){
    string[] lines=File.ReadAllLines(readConfig);
    if(lines.Length>=2 && Job.ValidName(lines[0])&&Job.ValidName(lines[1])) {
     domain=lines[0];server=lines[1];foreach(var j in jobs)j.Favorite=lines.Skip(2).Contains(j.Title);
    }
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}
  UpdateTarget();
  var me=WindowsIdentity.GetCurrent();
  Label("Account").Text=me.Name;Label("Account").ToolTip=me.Name;
  Label("Mode").Text=(new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator)?"Administrator":"Standard session");
  Btn("Assistant").Click+=(o,e)=>AssistantDialog();
  Btn("NewButton").Click+=(o,e)=>EditPersonal(null);
  AddNav(DirectoryTab,"\uE7F4");AddNav(LookupTab,"\uE77B");AddNav("Quick access","\uE80F"); AddNav("All commands","\uE80A");
  AddNav(Job.Mine,"\uE710");
  Category("ACTIVE DIRECTORY");AddNav(Job.Admin,"\uE8D7"); AddNav("Users & groups","\uE716");AddNav("Computers & OUs","\uE7F4");AddNav("Domain health","\uE95E");
  Category("GROUP POLICY");AddNav(Job.Policy,"\uE8A5");AddNav("Policies & links","\uE8A5");AddNav("Policy results","\uE9D5");
  Category("SYSTEM");AddNav(Job.Servers,"\uE968");AddNav("This PC","\uE770");AddNav("Run history","\uE81C");
  Btn("Target").Click+=(o,e)=>Edit();
  Box("Search").TextChanged+=(o,e)=>Render();
  Btn("ClearSearch").Click+=(o,e)=>Box("Search").Clear();
  Btn("Copy").Click+=(o,e)=>Copy("Output","Copy"); Btn("CmdCopy").Click+=(o,e)=>Copy("Preview","CmdCopy");
  Btn("Save").Click+=(o,e)=>Save();
  Btn("Stop").Click+=(o,e)=>{if(running!=null)running.Cancelled=true;};
  Btn("Expand").Click+=(o,e)=>Expand();
  Win.PreviewKeyDown+=(o,e)=>{
   if(InLookup){
    if(e.Key==Key.Escape){e.Handled=true;if(Looking)StopLookup();else GoTo(DirectoryTab);}
    if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){Box("SessionQuery").Focus();Box("SessionQuery").SelectAll();e.Handled=true;}
    if(e.Key==Key.Enter&&Box("SessionQuery").IsKeyboardFocusWithin){e.Handled=true;if(!e.IsRepeat&&!Looking)BeginLookup();}
    return;
   }
   if(InDirectory){
    if(e.Key==Key.F5){e.Handled=true;if(!e.IsRepeat)RefreshDirectory();}
    if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){Box("ComputerSearch").Focus();Box("ComputerSearch").SelectAll();e.Handled=true;}
    if(e.Key==Key.Escape){Box("ComputerSearch").Clear();e.Handled=true;}
    return;
   }
   if(e.Key==Key.Escape){if(expanded)Expand();else Box("Search").Clear();}
   if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){if(expanded)Expand();Box("Search").Focus();Box("Search").SelectAll();e.Handled=true;}
  };
  Win.Closing+=(o,e)=>{if(running!=null)running.Cancelled=true;};
  timer.Tick+=(o,e)=>{Label("Elapsed").Text=clock.Elapsed.TotalSeconds.ToString("0.0")+" s";};
  InitDirectory(usePrefs);Render(); Reset();
 }
 void UpdateTarget(){Label("Domain").Text=domain;Label("Server").Text=server;Label("Domain").ToolTip=domain;Label("Server").ToolTip=server;}
 void Reset(){
  SetStatus("Ready","");Box("Preview").Text="Select a command above to see its PowerShell syntax.";
  Box("Output").Text="Start with Check setup to test the admin tools and controller DNS.\r\nClick a star to customize Quick access. Right-click a task to preview it.";
  Btn("Copy").IsEnabled=Btn("CmdCopy").IsEnabled=Btn("Save").IsEnabled=false;
 }
 void Persist(){
  try{Directory.CreateDirectory(Path.GetDirectoryName(config));File.WriteAllLines(config,new[]{domain,server}.Concat(jobs.Where(x=>x.Favorite).Select(x=>x.Title)));}
  catch(Exception e){MessageBox.Show(Win,"Preferences apply to this session only.\n"+e.Message,"powershellGUI");}
 }
 void Category(string name){
  var t=Txt(name,11,"#8AA7CE",true);t.Margin=new Thickness(12,12,0,4);Place(Get<StackPanel>("Nav"),t);
 }
 void AddNav(string name,string glyph) {
  var b=new Button{HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=Pad(6,6),Margin=Pad(0,1),Tag=glyph,ToolTip=name};
  b.Click+=(o,e)=>{if(expanded)Expand();section=name;Box("Search").Clear();Render();};
  nav.Add(name,b);Place(Get<StackPanel>("Nav"),b);
 }
 public void Render(){
  string q=Box("Search").Text.Trim();bool filter=q.Length>0;
  Label("Hint").Visibility=filter?Visibility.Collapsed:Visibility.Visible; Btn("ClearSearch").Visibility=filter?Visibility.Visible:Visibility.Collapsed;
  foreach(var item in nav){
   bool selected=!filter && item.Key==section;
   var b=item.Value;string color=selected?"#FFFFFF":"#C4D6EC";
   var row=Row(31,0);Place(row,Glyph((string)b.Tag,16,color));var title=Txt(item.Key,14,color,selected);title.Margin=Pad(5,0);Place(row,title,1);
   b.Background=ColorOf(selected?"#245ABA":"Transparent");b.Content=row;
  }
  DirectoryVisibility();
  if(InDirectory||InLookup)return;
  var tiles=Get<System.Windows.Controls.Primitives.UniformGrid>("Tiles");tiles.Children.Clear();
  bool hist=!filter&&section=="Run history";tiles.Columns=hist?1:2;
  Label("Heading").Text=filter?"Search results":section;
  Label("Sub").Text=hist?"Last 20 runs in memory. Select a result to view it again.":section=="Quick access"&&!filter?"Run a task or star a command to keep it here.":"Select a task to run it. Right-click to preview the command.";
  if(!filter&&section==Job.Mine)Label("Sub").Text="Use + Button to save a script. Right-click to preview, edit or delete.";
  if(hist){
   foreach(var rec in history){
    var row=Row(0,115);Place(row,Txt(rec.Title+"   ·   "+rec.Info,14,"#1B3453",true));Place(row,Txt(rec.Status,13,"#526F8E"),1);
    var b=new Button{Content=row,Margin=new Thickness(5),Padding=Pad(14,12),Background=Brushes.White,HorizontalContentAlignment=HorizontalAlignment.Stretch,ToolTip=rec.Target,IsEnabled=running==null};
    b.Click+=(o,e)=>Show(rec);Place(tiles,b);
   }
  }else foreach(var j in jobs.OrderByDescending(x=>x.Desktop)){
   if(filter ? (j.Title+" "+j.Group+" "+j.Detail+" "+j.Script).IndexOf(q,StringComparison.OrdinalIgnoreCase)<0 :
     !(section=="All commands" || section==j.Group || (section=="Quick access"&&j.Favorite))) continue;
   Place(tiles,Tile(j));
  }
  Label("Empty").Visibility=tiles.Children.Count>0?Visibility.Collapsed:Visibility.Visible;
  Label("Empty").Text=hist?"No tasks have run in this session.":filter?"No tasks match that search. Try GPO, user or Get-AD.":section==Job.Mine?"Click + Button to create a custom command.":"Star a task in All commands to add it here.";
  Get<ScrollViewer>("Scroll").ScrollToTop();
 }
 UIElement Tile(Job j) {
  bool gp=j.Group.StartsWith("Polic"),warn=j.Change!=null;
  string bg=warn?"#FFF0DE":gp?"#F0EBFF":j.Local?"#E5F5EF":j.Group=="Domain health"?"#DEF5F6":"#E6F0FF";
  string fg=warn?"#A84B0F":gp?"#7143CE":j.Local?"#08775B":j.Group=="Domain health"?"#087681":"#185FC8";
  var grid=Row(0,36);var content=Row(40,0,21);
  var tile=new Border{CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),BorderBrush=ColorOf("#DCE5F1"),Background=Brushes.White,Margin=new Thickness(5),Child=grid};
  var badge=new Border{Width=38,Height=38,CornerRadius=new CornerRadius(10),Background=ColorOf(bg),Child=Glyph(j.Icon,19,fg)};
  Place(content,badge);var labels=new StackPanel{Margin=new Thickness(12,0,4,0)};
  Place(labels,Txt(j.Title,15,"#142C49",true));var sub=Txt((EngineFor(j)==selectedEngine?"":"PS 5.1  ·  ")+j.Detail,12.5,"#58718E");sub.Margin=new Thickness(0,3,0,0);Place(labels,sub);Place(content,labels,1);
  Place(content,Glyph(warn?"\uE7BA":j.Prompt==null?"\uE768":"\uE76C",13,fg),2);
  var run=new Button{Content=content,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(12,12,1,12),MinHeight=72,IsEnabled=running==null,ToolTip=EngineFor(j).Label+"   ·   "+j.Detail+"\n"+(j.Local?"This PC":server)+"  ·  "+(warn?"Confirmation required":j.Prompt??"Run now")};
  System.Windows.Automation.AutomationProperties.SetName(run,j.Title);
  run.Click+=(o,e)=>Start(j);
  run.PreviewMouseRightButtonUp+=(o,e)=>{if(!j.Custom){e.Handled=true;Preview(j);}};
  if(j.Custom){
   var menu=new ContextMenu();
   var edit=new MenuItem{Header="Edit button"};edit.Click+=(o,e)=>EditPersonal(j);
   var del=new MenuItem{Header="Delete button"};del.Click+=(o,e)=>DeletePersonal(j);
   var prev=new MenuItem{Header="Preview"};prev.Click+=(o,e)=>Preview(j);
   menu.Items.Add(prev);menu.Items.Add(edit);menu.Items.Add(del);run.ContextMenu=menu;
  }
  Place(grid,run);
  var star=new Button{Content=Glyph(j.Favorite?"\uE735":"\uE734",15,j.Favorite?"#D68A07":"#7189A7"),ToolTip=j.Favorite?"Remove from Quick access":"Add to Quick access",Padding=Pad(5,10),Margin=new Thickness(0,0,5,0),VerticalAlignment=VerticalAlignment.Center};
  star.Click+=(o,e)=>{j.Favorite=!j.Favorite;Persist();double y=Get<ScrollViewer>("Scroll").VerticalOffset;Render();Get<ScrollViewer>("Scroll").ScrollToVerticalOffset(y);};
  Place(grid,star,1);return tile;
 }
 void Preview(Job j) {
  if(running!=null)return;
  SetStatus("Preview only",EngineFor(j).ShortName+"   ·   "+j.Title);Box("Preview").Text=j.Compose(domain,server,j.Examples(domain));
  Box("Output").Text=EngineFor(j).Label+"   ·   "+(j.Remote?"Example host":j.Local?"This PC":server)+"\r\n"+j.Detail+(j.Prompt!=null?"\r\nSample values are shown. Enter your own values when running.":"")+(j.Change!=null?"\r\nRequires confirmation.":"")+"\r\nNo command has run.";
  Btn("CmdCopy").IsEnabled=j.Change==null&&j.Prompt==null;Btn("Copy").IsEnabled=Btn("Save").IsEnabled=false;
 }
 void SetStatus(string state,string detail){
  Label("State").Text=state;Label("Elapsed").Text=detail;
  Get<System.Windows.Shapes.Ellipse>("Led").Fill=ColorOf(state=="Failed"?"#FF907E":state=="Running"||state=="Needs attention"||state=="Stopped"?"#FFD278":"#5BD7B7");
 }
 void Show(Record r) {
  lastTitle=r.Title;SetStatus(r.Status,r.Title+"   ·   "+r.Info);Box("Preview").Text=r.Cmd;Box("Output").Text=r.Output;
  Box("Output").ScrollToHome();Box("Preview").ScrollToHome();Btn("Copy").IsEnabled=Btn("Save").IsEnabled=Btn("CmdCopy").IsEnabled=true;
 }
 public async void Start(Job j,bool fromAssistant=false) {
  if(running!=null)return;
  var values=new string[0];var fields=j.Inputs;
  bool review=fromAssistant||j.Change!=null||j.Custom;
  if(fields.Length!=0){
   var defaults=fields.Select(x=>x==Job.Machine?"localhost":x.StartsWith("OU or domain")?Job.DN(domain):"").ToArray();
   values=Ask(j.Title,fields,defaults,review?"Review":j.Desktop?"Connect":"Run command",a=>j.Compose(domain,server,a),j.Desktop?"Sign in through Windows Remote Desktop. Example: APP-01":j.Remote?"Enter a host name or localhost for this PC.":server);
   if(values==null)return;
  }
  string cmd;
  try{cmd=j.Compose(domain,server,values);}catch(Exception ex){MessageBox.Show(Win,ex.Message,"Check inputs");return;}
  string target=j.Remote?values[0]:j.Local?Environment.MachineName:server;
  System.Security.SecureString secret=null;
  if(review&&!Review(j,cmd,target,values,out secret))return;
  Btn("Assistant").IsEnabled=Btn("NewButton").IsEnabled=false;
  if(InDirectory||InLookup){section="Quick access";Box("Search").Clear();Render();}
  var engine=EngineFor(j);
  EngineBox.IsEnabled=false;
  var worker=running=new Runner(engine){TimeoutSeconds=j.Group==Job.Policy&&j.Title.StartsWith("Back up")?1200:100};SetStatus("Running","");Box("Preview").Text=cmd;Box("Preview").ScrollToHome();
  Box("Output").Text=j.Title+"  ·  "+target+"\r\nWaiting for "+engine.Label+"…";
  Btn("Copy").IsEnabled=Btn("Save").IsEnabled=Btn("Target").IsEnabled=false;Btn("CmdCopy").IsEnabled=true;
  Btn("Stop").Visibility=Visibility.Visible;Get<ScrollViewer>("Scroll").IsEnabled=false;clock.Restart();timer.Start();
  bool ok=false;string output;var stamp=DateTime.Now.ToString("HH:mm:ss");
  try{output=await Task.Run(()=>worker.Run(cmd,out ok,secret));}catch(Exception ex){output=ex.Message;ok=false;}
  if(secret!=null)secret.Dispose();
  Btn("Assistant").IsEnabled=Btn("NewButton").IsEnabled=true;
  timer.Stop();clock.Stop();running=null;EngineBox.IsEnabled=true;Btn("Stop").Visibility=Visibility.Collapsed;Btn("Target").IsEnabled=Get<ScrollViewer>("Scroll").IsEnabled=true;
  var rec=new Record{Title=j.Title,Target=target,Cmd=cmd,Output=output,Info=engine.ShortName+"   ·   "+stamp+"   ·   "+clock.Elapsed.TotalSeconds.ToString("0.0")+" s",Status=ok?(j.Desktop?"Launched":"Completed"):worker.Cancelled?"Stopped":"Failed"};
  if(ok && j.Title=="Check setup" && (output.Contains("Could not resolve")||output.Contains("Unavailable.")))rec.Status="Needs attention";
  history.Insert(0,rec);if(history.Count>20)history.RemoveAt(20);
  Show(rec);double offset=Get<ScrollViewer>("Scroll").VerticalOffset;Render();Get<ScrollViewer>("Scroll").ScrollToVerticalOffset(offset);
 }
 void Edit(){
  var a=Ask("Edit directory target",new[]{"DNS domain","Domain controller (DNS name)"},new[]{domain,server},"Save target",x=>{
   if(!Job.ValidName(x[0])||!Job.ValidName(x[1])||!x[0].Contains(".")||!x[1].EndsWith("."+x[0],StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Use a full controller name ending in the DNS domain.");
  });
  if(a==null)return;domain=a[0];server=a[1];UpdateTarget();Persist();Reset();ClearDirectoryTarget();Render();
 }
 string[] Ask(string title,string[] fields,string[] initial,string action,Action<string[]> validate,string subtitle=null) {
  var w=new Window{Owner=Win,WindowStartupLocation=WindowStartupLocation.CenterOwner,Title=title,Width=520,ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.Height,Background=Brushes.White,FontFamily=Win.FontFamily,FontSize=14,ShowInTaskbar=false,Icon=Win.Icon};
  var p=new StackPanel{Margin=new Thickness(24)};w.Content=p;
  Place(p,Txt(title,22,"#163354",true));Place(p,Txt(subtitle??(fields.Length>1?"Use the full DNS names for your Windows domain.":server),14,"#4F6C8E"));
  var inputs=new List<TextBox>();
  for(int i=0;i<fields.Length;i++){
   var l=Txt(fields[i],14,"#26405F",true);l.Margin=new Thickness(0,18,0,5);Place(p,l);
   var t=new TextBox{Text=initial[i],Height=35,MaxLength=512,Padding=Pad(7,4),VerticalContentAlignment=VerticalAlignment.Center};inputs.Add(t);Place(p,t);
  }
  var err=Txt("",13,"#B43B2A");err.TextWrapping=TextWrapping.Wrap;err.Margin=Pad(0,7);Place(p,err);
  var bar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};Place(p,bar);
  var cancel=new Button{IsCancel=true,Content="Cancel",Padding=Pad(14,7),Margin=Pad(8,0),Style=(Style)Win.FindResource(typeof(Button))};
  var go=new Button{Content=action,IsDefault=true,Padding=Pad(18,7),Background=ColorOf("#205DCA"),Foreground=Brushes.White,Style=cancel.Style};
  Place(bar,cancel);Place(bar,go);string[] answer=null;
  go.Click+=(o,e)=>{try{var vals=inputs.Select(t=>t.Text.Trim()).ToArray();validate(vals);answer=vals;w.DialogResult=true;}catch(Exception ex){err.Text=ex.Message;}};
  w.Loaded+=(o,e)=>{inputs[0].Focus();inputs[0].SelectAll();};w.ShowDialog();return answer;
 }
 void Expand(){
  if(!expanded){oldHeight=main.RowDefinitions[4].Height;main.RowDefinitions[2].MinHeight=0;main.RowDefinitions[2].Height=new GridLength(0);main.RowDefinitions[4].Height=new GridLength(1,GridUnitType.Star);}
  else{main.RowDefinitions[2].MinHeight=100;main.RowDefinitions[2].Height=new GridLength(1,GridUnitType.Star);main.RowDefinitions[4].Height=oldHeight;}
  main.Children[3].Visibility=expanded?Visibility.Visible:Visibility.Collapsed;
  expanded=!expanded;Btn("Expand").Content=expanded?"\uE73F":"\uE740";
 }
 async void Copy(string from,string name){
  var b=Btn(name);string label=name=="Copy"?"Copy":"Copy command";
  try{Clipboard.SetText(Box(from).Text);b.Content="Copied";await Task.Delay(1100);b.Content=label;}
  catch(Exception ex){MessageBox.Show(Win,ex.Message,"Clipboard unavailable");}
 }
 void Save(){
  var d=new SaveFileDialog{Title="Save output",Filter="Text file|*.txt",FileName=lastTitle.Replace(' ','-')+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".txt"};
  if(d.ShowDialog(Win)==true)try{File.WriteAllText(d.FileName,Box("Output").Text,Encoding.UTF8);}catch(Exception ex){MessageBox.Show(Win,ex.Message,"Could not save output");}
 }
}
}
