using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;

namespace PowerShellGuiApp {
 internal sealed class AccountQuery {
  internal readonly string Name,Domain;
  internal AccountQuery(string raw){
   string text=(raw??"").Trim();
   var parts=text.Split('\\');
   if(parts.Length>2||parts.Any(x=>string.IsNullOrWhiteSpace(x)||x!=x.Trim())||
      text.IndexOfAny(new[]{'*','?','/','@','|','"','<','>',':','[',']'})>=0||text.Any(char.IsControl))
    throw new ArgumentException("Enter one exact Windows logon name, such as jsmith or CONTOSO\\jsmith.");
   Name=parts.Last();Domain=parts.Length==2?parts[0]:null;
  }
  internal bool Matches(InteractiveUser row){
   // WTSActive is the only state eligible for username results, including cached priorities.
   return row!=null&&row.Id>0&&row.State==0&&string.Equals(row.User,Name,StringComparison.OrdinalIgnoreCase)&&
    (Domain==null||string.Equals(row.Domain,Domain,StringComparison.OrdinalIgnoreCase));
  }
 }
 public sealed class UserMatch {
  internal readonly InteractiveUser Session;
  public bool CanAssist{get{return Assistance.Eligible(Computer,Session);}}
  public string AssistTip{get{return CanAssist?"Ask "+Account+" to allow screen viewing and keyboard and mouse control.":"Shadowing requires an active session and a full DNS name from AD.";}}
  public string ViewTip{get{return CanAssist?"Ask "+Account+" to share their screen without keyboard or mouse control.":AssistTip;}}
  public MachineEntry Computer{get;private set;}
  public string Account{get;private set;}
  public string Station{get;private set;}
  public string State{get;private set;}
  public string Checked{get;private set;}
  internal UserMatch(MachineEntry pc,InteractiveUser row){
   Computer=pc;Session=row;Account=row.Account;State=row.Status;
   Station=(row.Station.Length==0?"Session":row.Station)+"  ·  ID "+row.Id;
   Checked=DateTime.Now.ToString("HH:mm:ss");
  }
 }
 internal sealed class LookupRun {
  internal AccountQuery Query;
  internal MachineEntry[] Computers;
  internal int Next,Done,Denied,Unavailable,Skipped,MatchedComputers;
  internal bool Stopped;
  internal int Unknown{get{return Denied+Unavailable+Skipped;}}
 }
 public partial class Dashboard {
  internal const string LookupTab="Find by username";
  internal bool InLookup{get{return section==LookupTab;}}
  readonly ObservableCollection<UserMatch> matches=new ObservableCollection<UserMatch>();
  readonly SemaphoreSlim readSlots=new SemaphoreSlim(3,3);
  LookupRun lookup;
  bool settingUpLookup;
  internal bool Looking{get{return lookup!=null;}}
  DataGrid Found{get{return Get<DataGrid>("UserResults");}}
  const string MatchNote="Assist requests control. View Only requests screen sharing. Connect starts a separate sign-in and may interrupt the user.";
  void InitLookup(){
   Btn("FindAccount").Click+=(o,e)=>GoTo(LookupTab);
   Btn("BackToComputers").Click+=(o,e)=>GoTo(DirectoryTab);
   Btn("FindNow").Click+=(o,e)=>{if(Looking)StopLookup();else BeginLookup();};
   Box("SessionQuery").TextChanged+=(o,e)=>{
    Label("UserHint").Visibility=Box("SessionQuery").Text.Length==0?Visibility.Visible:Visibility.Collapsed;
    if(InLookup&&!settingUpLookup&&!Looking)ReadyLookup();
   };
   Get<ComboBox>("LookupScope").SelectionChanged+=(o,e)=>{if(InLookup&&!settingUpLookup&&!Looking)ReadyLookup();};
   Found.ItemsSource=matches;
   var view=CollectionViewSource.GetDefaultView(matches);
   Found.SelectionChanged+=(o,e)=>{
    var chosen=Found.SelectedItem as UserMatch;
    Btn("CheckAssist").IsEnabled=chosen!=null&&chosen.CanAssist;
    Btn("CheckAssist").ToolTip=chosen==null?"Select an active session first.":chosen.CanAssist?"Check "+chosen.Computer.Host+" without starting a session.":chosen.AssistTip;
   };
   Btn("CheckAssist").Click+=(o,e)=>{
    var chosen=Found.SelectedItem as UserMatch;
    if(InLookup&&chosen!=null&&matches.Contains(chosen))ShowAssistChecks(chosen,Win);
   };
   view.SortDescriptions.Add(new SortDescription("Computer.Name",ListSortDirection.Ascending));
   Found.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler((o,e)=>{
    var b=e.OriginalSource as Button;
    if(b==null||((string)b.Tag!="ConnectMatch"&&(string)b.Tag!="AssistMatch"&&(string)b.Tag!="ViewMatch"))return;
    e.Handled=true;
    var hit=b.DataContext as UserMatch;
    if(!InLookup||hit==null||!matches.Contains(hit))return;
    if(OfferingHelp)return;
    Found.SelectedItem=hit;
    if((string)b.Tag!="ConnectMatch"){
     var mode=(string)b.Tag=="AssistMatch"?ShadowMode.Assist:ShadowMode.ViewOnly;
     OfferHelp(hit,mode,Label("UserNote"),()=>InLookup&&matches.Contains(hit)&&Found.SelectedItem==hit);
     return;
    }
    try{
     StartClient(hit.Computer.Desktop());
     Label("UserNote").Text="Remote Desktop opened for "+hit.Computer.Host+". Sign in through Windows.";
    }catch(Exception ex){Label("UserNote").Text="Could not open Remote Desktop. "+ex.Message;}
   }));
   Win.Closing+=(o,e)=>EndLookup();
  }
  void GoTo(string tab){if(expanded)Expand();section=tab;Box("Search").Clear();Render();}
  void LookupVisibility(){
   var panel=Get<Grid>("LookupPanel");
   if(InLookup){
    if(panel.Visibility!=Visibility.Visible){
     panel.Visibility=Visibility.Visible;ReadyLookup();Box("SessionQuery").Focus();
    }
   }else if(panel.Visibility==Visibility.Visible){
    panel.Visibility=Visibility.Collapsed;EndLookup();Box("SessionQuery").Clear();
    Get<ComboBox>("LookupScope").SelectedIndex=0;
   }
  }
  void EndLookup(){
   if(lookup!=null)lookup.Stopped=true;
   lookup=null;matches.Clear();LookupControls(false);
  }
  void LookupControls(bool busy){
   Box("SessionQuery").IsReadOnly=busy;
   Get<ComboBox>("LookupScope").IsEnabled=!busy;
   var go=Btn("FindNow");go.Content=busy?"Stop":"Search";
   go.Background=ColorOf(busy?"#A54224":"#205DCA");
   go.IsEnabled=busy||(!DirectoryBusy&&directoryRows!=null&&directoryRows.Count!=0);
  }
  void ReadyLookup(){
   if(!InLookup||Looking)return;
   settingUpLookup=true;
   matches.Clear();LookupControls(false);
   int total=directoryRows==null?0:directoryRows.Count;
   int filtered=directoryView==null?0:directoryView.Count;
   Get<ComboBoxItem>("AllTargets").Content="All computers ("+total.ToString("N0")+")";
   Get<ComboBoxItem>("FilteredTargets").Content="Filtered ("+filtered.ToString("N0")+")";
   Label("LookupHelp").Text="Use a logon name such as jsmith or CONTOSO\\jsmith. Press Enter to search.";
   Label("UserProgress").Text=DirectoryBusy?"Loading directory…":total==0?"No computers loaded":"Ready to search";
   Label("UserTotals").Text="";Get<ProgressBar>("UserBar").Value=0;
   Label("UserCoverage").Text="All computers includes off-screen rows. Filtered uses the current AD computers filters.";
   Label("UserNote").Text=MatchNote;
   EmptyLookup(total>0?"Enter a username":DirectoryBusy?"Reading Active Directory":"Directory unavailable",
     total>0?"Matches appear here as each computer responds. You can connect before the search finishes.":
     DirectoryBusy?"Wait for the computer list to load.":failure.Length>0?failure:"Return to AD computers and refresh the directory.");
   settingUpLookup=false;
  }
  void EmptyLookup(string title,string body){
   Get<StackPanel>("UserEmpty").Visibility=matches.Count>0?Visibility.Collapsed:Visibility.Visible;
   Label("UserEmptyTitle").Text=title;Label("UserEmptyBody").Text=body;
  }
  void ShowLookupProgress(LookupRun run,bool final){
   int n=run.Computers.Length;
   int checkedCount=run.Done-run.Unknown;
   var bar=Get<ProgressBar>("UserBar");bar.Maximum=n;bar.Value=run.Done;
   Label("UserTotals").Text=run.Done.ToString("N0")+" / "+n.ToString("N0")+" processed";
   string phase=run.Stopped?"Stopped":!final?"Searching":run.Unknown>0?"Partial results":"Finished";
   Label("UserProgress").Text=phase+"   ·   "+run.MatchedComputers+" "+(run.MatchedComputers==1?"computer":"computers")+"   ·   "+matches.Count+" "+(matches.Count==1?"session":"sessions");
   var counts=new List<string>{checkedCount.ToString("N0")+" checked"};
   if(run.Denied>0)counts.Add(run.Denied.ToString("N0")+" access denied");
   if(run.Unavailable>0)counts.Add(run.Unavailable.ToString("N0")+" unavailable");
   if(run.Skipped>0)counts.Add(run.Skipped.ToString("N0")+" skipped (missing or outside-domain host)");
   if(run.Stopped)counts.Add((n-run.Done).ToString("N0")+" remaining");
   Label("UserCoverage").Text=string.Join("   ·   ",counts);
   if(!final)EmptyLookup("Checking Windows sessions…","You can stop early and keep the matches already found.");
   else if(run.Stopped||run.Unknown>0)EmptyLookup("No active matches on checked computers","Some computers could not be checked. The user may still be active on one of them.");
   else EmptyLookup("No active sessions matched","Only active sessions visible to your account appear here. Check the username and scope.");
  }
  void StopLookup(){
   var run=lookup;if(run==null)return;
   run.Stopped=true;lookup=null;ShowLookupProgress(run,true);LookupControls(false);
  }
  async void BeginLookup(){
   if(!InLookup||Looking||directoryRows==null||DirectoryBusy)return;
   AccountQuery query;
   try{query=new AccountQuery(Box("SessionQuery").Text);}
   catch(ArgumentException ex){EmptyLookup("Check the username",ex.Message);Box("SessionQuery").Focus();return;}
   var scope=Get<ComboBox>("LookupScope").SelectedIndex==1?directoryView.Cast<MachineEntry>():directoryRows.AsEnumerable();
   var targets=scope.OrderByDescending(pc=>pc.Sessions.Named!=null&&pc.Sessions.Named.Any(query.Matches))
     .ThenByDescending(pc=>pc.Network.Label=="Online").ToArray();
   if(targets.Length==0){EmptyLookup("No computers in this scope","Select All computers or change the filters on AD computers.");return;}
   matches.Clear();Label("UserNote").Text=MatchNote;
   var run=lookup=new LookupRun{Query=query,Computers=targets};
   LookupControls(true);ShowLookupProgress(run,false);
   try{
    await Task.WhenAll(Enumerable.Range(0,Math.Min(3,targets.Length)).Select(i=>SearchWorker(run)));
   }catch(Exception ex){
    if(lookup==run){run.Stopped=true;Label("UserNote").Text="Search stopped. "+ex.Message;}
   }finally{
    if(lookup==run){ShowLookupProgress(run,true);lookup=null;LookupControls(false);}
   }
  }
  async Task SearchWorker(LookupRun run){
   while(lookup==run&&!run.Stopped&&!ending&&run.Next<run.Computers.Length){
    var pc=run.Computers[run.Next++];
    if(!pc.CanConnect||!pc.DomainHost){run.Skipped++;run.Done++;if(run.Done%100==0){ShowLookupProgress(run,false);await Task.Yield();}continue;}
    SessionReport report=null;
    await readSlots.WaitAsync();
    try{
     if(lookup!=run||run.Stopped||ending)return;
     report=await Task.Run(()=>ReadSessions(pc.Host));
    }catch(Exception){report=null;}
    finally{readSlots.Release();}
    if(lookup!=run||run.Stopped||ending)return;
    if(report==null||report.Named==null){
     if(report!=null&&report.Caption=="Access denied")run.Denied++;else run.Unavailable++;
    }else{
     var hits=report.Named.Where(run.Query.Matches).ToArray();
     if(hits.Length>0)run.MatchedComputers++;
     foreach(var hit in hits)matches.Add(new UserMatch(pc,hit));
    }
    run.Done++;ShowLookupProgress(run,false);
   }
  }
 }
}
