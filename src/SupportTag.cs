using Tekla.Structures.Model;

namespace SupportDrawings {
 internal static class SupportTag {
  internal const string Field = "BMCD_SUBSTRUCT_NAME";

  internal static string Read(ModelObject obj) {
   string value = "";
   obj.GetUserProperty(Field, ref value);
   return value.Trim();
  }
 }
}
