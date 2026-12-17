using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using PipeSupportSteel;
using Tekla.Structures.Geometry3d;
using Tekla.Structures.Model.UI;

namespace SupportDrawings {
 internal sealed class FinderDisplay {
  public class Options {
   public bool Nearby {get;set;}
   public bool Group {get;set;}
   public bool StatusColors {get;set;}
   public int RangeFeet {get;set;}
   public int Limit {get;set;}
   public int DefaultsVersion {get;set;}
   public int ClearanceInches {get;set;}
  }
  public Options Settings {get; private set;}
  string settingsPath;
  double merge;
  readonly List<ClipPlane> planes=new List<ClipPlane>();
  AABB box;
  AABB sectionBounds;
  View sectionView;
  public bool HasBox { get {return box!=null;} }
  int boxView, labelView;
  internal class Anchor {
   public string Tag,Text;
   public Point Center;
   public AABB Bounds;
   public AABB[] Members;
   public override string ToString(){return Tag+"   "+Center;}
  }
  MechanicalIndex prepared;
  bool grouped;
  List<Anchor> anchors;
  readonly Dictionary<Anchor,int> graphics=new Dictionary<Anchor,int>();
  readonly GraphicsDrawer drawer=new GraphicsDrawer();
  internal void Configure(string dir,ProjectSettings team) {
   settingsPath=Path.Combine(dir,"display-v1.json");merge=team.LocationMergeMm;prepared=null;
   Settings=new Options{Group=team.OneLabelPerLocation,StatusColors=true,Limit=50,DefaultsVersion=2,RangeFeet=(int)Math.Round(1000*Math.Pow(.01,team.DistanceLevel/100.0)),ClearanceInches=24};
   if(File.Exists(settingsPath)) try {
    var v=new JavaScriptSerializer().Deserialize<Options>(File.ReadAllText(settingsPath));
    if(v!=null && v.Limit>=1 && v.Limit<=500 && v.RangeFeet>=1 && v.RangeFeet<=1000 && v.ClearanceInches>=1 && v.ClearanceInches<=240) {
     if(v.DefaultsVersion<2 && v.Limit==team.MaxLabels)v.Limit=50;
     v.DefaultsVersion=2;Settings=v;
    }
   } catch(ArgumentException) {}
  }
  public void Save() {SupportFinder.WriteLocal(settingsPath,new JavaScriptSerializer().Serialize(Settings));}
  public void ClearNearby() { if(graphics.Count>0) drawer.RemoveTemporaryGraphicsObjects(graphics.Values.ToArray()); graphics.Clear(); labelView=0; }
  public void ClearBox() {
   for(int i=planes.Count-1;i>=0;i--) {
    var plane=planes[i];
    if(plane.Delete() || !plane.View.IsVisible() || plane.View.GetClipPlanes().Count==0) planes.RemoveAt(i);
   }
   if(planes.Count!=0) throw new InvalidOperationException("Could not clear every finder clip plane. Activate the sectioned view and try Clear box.");
   box=null;sectionView=null;sectionBounds=null;
  }
  public void Clear() {ClearNearby();ClearBox();}
  public void Section(View view,AABB bounds) {
   ClearBox();
   if(view.GetClipPlanes().Count>0)throw new InvalidOperationException("This view already has clip planes. Use an unclipped view for a six-sided box.");
   double pad=Settings.ClearanceInches*25.4;
   var lo=bounds.MinPoint;var hi=bounds.MaxPoint;
   var min=new Point(lo.X-pad,lo.Y-pad,lo.Z-pad);var max=new Point(hi.X+pad,hi.Y+pad,hi.Z+pad);
   var c=new Point((lo.X+hi.X)/2,(lo.Y+hi.Y)/2,(lo.Z+hi.Z)/2);
   var points=new[]{new Point(min.X,c.Y,c.Z),new Point(max.X,c.Y,c.Z),new Point(c.X,min.Y,c.Z),new Point(c.X,max.Y,c.Z),new Point(c.X,c.Y,min.Z),new Point(c.X,c.Y,max.Z)};
   var normals=new[]{new Vector(-1,0,0),new Vector(1,0,0),new Vector(0,-1,0),new Vector(0,1,0),new Vector(0,0,-1),new Vector(0,0,1)};
   try {
    for(int i=0;i<6;i++){
     var plane=new ClipPlane {View=view,Location=points[i],UpVector=normals[i],IsScissorVisible=false,IsBorderVisible=false};
     if(!plane.Insert()) throw new InvalidOperationException("Tekla could not create the section box in this view.");
     planes.Add(plane);
    }
    box=new AABB(min,max);boxView=view.Identifier.ID;sectionBounds=bounds;sectionView=view;
   } catch { ClearBox();throw; }
  }
  internal void Resize(int change) {
   if(sectionBounds==null)throw new InvalidOperationException("Create a Find Support section box first.");
   if(!sectionView.IsVisible())throw new InvalidOperationException("Open the sectioned view before resizing.");
   var view=sectionView;var bounds=sectionBounds;int before=Settings.ClearanceInches;
   int next=Math.Max(1,Math.Min(240,before+change));
   if(next==before)return;
   Settings.ClearanceInches=next;
   try {Section(view,bounds);} catch {Settings.ClearanceInches=before;throw;}
   Save();
  }
  // Join touching member extents of each full tag into distinct physical locations.
  List<Anchor> Prepare(MechanicalIndex index,bool group) {
   var output=new List<Anchor>();
   foreach(var pair in index.Locations) {
    var list=pair.Value;var boxes=list.Select(i=>MechanicalIndex.Bounds(new[]{i})).ToArray();
    int[] parent=Enumerable.Range(0,list.Count).ToArray();
    Func<int,int> root=i=>{while(parent[i]!=i)i=parent[i];return i;};
    if(group) for(int i=1;i<list.Count;i++)for(int j=0;j<i;j++) {
     var a=boxes[i];var b=boxes[j];
     double dx=Math.Max(0,Math.Max(a.MinPoint.X-b.MaxPoint.X,b.MinPoint.X-a.MaxPoint.X));
     double dy=Math.Max(0,Math.Max(a.MinPoint.Y-b.MaxPoint.Y,b.MinPoint.Y-a.MaxPoint.Y));
     double dz=Math.Max(0,Math.Max(a.MinPoint.Z-b.MaxPoint.Z,b.MinPoint.Z-a.MaxPoint.Z));
     if(dx*dx+dy*dy+dz*dz<=merge*merge)parent[root(i)]=root(j);
    }
    foreach(var g in Enumerable.Range(0,list.Count).GroupBy(root)) {
     var a=MechanicalIndex.Bounds(g.Select(i=>list[i]));var p=a.MinPoint;var q=a.MaxPoint;
     output.Add(new Anchor {Tag=pair.Key,Text=list[g.First()].Label??pair.Key,Bounds=a,Members=g.Select(i=>boxes[i]).ToArray(),Center=new Point((p.X+q.X)/2,(p.Y+q.Y)/2,(p.Z+q.Z)/2)});
    }
   }
   return output;
  }
  internal List<Anchor> AtPoint(MechanicalIndex index,Point picked) {
   var locations=(prepared==index && grouped && anchors!=null)?anchors:Prepare(index,true);
   return locations.Select(a=>new {Anchor=a,Distance=a.Members.Min(b=>DistanceToBox(picked,b))})
    .Where(x=>x.Distance<=150).OrderBy(x=>x.Distance).ThenBy(x=>x.Anchor.Tag)
    .Select(x=>x.Anchor).ToList();
  }
  internal static double DistanceToBox(Point p,AABB box) {
   double dx=Math.Max(0,Math.Max(box.MinPoint.X-p.X,p.X-box.MaxPoint.X));
   double dy=Math.Max(0,Math.Max(box.MinPoint.Y-p.Y,p.Y-box.MaxPoint.Y));
   double dz=Math.Max(0,Math.Max(box.MinPoint.Z-p.Z,p.Z-box.MaxPoint.Z));
   return Math.Sqrt(dx*dx+dy*dy+dz*dz);
  }
  internal void Draw(MechanicalIndex index,ProjectSettings team,SupportFinder.WorkbookSnapshot workbook,string selected) {
   if(index==null || (!Settings.Nearby && selected==null)) {ClearNearby();return;}
   var view=ViewHandler.GetActiveView();if(view==null) {ClearNearby();return;}
   if(prepared!=index || grouped!=Settings.Group) {ClearNearby();anchors=Prepare(index,Settings.Group);prepared=index;grouped=Settings.Group;}
   if(labelView!=view.Identifier.ID) ClearNearby();
   labelView=view.Identifier.ID;
   var camera=new ViewCamera {View=view};if(!camera.Select())return;
   double radius=Settings.RangeFeet*304.8;
   // Orthographic cameras can sit kilometers from the model. In that projection
   // rank by perpendicular distance to the view axis as the designer pans.
   var eye=camera.Location;var axis=camera.DirectionVector.GetNormal();
   bool perspective=view.IsPerspectiveViewProjection();
   var chosen=anchors.Where(a=>box==null || boxView!=labelView || box.IsInside(a.Center))
    .Select(a=>{
     var delta=new Vector(a.Center.X-eye.X,a.Center.Y-eye.Y,a.Center.Z-eye.Z);
     double along=Vector.Dot(delta,axis);
     double squared=Vector.Dot(delta,delta);
     return new{A=a,D=Math.Sqrt(Math.Max(0,perspective?squared:squared-along*along)),Pick=String.Equals(a.Tag,selected,StringComparison.OrdinalIgnoreCase)};
    })
    .Where(x=>x.Pick || (Settings.Nearby && x.D<=radius)).OrderByDescending(x=>x.Pick).ThenBy(x=>x.D)
    .Take(Settings.Limit).Select(x=>x.A).ToList();
   var keep=new HashSet<Anchor>(chosen);
   foreach(var old in graphics.Keys.Where(a=>!keep.Contains(a)).ToArray()) {drawer.RemoveTemporaryGraphicsObject(graphics[old]);graphics.Remove(old);}
   var rules=team.TrackerLayout.EffectiveRules(team);
   foreach(var a in chosen.Where(a=>!graphics.ContainsKey(a))) {
    string hex=team.LabelTextColor;DesignState state;
    if(Settings.StatusColors && workbook!=null && workbook.Tags.TryGetValue(a.Tag,out state) && (int)state>0 && (int)state<=rules.Count && rules[(int)state-1].Highlight) hex=rules[(int)state-1].Color;
    var rgb=System.Drawing.ColorTranslator.FromHtml(hex);
    int id=drawer.DrawTextToView(a.Center,a.Text,new Color(rgb.R/255.0,rgb.G/255.0,rgb.B/255.0),view);
    if(id!=0)graphics[a]=id;
   }
  }
 }
}
