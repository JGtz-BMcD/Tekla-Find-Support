#pragma warning disable 1633
#pragma reference "Tekla.Macros.Runtime"
#pragma reference "Tekla.Macros.Wpf.Runtime"
#pragma warning restore 1633
namespace UserMacros {
 public sealed class Macro {
  [Tekla.Macros.Runtime.MacroEntryPoint]
  public static void Run(Tekla.Macros.Runtime.IMacroRuntime runtime) {
   var wpf=runtime.Get<Tekla.Macros.Wpf.Runtime.IWpfMacroHost>();
   const string view="FindSupport.Supports";
   wpf.InvokeCommand("Panels","Show",view);
   string action="Find";
   if(action!="Find")wpf.View(view).Find(action).As.Button.Invoke();
  }
 }
}
