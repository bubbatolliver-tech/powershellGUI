using System;
using System.IO;
using System.Text;
using System.Security;
using System.Runtime.InteropServices;
using System.Linq;
using System.Collections.Generic;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace PowerShellGuiApp {
 public static class PasswordPipe {
  public const string Prefix="$NewAccountPassword = New-Object System.Security.SecureString; $pipe = [Console]::OpenStandardInput(); while (($lo = $pipe.ReadByte()) -ge 0) { $hi = $pipe.ReadByte(); if ($hi -lt 0) { throw 'Password input incomplete.' }; $NewAccountPassword.AppendChar([char]($lo + 256*$hi)) }; if (!$NewAccountPassword.Length) { throw 'Missing password.' }; $NewAccountPassword.MakeReadOnly();\r\n";
  public static string Escape(string s){
   var b=new StringBuilder();int slashes=0;
   foreach(char c in s){
    if(c=='\\'){slashes++;continue;}
    b.Append('\\',c=='"'?2*slashes+1:slashes);b.Append(c);slashes=0;
   }
   return b.Append('\\',2*slashes).ToString();
  }
  public static bool Same(SecureString a,SecureString b){
   if(a.Length==0||a.Length!=b.Length)return false;
   IntPtr x=IntPtr.Zero,y=IntPtr.Zero;
   try{x=Marshal.SecureStringToBSTR(a);y=Marshal.SecureStringToBSTR(b);int diff=0;
    for(int i=0;i<a.Length;i++) diff|=Marshal.ReadInt16(x,2*i)^Marshal.ReadInt16(y,2*i);
    return diff==0;
   }finally{if(x!=IntPtr.Zero)Marshal.ZeroFreeBSTR(x);if(y!=IntPtr.Zero)Marshal.ZeroFreeBSTR(y);}
  }
  public static void Send(SecureString secret,Stream pipe){
   IntPtr ptr=Marshal.SecureStringToBSTR(secret);
   try{for(int i=0;i<2*secret.Length;i++)pipe.WriteByte(Marshal.ReadByte(ptr,i));}
   finally{Marshal.ZeroFreeBSTR(ptr);pipe.Dispose();}
  }
 }
 public static class ButtonStore {
  public static List<Job> Read(string path,IEnumerable<Job> builtins){
   var result=new List<Job>();if(!File.Exists(path))return result;
   var names=new HashSet<string>(builtins.Select(j=>j.Title),StringComparer.OrdinalIgnoreCase);
   var xml=XDocument.Load(path);
   if(xml.Root.Name!="buttons")throw new InvalidDataException("Invalid custom button file.");
   foreach(var el in xml.Root.Elements("button")){
    var j=Job.Personal((string)el.Attribute("title")??"",el.Value);
    if(!names.Add(j.Title))throw new InvalidDataException("Duplicate button title.");
    result.Add(j);
   }
   return result;
  }
  public static void Write(string path,IEnumerable<Job> jobs){
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   var xml=new XDocument(new XElement("buttons",jobs.Where(j=>j.Custom).Select(j=>new XElement("button",new XAttribute("title",j.Title),j.Script))));
   string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{xml.Save(tmp);if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);}
   finally{if(File.Exists(tmp))File.Delete(tmp);}
  }
 }
 public partial class Dashboard {
  string PersonalFile {get{return Path.Combine(Path.GetDirectoryName(config),"buttons.xml");}}
  bool canWrite=true;
  void LoadPersonal(){
   try{jobs.AddRange(ButtonStore.Read(UserData.ReadPath(PersonalFile),jobs));}
   catch(Exception ex){canWrite=false;MessageBox.Show("Could not open your custom buttons. The original file has been preserved.\n"+UserData.ReadPath(PersonalFile)+"\n"+ex.Message,"powershellGUI");}
  }
  void ChangePersonal(Job old,Job next){
   if(!canWrite)throw new InvalidOperationException("Correct the saved buttons file and restart powershellGUI first.");
   var updated=jobs.Where(j=>j!=old).ToList();
   if(next!=null){
    if(updated.Any(x=>string.Equals(x.Title,next.Title,StringComparison.OrdinalIgnoreCase)))throw new ArgumentException("That name is already in use.");
    next.Favorite=old==null||old.Favorite;updated.Add(next);
   }
   ButtonStore.Write(PersonalFile,updated);jobs=updated;Persist();
   if(expanded)Expand();section=Job.Mine;Box("Search").Clear();Render();
  }
  void DeletePersonal(Job old){
   if(MessageBox.Show(Win,"Delete the saved button “"+old.Title+"”?","Delete custom button",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   try{ChangePersonal(old,null);}catch(Exception ex){MessageBox.Show(Win,ex.Message);}
  }
  Window Dialog(string title,out StackPanel p){
   var w=new Window{Title=title,Owner=Win,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,Icon=Win.Icon,Width=Math.Min(665,SystemParameters.WorkArea.Width),MaxHeight=SystemParameters.WorkArea.Height-20,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,FontFamily=Win.FontFamily,FontSize=14,Background=Brushes.White};
   p=new StackPanel{Margin=new Thickness(25)};
   w.Content=new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
   Place(p,Txt(title,23,"#153557",true));return w;
  }
  TextBlock Paragraph(StackPanel p,string text,string color="#536883"){
   var t=Txt(text,14,color);t.TextWrapping=TextWrapping.Wrap;t.Margin=new Thickness(0,7,0,5);Place(p,t);return t;
  }
  TextBox Entry(StackPanel p,string text,int height=38,bool script=false){
   var t=new TextBox{Text=text,Padding=Pad(10,7),Height=height,MaxLength=script?10000:512,BorderBrush=ColorOf("#B6CAE3"),AcceptsReturn=script,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
   if(script){t.FontFamily=new FontFamily("Consolas");t.Foreground=ColorOf("#132D4D");t.Background=ColorOf("#F4F7FB");}
   Place(p,t);return t;
  }
  Button ActionButton(string title,bool primary=true){
   return new Button{Content=title,Background=ColorOf(primary?"#205DCA":"#EAF1FB"),Foreground=primary?Brushes.White:ColorOf("#234571"),Padding=Pad(16,9),Margin=new Thickness(7,0,0,0),Style=(Style)Win.FindResource(typeof(Button))};
  }
  Button Bar(StackPanel p,string action){
   var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};
   Place(p,row);var cancel=ActionButton("Cancel",false);cancel.IsCancel=true;Place(row,cancel);var go=ActionButton(action);Place(row,go);return go;
  }
  void EditPersonal(Job old){
   StackPanel p;var w=Dialog(old==null?"Add custom button":"Edit custom button",out p);
   Paragraph(p,"Save only trusted, noninteractive commands. Scripts are stored as local text. Never include passwords, keys or tokens.");
   Paragraph(p,"Button name");var name=Entry(p,old==null?"":old.Title);
   Paragraph(p,selectedEngine.Label+" script");var code=Entry(p,old==null?"":old.Script,175,true);
   Paragraph(p,"Example   Get-Service -Name Spooler   •   Saving does not run the script.");
   var err=Paragraph(p,"","#B43B2A");var save=Bar(p,"Save button");
   save.Click+=(o,e)=>{try{ChangePersonal(old,Job.Personal(name.Text.Trim(),code.Text.Trim()));w.DialogResult=true;}catch(Exception ex){err.Text=ex.Message;}};
   w.Loaded+=(o,e)=>name.Focus();w.ShowDialog();
  }
  bool Review(Job j,string cmd,string target,string[] values,out SecureString secret){
   secret=null;SecureString answer=null;StackPanel p;var w=Dialog("Review   ·   "+j.Title,out p);
   Paragraph(p,j.Change??"Review this suggested command. It will only run after your approval.",j.Change==null?"#24549A":"#99441B");
   Paragraph(p,EngineFor(j).Label+"   ·   "+(EngineFor(j)==selectedEngine?"Selected engine":"Group Policy compatibility"),"#174C92");
   Paragraph(p,(j.Custom?"Starts on   ":"Target   ")+target,"#133C65");
   for(int i=0;i<values.Length;i++)Paragraph(p,j.Inputs[i]+"   •   "+values[i],"#153C62");
   var script=Entry(p,cmd,j.Custom?230:135,true);script.IsReadOnly=true;
   PasswordBox a=null,b=null;
   if(j.Secret){
    Paragraph(p,"New password and confirmation   •   Supplied privately as $NewAccountPassword");
    var pair=Row(0,0);Place(p,pair);
    a=new PasswordBox{Height=36,Padding=Pad(8,6),MaxLength=256,Margin=new Thickness(0,0,5,0),ToolTip="New password"};
    b=new PasswordBox{Height=36,Padding=Pad(8,6),MaxLength=256,ToolTip="Confirm password"};
    Place(pair,a);Place(pair,b,1);
   }
   var err=Paragraph(p,"","#B43B2A");var go=Bar(p,j.Secret?"Reset password":j.Change==null?"Approve and run":"Confirm and run");
   if(j.Change!=null)go.Background=ColorOf("#AE451D");
   go.Click+=(o,e)=>{
    if(j.Secret){
     using(var first=a.SecurePassword)using(var second=b.SecurePassword){
      if(!PasswordPipe.Same(first,second)){err.Text="Enter the same nonempty password twice.";return;}
      answer=first.Copy();answer.MakeReadOnly();
     }
    }
    w.DialogResult=true;
   };
   var result=w.ShowDialog();if(j.Secret){a.Clear();b.Clear();}secret=answer;return result==true;
  }
 }
}
