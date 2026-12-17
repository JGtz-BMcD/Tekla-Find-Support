using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Threading;
using Tekla.Structures.Model;
using Tekla.Structures.Model.UI;
using Forms = System.Windows.Forms;

namespace SupportDrawings {
 public sealed class FindSupportFeature : Fusion.App.Feature {
  public const string ViewId = "FindSupport.Supports";
  public override void Initialize() {
   base.Initialize();
   Host.UI.Resources["FindSupport.Title"] = "Find Support";
  }
  [Fusion.PublishedView(ViewId, ViewType=typeof(SupportPane))]
  [Fusion.PublishedViewMetadata("Panel.Location","Side")]
  [Fusion.PublishedViewMetadata("Panel.HeaderTextKey","FindSupport.Title")]
  [Fusion.PublishedViewMetadata("Panel.HeaderGeometryKey","Geometry.Tag")]
  [Fusion.PublishedViewMetadata("Panel.Order",99)]
  public Fusion.ViewModel CreatePane(object parameter) { return new PaneModel(); }

  public override void Stopping(CancelEventArgs args) {
   if (!args.Cancel) SupportPane.Shutdown();
   base.Stopping(args);
  }
 }
 public sealed class PaneModel : Fusion.ViewModel { }

 public sealed class SupportPane : UserControl {
  static FinderForm finder;
  static WindowsFormsHost currentHost;
  readonly WindowsFormsHost host = new WindowsFormsHost();
  public SupportPane() {
   var panel = new DockPanel();
   var commands = new WrapPanel();
   AddCommand(commands,"Pick","Section here",Pick);
   AddCommand(commands,"Larger","Larger box",()=>Command("--larger"));
   AddCommand(commands,"Smaller","Smaller box",()=>Command("--smaller"));
   AddCommand(commands,"Clear","Clear box",()=>Command("--clear"));
   DockPanel.SetDock(commands,Dock.Bottom);
   panel.Children.Add(commands);
   panel.Children.Add(host);
   Content = panel;
   Loaded += (s,e)=>Attach();
   Unloaded += (s,e)=>{if (currentHost==host) {host.Child=null;currentHost=null;}};
  }
  void AddCommand(Panel panel,string id,string title,Action action) {
   var button=new Button {Name=id,Content=title,Margin=new Thickness(2),Padding=new Thickness(5,2,5,2)};
   AutomationProperties.SetAutomationId(button,id);
   button.Click+=(s,e)=>Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
    try { Attach(); action(); }
    catch(Exception ex) { Tekla.Structures.Model.Operations.Operation.DisplayPrompt(ex.Message); }
   }));
   panel.Children.Add(button);
  }
  void Attach() {
   if(currentHost==host && host.Child!=null)return;
   if(currentHost!=null)currentHost.Child=null;
   if(finder==null) finder=new FinderForm {TopLevel=false,FormBorderStyle=Forms.FormBorderStyle.None,Dock=Forms.DockStyle.Fill};
   currentHost=host;
   host.Child=finder;
   finder.Show();
  }
  static void Command(string name) { finder.RibbonCommand(new[]{name}); }
  static void Pick() {
   var model=new Model();
   Tekla.Structures.Geometry3d.Point picked;
   try {picked=new Picker().PickPoint("Pick a point on the support to section (Esc to cancel)");}
   catch(ApplicationException){return;}
   var view=ViewHandler.GetActiveView();
   if(view==null)return;
   var point=model.GetWorkPlaneHandler().GetCurrentTransformationPlane().TransformationMatrixToGlobal.Transform(picked);
   var ci=CultureInfo.InvariantCulture;
   finder.RibbonCommand(new[]{"--pick",point.X.ToString("R",ci),point.Y.ToString("R",ci),point.Z.ToString("R",ci),
    view.Identifier.ID.ToString(ci),model.GetProjectInfo().GUID.ToString()});
  }
  internal static void Shutdown() {
   if(finder==null)return;
   if(finder.InvokeRequired){finder.Invoke(new Action(Shutdown));return;}
   if(currentHost!=null)currentHost.Child=null;
   currentHost=null;
   finder.Close();finder.Dispose();finder=null;
  }
 }
}
