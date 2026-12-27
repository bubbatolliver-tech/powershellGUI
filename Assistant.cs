using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace PowerShellGuiApp {
public static class LocalAssistant {
 static readonly Dictionary<string,string> aliases=new Dictionary<string,string>{
  {"Reset password","reset change forgot forgotten password user account"},
  {"Expired passwords","which users have expired passwords"},
  {"Locked accounts","show locked out users locked accounts lockouts"},
  {"Unlock user","unlock user account clear lockout"},
  {"User memberships","what groups does a user belong to memberships member of"},
  {"Group members","who is in a group list members of a group"},
  {"Create user","create new user account onboard employee"},
  {"Enable user","activate allow login enable user account"},
  {"Disable user","deactivate block login disable account offboard"},
  {"Add to group","add user to group grant membership"},
  {"Remove from group","remove user from group revoke membership"},
  {"List all GPOs","show every group policy object list policies"},
  {"Back up all GPOs","backup all policies export every gpo"},
  {"Back up GPO","backup one policy backup single gpo"},
  {"Link GPO to OU","link apply policy to organizational unit"},
  {"Domain GPO links","policies linked to domain root links"},
  {"OU inheritance","which policies are inherited by ou"},
  {"Create GPO","new group policy create gpo"},
  {"Find a GPO","look up policy details owner id"},
  {"Refresh local policy","gpupdate force update group policy refresh"},
  {"Computer policy results","gpresult computer applied policies"},
  {"User policy results","gpresult user applied policies"},
  {"Recently changed","recent changes to gpo modified policies"},
  {"Remote Desktop","rdp mstsc remote into computer pc connect remote desktop connection log in to another computer"},
  {"Server overview","remote server uptime ram operating system"},
  {"Server disk space","free disk space remote server"},
  {"List services","which services running service status"},
  {"Restart service","bounce restart print spooler service"},
  {"System errors","remote system event logs errors"},
  {"Check setup","test rsat modules setup connection dns"},
  {"Replication failures","check domain replication errors failures"},
  {"Domain controllers","list dc domain controllers sites"},
  {"Find a user","find lookup user account information"},
  {"Organizational units","list all ous distinguished names"}
 };
 static string Normalize(string x){
  x=x.ToLowerInvariant().Replace("group policy objects","gpo").Replace("group policy object","gpo").Replace("group policy","gpo").Replace("back up","backup").Replace("organizational units","ou").Replace("organizational unit","ou").Replace("locked out","locked").Replace("look up","find");
  x=Regex.Replace(x,@"\b(gpo|ou|user|computer|group|service|server|account|password|member|controller|error|link|failure|policy|drive)s\b","$1");
  x=Regex.Replace(x,@"\b(policy|policies)\b","gpo");
  x=Regex.Replace(x,@"\b(new|make)\b","create");
  x=Regex.Replace(x,@"\b(every|each)\b","all");
  x=Regex.Replace(x,@"\b(show|give|get|list|display)\b","list");
  x=Regex.Replace(x,@"\b(a|an|i|my|the|of|in|on|at|me|can|please|to|it|is|that|this|want|you|and|active|directory|ad|does|are|what|which|for)\b"," ");
  return Regex.Replace(x,@"[^a-z0-9]+"," ").Trim();
 }
 static HashSet<string> Words(string s){return new HashSet<string>(Normalize(s).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries));}
 public static Job[] Find(string input,IEnumerable<Job> jobs){
  var q=Words(input);if(q.Count==0)return new Job[0];
  var list=jobs.Where(j=>!j.Custom).ToArray();
  var docs=list.Select(j=>Words(j.Title+" "+j.Detail+" "+(aliases.ContainsKey(j.Title)?aliases[j.Title]:""))).ToArray();
  var weights=q.ToDictionary(k=>k,k=>1+Math.Log((list.Length+1.0)/(1+docs.Count(d=>d.Contains(k)))));
  var scores=new Dictionary<Job,double>();
  for(int n=0;n<list.Length;n++){
   var j=list[n];var title=Words(j.Title);var doc=docs[n];var hits=q.Where(doc.Contains).ToList();
   if(hits.Count==0)continue;
   double score=hits.Sum(k=>weights[k]*(title.Contains(k)?1.7:1.0))/Math.Pow(doc.Count+3,.25);
   if(Normalize(input)==Normalize(j.Title))score+=30;
   if(q.Contains("backup")&&j.Title.StartsWith("Back up")&&(q.Contains("all")==j.Title.Contains("all")))score+=6;
   if(q.Contains("group")&&q.Contains("member")&&!q.Contains("user")&&j.Title=="Group members")score+=7;
   if(q.Contains("group")&&(q.Contains("belong")||input.ToLowerInvariant().Contains("member of"))&&j.Title=="User memberships")score+=10;
   if(j.Change!=null){
    var actions=Words("create enable disable add remove link reset restart start stop refresh unlock backup update change activate deactivate grant revoke gpupdate bounce apply forgot forgotten onboard offboard block");
    if(!hits.Any(actions.Contains))continue;
    if(Regex.IsMatch(input,@"\b(don't|do not|never|without|avoid|not)\b",RegexOptions.IgnoreCase))continue;
    if(title.Intersect(q).Any(actions.Contains))score+=5;
   }
   scores[j]=score;
  }
  return scores.OrderByDescending(x=>x.Value).Take(4).Select(x=>x.Key).ToArray();
 }
}
public partial class Dashboard {
 void AssistantDialog(){
  if(running!=null)return;
  StackPanel p;var w=Dialog("Ask offline",out p);
  Paragraph(p,"Offline command finder   •   Choose a suggestion to review its PowerShell. Enter names and targets in the next step. Keep passwords out of this box.");
  var query=Entry(p,"");query.MaxLength=350;
  var examples=new WrapPanel{Margin=new Thickness(-7,10,0,5)};Place(p,examples);
  foreach(string hint in new[]{"Show locked users","Back up all GPOs","Restart a service"}){
   string text=hint;var chip=ActionButton(text,false);chip.FontSize=13;chip.Padding=Pad(10,6);
   chip.Click+=(o,e)=>{query.Text=text;query.Focus();query.CaretIndex=text.Length;};Place(examples,chip);
  }
  var note=Paragraph(p,"Type a task or choose an example.");var results=new StackPanel();Place(p,results);Job chosen=null;
  query.TextChanged+=(o,e)=>{
   results.Children.Clear();var matches=LocalAssistant.Find(query.Text,jobs);
   note.Text=matches.Length>0?"Choose a task to review":"Try a built-in task, such as “Find a user” or “Check replication failures”.";
   foreach(var j in matches){
    var task=j;var b=ActionButton("",false);b.Margin=Pad(0,3);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
    var grid=Row(0,120);var labels=new StackPanel();Place(labels,Txt(j.Title,15,"#123458",true));Place(labels,Txt(j.Detail,13,"#436384"));Place(grid,labels);
    Place(grid,Txt(j.Change==null?"Read only  ›":"Change  ›",13,j.Change==null?"#106957":"#AA4818",true),1);
    b.Content=grid;b.Click+=(x,y)=>{chosen=task;w.DialogResult=true;};Place(results,b);
   }
  };
  w.Loaded+=(o,e)=>query.Focus();w.ShowDialog();if(chosen!=null)Start(chosen,true);
 }
}
}
