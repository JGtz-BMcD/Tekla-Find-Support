using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Authentication;
using System.Reflection;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace SupportDrawings {
 internal static class Releases {
  internal const string Repository="JGtz-BMcD/Tekla-Find-Support";
  internal const string Page="https://github.com/"+Repository+"/releases";
  internal static readonly Version Installed=typeof(Releases).Assembly.GetName().Version;
  internal static string Stamp {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
   "SupplementalSteelFindSupport","release-check-v1.txt");}}
  internal static Version Cached() {
   Version found;
   return File.Exists(Stamp) && Version.TryParse(File.ReadAllText(Stamp),out found)?found:null;
  }
  internal static bool Due() {
   return !File.Exists(Stamp) || DateTime.UtcNow-File.GetLastWriteTimeUtc(Stamp)>=TimeSpan.FromDays(7);
  }
  internal static Version ReadLatest() {
   // Older .NET Framework hosts may default to TLS versions GitHub no longer accepts.
   using(var handler=new HttpClientHandler {SslProtocols=SslProtocols.Tls12})
   using(var client=new HttpClient(handler)) {
    client.Timeout=TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("Tekla-Find-Support/"+Installed.ToString(3));
    client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    string json=client.GetStringAsync("https://api.github.com/repos/"+Repository+"/releases/latest").GetAwaiter().GetResult();
    var release=new JavaScriptSerializer().Deserialize<Release>(json);
    Version version;
    if(release==null || !Version.TryParse((release.tag_name??"").TrimStart('v'),out version) || version.Build<0)
     throw new InvalidDataException("The latest release has an unrecognized version.");
    SupportFinder.WriteLocal(Stamp,version.ToString(3));
    return version;
   }
  }
  public sealed class Release {public string tag_name{get;set;}}
 }

 internal sealed partial class FinderForm {
  bool checking;
  DateTime retryAfter;
  string updateMessage="No completed check yet.";
  Label aboutStatus;
  Button checkButton;
  Button aboutButton;
  void VersionStatus(string message) {
   updateMessage=message;
   if(aboutStatus!=null && !aboutStatus.IsDisposed)aboutStatus.Text=message;
  }
  void DescribeVersion(Version latest) {
   bool newer=latest>new Version(Releases.Installed.ToString(3));
   if(aboutButton!=null)aboutButton.Text=newer?"About · update available":"About";
   VersionStatus((newer?"Update available":"Latest published version")+" · "+latest.ToString(3)+
    Environment.NewLine+"Last checked "+File.GetLastWriteTime(Releases.Stamp).ToString("g"));
  }
  async void CheckVersion(bool manual) {
   if(checking || (!manual && DateTime.UtcNow<retryAfter))return;
   checking=true;
   if(checkButton!=null)checkButton.Enabled=false;
   try {
    var previous=Releases.Cached();
    if(previous!=null)DescribeVersion(previous);
    if(!manual && previous!=null && !Releases.Due())return;
    VersionStatus("Checking GitHub releases…");
    var latest=await Task.Run(()=>Releases.ReadLatest());
    if(!IsDisposed)DescribeVersion(latest);
   } catch(Exception ex) {
    retryAfter=DateTime.UtcNow.AddHours(24);
    if(!IsDisposed)VersionStatus("Could not check GitHub releases. "+ex.Message);
   } finally {
    checking=false;
    if(checkButton!=null && !checkButton.IsDisposed)checkButton.Enabled=true;
   }
  }
  void ShowAbout() {
   using(var dialog=Dialog("About Find Support",325)){
    var grid=Fields(dialog);
    Field(grid,"Installed version",new Label{Text=Releases.Installed.ToString(3)+" · Tekla Structures 2024",AutoSize=true});
    aboutStatus=new Label{Text=updateMessage,AutoSize=true,MaximumSize=new System.Drawing.Size(350,0)};
    Field(grid,"GitHub releases",aboutStatus);
    checkButton=new Button{Text="Check now",AutoSize=true,Enabled=!checking};Field(grid,"",checkButton);
    checkButton.Click+=(s,e)=>CheckVersion(true);
    var releases=new LinkLabel{Text="View releases and installers",AutoSize=true};Field(grid,"",releases);
    releases.LinkClicked+=(s,e)=>Run(()=>Process.Start(new ProcessStartInfo(Releases.Page){UseShellExecute=true}));
    Field(grid,"",new Label{Text="Checks weekly while Find Support is open.",AutoSize=true});
    Footer(dialog,"Close",false);
    try {dialog.ShowDialog(this);}finally{aboutStatus=null;checkButton=null;}
   }
  }
 }
}
