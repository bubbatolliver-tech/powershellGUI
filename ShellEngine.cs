using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PowerShellGuiApp {
 internal sealed class ShellEngine {
  internal readonly string PathName,Label,ShortName;
  internal readonly bool IsCore;
  ShellEngine(string path,bool core,string version){
   PathName=path; IsCore=core;
   Label=(core?"PowerShell ":"Windows PowerShell ")+version;
   ShortName=core?"PS 7":"PS 5.1";
  }
  public override string ToString(){return Label;}
  internal static readonly ShellEngine Desktop=new ShellEngine(
   Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),false,"5.1");
  internal static readonly ShellEngine Core=FindCore();
  static ShellEngine FindCore(){
   // This app is elevated. Never resolve a bare pwsh through PATH, an alias or a user setting.
   string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"PowerShell\7\pwsh.exe");
   try{
    if(File.Exists(path)){
     var info=FileVersionInfo.GetVersionInfo(path);
     if(info.ProductMajorPart==7)
      return new ShellEngine(path,true,string.Format("7.{0}.{1}",info.ProductMinorPart,info.ProductBuildPart));
    }
   }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.ComponentModel.Win32Exception){}
   return null;
  }
  internal static ShellEngine Choose(ShellEngine core,string saved){
   return saved=="5.1"&&File.Exists(Desktop.PathName)?Desktop:core??Desktop;
  }
  internal ShellEngine For(Job job){
   // Choose once before review. Never re-run a failed or partially completed command.
   if(!job.Custom&&(job.Group==Job.Policy||job.Group=="Policies & links"||
      (job.Group=="Policy results"&&job.Title=="GPO report")))return Desktop;
   return this;
  }
 }

 internal static class UserData {
  internal static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"powershellGUI");
  internal static string ReadPath(string current){
   if(File.Exists(current))return current;
   var root=Path.GetDirectoryName(Path.GetDirectoryName(current));
   if(string.IsNullOrEmpty(root))return current;
   var old=Path.Combine(root,"FalconPowerShell",Path.GetFileName(current));
   return File.Exists(old)?old:current;
  }
 }

 public partial class Dashboard {
  ShellEngine selectedEngine;
  ComboBox EngineBox{get{return Get<ComboBox>("EngineChoice");}}
  internal ShellEngine EngineFor(Job j){return selectedEngine.For(j);}
  void InitEngine(bool usePrefs){
   var box=EngineBox;
   var file=Path.Combine(UserData.Root,"engine.txt");
   string saved=null;
   if(usePrefs)try{if(File.Exists(file))saved=File.ReadAllText(file).Trim();}
    catch(IOException){}catch(UnauthorizedAccessException){}
   if(ShellEngine.Core!=null)box.Items.Add(ShellEngine.Core);
   if(File.Exists(ShellEngine.Desktop.PathName)||box.Items.Count==0)box.Items.Add(ShellEngine.Desktop);
   selectedEngine=ShellEngine.Choose(ShellEngine.Core,saved);
   box.SelectedItem=selectedEngine;
   UpdateEngineTip();
   box.SelectionChanged+=(o,e)=>{
    var next=box.SelectedItem as ShellEngine;
    if(next==null||next==selectedEngine)return;
    if(running!=null){box.SelectedItem=selectedEngine;return;}
    selectedEngine=next;UpdateEngineTip();
    if(usePrefs)try{
     Directory.CreateDirectory(UserData.Root);
     File.WriteAllText(file,next.IsCore?"7":"5.1");
    }catch(Exception ex){MessageBox.Show(Win,"The engine selection applies to this session only.\n"+ex.Message,"powershellGUI");}
    if(!InDirectory&&!InLookup){Reset();Render();}
   };
  }
  void UpdateEngineTip(){
   EngineBox.ToolTip=selectedEngine.PathName+"\nBuilt-in Group Policy cmdlets use Windows PowerShell 5.1."+
    (ShellEngine.Core==null?"\nPowerShell 7 was not found in Program Files\\PowerShell\\7.":"");
  }
 }
}
