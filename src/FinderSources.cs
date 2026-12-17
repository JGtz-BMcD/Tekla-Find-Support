using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using PipeSupportSteel;

namespace SupportDrawings {
 internal sealed partial class SupportFinder {
  internal sealed class WorkbookSnapshot {
   public string Source {get;set;}
   public DateTime CheckedUtc {get;set;}
   public Dictionary<string,DesignState> Tags {get;set;}
  }
  internal ProjectSettings Team {get; private set;}
  internal WorkbookSnapshot Workbook {get; private set;}
  internal readonly FinderDisplay Display=new FinderDisplay();
  internal string WorkbookLink {get {return Workbook==null?Team.DesignWorkbook:Workbook.Source;}}
  internal string LocationLink {
   get {var p=Path.Combine(cacheDir,"mechanical-path.txt");return File.Exists(p)?File.ReadAllText(p):"";}
  }
  internal static bool IsOnline(string value) {
   Uri uri; return Uri.TryCreate(value,UriKind.Absolute,out uri) && !uri.IsFile;
  }
  internal void UseBundled() {
   CheckModel();
   string path=Path.Combine(InstallDirectory,"locations.json");
   var next=File.Exists(path)?MechanicalIndex.Load(path,model,true):null;
   File.Delete(Path.Combine(cacheDir,"mechanical-path.txt"));Display.Clear();ClearLabels();Mechanical=next;
   MechanicalStatus=next==null?"Choose a mechanical index for this model.":next.Summary;
  }
  string RemoteCache(string link) {
   using(var hash=SHA256.Create()) return Path.Combine(cacheDir,BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(link))).Replace("-","")+".json");
  }
  internal static readonly string InstallDirectory=Path.GetDirectoryName(typeof(SupportFinder).Assembly.Location);
  static readonly string Helper=Path.Combine(InstallDirectory,"SharePoint","WorkbookReader.exe");
  void OpenSources() {
   var js=new JavaScriptSerializer();
   string defaults=Path.Combine(InstallDirectory,"team.json");
   string scope=Path.Combine(InstallDirectory,"team-model.txt");
   Team=File.Exists(scope) && ModelName.Equals(File.ReadAllText(scope).Trim(),StringComparison.OrdinalIgnoreCase) && File.Exists(defaults)?
    js.Deserialize<ProjectSettings>(File.ReadAllText(defaults)):new ProjectSettings();
   Workbook=null;
   var cached=Path.Combine(cacheDir,"engineering.json");
   if(File.Exists(cached)) {
    try {var saved=js.Deserialize<WorkbookSnapshot>(File.ReadAllText(cached));
     if(saved!=null && saved.Tags!=null && !String.IsNullOrWhiteSpace(saved.Source)) {
      saved.Tags=new Dictionary<string,DesignState>(saved.Tags,StringComparer.OrdinalIgnoreCase);
      Workbook=saved;
     }
    } catch(ArgumentException) { }
   }
   Display.Configure(cacheDir,Team);
  }
  internal async Task SyncWorkbook(string link,bool interactive,CancellationToken cancel) {
   if(String.IsNullOrWhiteSpace(link)) throw new InvalidOperationException("Enter the engineering workbook link.");
   var settings=Team; string expected=cacheDir;
   var data=await Task.Run(()=>{
    Func<string,DesignTracker> read=file=>DesignTracker.Load(file,settings,false,cancel);
    var tracker=IsOnline(link)?SharePointWorkbook.Read(new Uri(link),interactive,read,cancel,Helper):read(link);
    if(tracker.Tags.Count==0) throw new InvalidDataException("No project support tags in the workbook.");
    return new WorkbookSnapshot {Source=link,Tags=tracker.Tags,CheckedUtc=DateTime.UtcNow};
   },cancel);
   cancel.ThrowIfCancellationRequested(); CheckModel();
   if(cacheDir!=expected) throw new InvalidOperationException("Model changed during workbook check.");
   WriteLocal(Path.Combine(cacheDir,"engineering.json"),new JavaScriptSerializer().Serialize(data));
   Workbook=data;
  }
  internal async Task SyncLocations(string link,bool interactive,CancellationToken cancel) {
   string expected=cacheDir;
   string json=await Task.Run(()=>SharePointWorkbook.Read(new Uri(link),interactive,path=>{
    if(new FileInfo(path).Length>64*1024*1024)throw new InvalidDataException("Support index exceeds 64 MB.");
    return File.ReadAllText(path);
   },cancel,Helper,true),cancel);
   cancel.ThrowIfCancellationRequested(); CheckModel();
   if(cacheDir!=expected) throw new InvalidOperationException("Model changed during index check.");
   string pathFinal=RemoteCache(link),tmp=Path.GetTempFileName();
   try {
    File.WriteAllText(tmp,json);var next=MechanicalIndex.Load(tmp,model,false);
    WriteLocal(pathFinal,json);WriteLocal(Path.Combine(cacheDir,"mechanical-path.txt"),link);
    Display.Clear();ClearLabels();Mechanical=next;MechanicalStatus=next.Summary;
   } finally {File.Delete(tmp);}
  }
 }
}
