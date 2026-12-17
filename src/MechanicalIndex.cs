using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Tekla.Structures.Geometry3d;
using Tekla.Structures.Model;
using Tekla.Structures.Model.UI;

namespace SupportDrawings {
 internal sealed class MechanicalIndex {
  public class Item {
   public string Full {get;set;}
   public string Label {get;set;}
   public string SourceCategory {get;set;}
   public string SourceProperty {get;set;}
   public string SourceId {get;set;}
   public double? X {get;set;}
   public double? Y {get;set;}
   public double? Z {get;set;}
   public double? SizeX {get;set;}
   public double? SizeY {get;set;}
   public double? SizeZ {get;set;}
   public Point Center { get { return new Point(X.Value*1000,Y.Value*1000,Z.Value*1000); } }
   public bool Valid {
    get { return !String.IsNullOrWhiteSpace(Full) && new[]{X,Y,Z,SizeX,SizeY,SizeZ}.All(v=>v.HasValue && !Double.IsNaN(v.Value) && !Double.IsInfinity(v.Value) && Math.Abs(v.Value)<1e8)
      && SizeX>=0 && SizeY>=0 && SizeZ>=0; }
   }
  }
  public class Snapshot {
   public int Schema {get;set;}
   public string File {get;set;}
   public string DefaultTeklaModel {get;set;}
   public long ModifiedUtcTicks {get;set;}
   public bool RefreshRecommended {get;set;}
   public List<Item> Members {get;set;}
  }
  public readonly Dictionary<string,List<Item>> Locations;
  public readonly string Summary;
  MechanicalIndex(Snapshot data, Dictionary<string,List<Item>> locations) {
   Locations=locations;
   Summary=String.Format("{0} mechanical tags · {1} · {2:yyyy-MM-dd}{3}",locations.Count,Path.GetFileName(data.File),
    new DateTime(data.ModifiedUtcTicks,DateTimeKind.Utc).ToLocalTime(), data.RefreshRecommended?" · partial index":"");
  }
  public static MechanicalIndex Load(string path,Model model,bool bundled) {
   if (new FileInfo(path).Length>64*1024*1024) throw new InvalidDataException("Support index exceeds 64 MB.");
   var js=new JavaScriptSerializer { MaxJsonLength=64*1024*1024 };
   var data=js.Deserialize<Snapshot>(File.ReadAllText(path));
   if (data==null || data.Schema!=3 || data.Members==null || data.ModifiedUtcTicks<=0)
    throw new InvalidDataException("Choose a current Pipe Support Steel JSON index.");
   if (bundled && !String.Equals(data.DefaultTeklaModel,model.GetInfo().ModelName,StringComparison.OrdinalIgnoreCase)) return null;
   var rows=data.Members.Where(i=>i!=null && i.Valid).ToList();
   var locations=rows.Where(i=>i.SourceCategory=="Smart3D" && i.SourceProperty=="OID" && !String.IsNullOrWhiteSpace(i.SourceId))
    .GroupBy(i=>i.Full,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.ToList(),StringComparer.OrdinalIgnoreCase);
   if (locations.Count==0) throw new InvalidDataException("No tagged Smart 3D mechanical members with source IDs in this index.");
   ValidateAlignment(rows,model);
   return new MechanicalIndex(data,locations);
  }
  // IFC GlobalId is a 128-bit GUID encoded as 22 base-64 digits, most significant first.
  internal static Guid DecodeId(string text) {
   const string digits="0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz_$";
   if (text==null || text.Length!=22 || digits.IndexOf(text[0])>3) return Guid.Empty;
   string hex="";
   for (int i=0;i<22;) {
    int length=i==0?2:4;
    int n=0;
    for (int j=0;j<length;j++) {
     int digit=digits.IndexOf(text[i++]); if (digit<0) return Guid.Empty;
     n=n*64+digit;
    }
    hex+=n.ToString(length==2?"X2":"X6");
   }
   return new Guid(hex);
  }
  static void ValidateAlignment(List<Item> rows,Model model) {
   var anchors=rows.Where(i=>i.SourceCategory=="Element" && String.Equals(i.SourceProperty,"IfcGUID",StringComparison.OrdinalIgnoreCase))
    .GroupBy(i=>i.Full,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).OrderBy(i=>i.X).ToList();
   var toGlobal=model.GetWorkPlaneHandler().GetCurrentTransformationPlane().TransformationMatrixToGlobal;
   var hits=new List<Point>(); int checkedCount=0;
   int count=Math.Min(24,anchors.Count);
   for(int n=0;n<count;n++) {
    var row=anchors[n*(anchors.Count-1)/Math.Max(1,count-1)];
    var guid=DecodeId(row.SourceId); if (guid==Guid.Empty) continue;
    var id=model.GetIdentifierByGUID(guid.ToString());
    var part=id==null?null:model.SelectModelObject(id) as Part;
    if (part==null || !String.Equals(row.Full,SupportTag.Read(part),StringComparison.OrdinalIgnoreCase)) continue;
    var solid=part.GetSolid();
    if (solid==null || !solid.IsValid()) continue;
    var lo=solid.MinimumPoint; var hi=solid.MaximumPoint;
    var actual=toGlobal.Transform(new Point((lo.X+hi.X)/2,(lo.Y+hi.Y)/2,(lo.Z+hi.Z)/2));
    checkedCount++;
    if (Distance.PointToPoint(actual,row.Center)<=50) hits.Add(actual);
   }
   bool distributed=hits.Any(a=>hits.Any(b=>Distance.PointToPoint(a,b)>5000));
   if(hits.Count<3 || hits.Count*4<checkedCount*3 || !distributed)
    throw new InvalidDataException("Mechanical coordinates could not be verified against matching Tekla parts. Check the project, units and federation placement.");
  }
  public static AABB Bounds(IEnumerable<Item> items) {
   var corners=new List<Point>();
   foreach(var row in items) {
    var p=row.Center;
    corners.Add(new Point(p.X-row.SizeX.Value*500,p.Y-row.SizeY.Value*500,p.Z-row.SizeZ.Value*500));
    corners.Add(new Point(p.X+row.SizeX.Value*500,p.Y+row.SizeY.Value*500,p.Z+row.SizeZ.Value*500));
   }
   return new AABB(corners);
  }
 }
}
