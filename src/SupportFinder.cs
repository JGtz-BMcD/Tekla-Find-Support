using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
using Tekla.Structures;
using Tekla.Structures.Geometry3d;
using Tekla.Structures.Model;
using Tekla.Structures.Model.UI;

namespace SupportDrawings {
 internal sealed partial class SupportFinder {
  readonly Model model = new Model();
  Dictionary<string,List<int>> members = new Dictionary<string,List<int>>(StringComparer.OrdinalIgnoreCase);
  string modelPath,cacheDir,projectId;
  string selectedMechanical;
  internal bool AutoSection;
  public string SteelStatus {get;private set;}
  public string MechanicalStatus {get;private set;}
  public MechanicalIndex Mechanical {get;private set;}
  public string ModelName { get; private set; }
  public IEnumerable<string> Tags { get { return members.Keys.OrderBy(tag => tag, StringComparer.OrdinalIgnoreCase); } }

  public void Refresh() { Open(false); }
  public void Open(bool allowCache) {
   Display.Clear();
   ClearLabels();
   if (!model.GetConnectionStatus()) throw new InvalidOperationException("Open a model in Tekla Structures 2024 and click Refresh.");
   var info = model.GetInfo();
   modelPath=info.ModelPath;
   ModelName=info.ModelName;
   projectId=Convert.ToString(model.GetProjectInfo().GUID);
   using (var hash=SHA256.Create()) {
    var key=Encoding.UTF8.GetBytes((modelPath+"|"+ModelName+"|"+projectId).ToUpperInvariant());
    cacheDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SupplementalSteelFindSupport",BitConverter.ToString(hash.ComputeHash(key)).Replace("-",""));
   }
   members=new Dictionary<string,List<int>>(StringComparer.OrdinalIgnoreCase);
   Mechanical=null;
   var cache=Path.Combine(cacheDir,"steel-v1.json");
   bool cached=false;
   if (allowCache && File.Exists(cache)) {
    try {
     var loaded=new JavaScriptSerializer().Deserialize<Dictionary<string,List<int>>>(File.ReadAllText(cache));
     if (loaded!=null && loaded.All(k=>!String.IsNullOrWhiteSpace(k.Key) && k.Value!=null && k.Value.Count>0)) {
      members=new Dictionary<string,List<int>>(loaded,StringComparer.OrdinalIgnoreCase);
      SteelStatus="Steel cached "+File.GetLastWriteTime(cache).ToString("g"); cached=true;
     }
    } catch (Exception) { /* A damaged or unreadable local cache can be rebuilt from the model. */ }
   }
   if (!cached) {
    members=Scan();
    SteelStatus="Steel refreshed "+DateTime.Now.ToString("g");
    try { WriteLocal(cache,new JavaScriptSerializer().Serialize(members)); }
    catch (Exception e) { SteelStatus="Steel refreshed; cache unavailable: "+e.Message; }
   }
   try {
    string link=Path.Combine(cacheDir,"mechanical-path.txt");
    bool linked=File.Exists(link);
    string path=linked?File.ReadAllText(link):Path.Combine(InstallDirectory,"locations.json");
    if(linked && IsOnline(path)) path=RemoteCache(path);
    if(linked || File.Exists(path)) Mechanical=MechanicalIndex.Load(path,model,!linked);
    MechanicalStatus=Mechanical==null?"Choose a mechanical index for this model.":Mechanical.Summary;
   } catch(Exception e) { MechanicalStatus=e.Message; }
   OpenSources();
  }
  internal static void WriteLocal(string path,string content) {
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try {
    File.WriteAllText(temp,content);
    try { File.Move(temp,path); } catch(IOException) { if (!File.Exists(path)) throw; File.Replace(temp,path,null); }
   } finally { if(File.Exists(temp)) File.Delete(temp); }
  }
  public void LinkMechanical(string path) {
   CheckModel();
   var next=MechanicalIndex.Load(path,model,false);
   WriteLocal(Path.Combine(cacheDir,"mechanical-path.txt"),path);
   Display.Clear(); ClearLabels(); Mechanical=next; MechanicalStatus=next.Summary;
  }
  Dictionary<string,List<int>> Scan() {
   var scanned=new Dictionary<string,List<int>>(StringComparer.OrdinalIgnoreCase);
   var parts = model.GetModelObjectSelector().GetAllObjectsWithType(new Type[]{typeof(Part)});
   while (parts.MoveNext()) {
    var part = (Part)parts.Current;
    string tag = SupportTag.Read(part);
    if (!Regex.IsMatch(tag, @"(^|-)TS-\d+$", RegexOptions.IgnoreCase)) continue;
    List<int> ids;
    if (!scanned.TryGetValue(tag, out ids)) scanned.Add(tag, ids = new List<int>());
    ids.Add(part.Identifier.ID);
   }
   return scanned;
  }

  public static bool Matches(string tag, string query) {
   query = query.Trim();
   if (Regex.IsMatch(query, @"^(TS-)?[0-9]+$", RegexOptions.IgnoreCase)) {
    string number = query.Substring(query.LastIndexOf('-') + 1).TrimStart('0');
    return tag.Substring(tag.LastIndexOf('-') + 1).TrimStart('0') == number;
   }
   return tag.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
  }

  internal void CheckModel() {
   if (!model.GetConnectionStatus() || !String.Equals(modelPath,model.GetInfo().ModelPath,StringComparison.OrdinalIgnoreCase)
    || projectId!=Convert.ToString(model.GetProjectInfo().GUID))
    throw new InvalidOperationException("The model changed. Click Refresh.");
  }
  internal void SectionAt(string[] args,Func<List<FinderDisplay.Anchor>,FinderDisplay.Anchor> choose) {
   CheckModel();
   var ci=System.Globalization.CultureInfo.InvariantCulture;
   var view=ViewHandler.GetActiveView();
   if(args.Length!=6 || view==null || args[4]!=view.Identifier.ID.ToString(ci) || !String.Equals(projectId,args[5],StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("The model or view changed. Pick the support again.");
   if(Mechanical==null)throw new InvalidOperationException("Load the mechanical support index first.");
   var p=new Point(double.Parse(args[1],ci),double.Parse(args[2],ci),double.Parse(args[3],ci));
   var hits=Display.AtPoint(Mechanical,p);
   if(hits.Count==0)throw new InvalidOperationException("No indexed mechanical support here. Snap to a support member or use Find Support.");
   var hit=hits.Count==1?hits[0]:choose(hits);
   if(hit==null)return;
   CheckModel();
   if(ViewHandler.GetActiveView()==null || ViewHandler.GetActiveView().Identifier.ID!=view.Identifier.ID)
    throw new InvalidOperationException("The active view changed. Pick the support again.");
   Display.Section(view,hit.Bounds);selectedMechanical=hit.Tag;UpdateLabels();
   Tekla.Structures.Model.Operations.Operation.DisplayPrompt("Sectioned "+hit.Tag);
  }
  public void ClearLabels() {
   selectedMechanical=null; Display.ClearNearby();
  }
  internal void UpdateLabels() {
   if(Mechanical==null || (!Display.Settings.Nearby && selectedMechanical==null))return;
   CheckModel();Display.Draw(Mechanical,Team,Workbook,selectedMechanical);
  }
  internal void SetSection(string tag,bool mechanical) {
   CheckModel();var view=ViewHandler.GetActiveView();if(view==null)throw new InvalidOperationException("Activate a model view.");
   AABB bounds;
   if(mechanical) {
    if(Mechanical==null || !Mechanical.Locations.ContainsKey(tag))throw new InvalidOperationException("No indexed mechanical location for "+tag);
    bounds=MechanicalIndex.Bounds(Mechanical.Locations[tag]);
   } else {
    var target=ReadTarget(tag);var m=model.GetWorkPlaneHandler().GetCurrentTransformationPlane().TransformationMatrixToGlobal;
    var lo=target.Raw.MinPoint;var hi=target.Raw.MaxPoint;
    bounds=new AABB(from x in new[]{lo.X,hi.X} from y in new[]{lo.Y,hi.Y} from z in new[]{lo.Z,hi.Z} select m.Transform(new Point(x,y,z)));
   }
   Display.Section(view,bounds);
  }
  public void ShowMechanical(string tag) {
   CheckModel();
   if (Mechanical==null || !Mechanical.Locations.ContainsKey(tag)) throw new InvalidOperationException("No mechanical location for this tag.");
   var view=ViewHandler.GetActiveView();
   if(view==null) throw new InvalidOperationException("Activate a rendered Tekla model view first.");
   var items=Mechanical.Locations[tag];
   var bounds=MechanicalIndex.Bounds(items);
   var min=bounds.MinPoint; var max=bounds.MaxPoint;
   double pad=Math.Max(600,0.15*Math.Max(max.X-min.X,Math.Max(max.Y-min.Y,max.Z-min.Z)));
   var planes=model.GetWorkPlaneHandler(); var previous=planes.GetCurrentTransformationPlane();
   if (!planes.SetCurrentTransformationPlane(new TransformationPlane())) throw new InvalidOperationException("Could not use model coordinates.");
   try {
    if (!ViewHandler.ZoomToBoundingBox(view,new AABB(new Point(min.X-pad,min.Y-pad,min.Z-pad),new Point(max.X+pad,max.Y+pad,max.Z+pad))))
     throw new InvalidOperationException("Tekla could not frame the mechanical location.");
    if(AutoSection) Display.Section(view,bounds);else Display.ClearBox();
    selectedMechanical=tag;Display.Draw(Mechanical,Team,Workbook,tag);
   } finally { if (!planes.SetCurrentTransformationPlane(previous)) throw new InvalidOperationException("Restore the previous Tekla work plane before continuing."); }
  }
  public Target ReadTarget(string tag) {
   CheckModel();
   var target = new Target();
   var corners = new List<Point>();
   foreach (int id in members[tag]) {
    var part = model.SelectModelObject(new Identifier(id)) as Part;
    if (part == null || !String.Equals(tag,SupportTag.Read(part),StringComparison.OrdinalIgnoreCase))
     throw new InvalidOperationException("A member was deleted or retagged. Click Refresh.");
    var solid = part.GetSolid();
    if (solid == null || !solid.IsValid()) throw new InvalidOperationException("Could not read the solid for part " + id);
    corners.Add(solid.MinimumPoint);
    corners.Add(solid.MaximumPoint);
    target.Parts.Add(part);
    var welds = part.GetWelds();
    if (welds == null) throw new InvalidOperationException("Could not read connected welds for part " + id);
    while (welds.MoveNext()) {
     var weld = welds.Current;
     target.Welds[weld.Identifier.ID] = weld;
    }
   }
   var bounds = new AABB(corners);
   target.Raw=bounds;
   var min = bounds.MinPoint;
   var max = bounds.MaxPoint;
   double pad = Math.Max(250, 0.15 * Math.Max(max.X-min.X,Math.Max(max.Y-min.Y,max.Z-min.Z)));
   target.Bounds = new AABB(new Point(min.X-pad,min.Y-pad,min.Z-pad),new Point(max.X+pad,max.Y+pad,max.Z+pad));
   return target;
  }

  internal sealed class Target {
   public AABB Bounds,Raw;
   public readonly ArrayList Parts = new ArrayList();
   public readonly Dictionary<int,ModelObject> Welds = new Dictionary<int,ModelObject>();
   public void Show(bool selectWelds) {
    if (!ViewHandler.ZoomToBoundingBox(Bounds)) throw new InvalidOperationException("Activate a Tekla model view and try again.");
    var selection = new ArrayList(Parts);
    if (selectWelds) selection.AddRange(Welds.Values.ToArray());
    if (!new Tekla.Structures.Model.UI.ModelObjectSelector().Select(selection))
     throw new InvalidOperationException("The view was framed, but Tekla could not select the objects.");
   }
  }
 }
}
