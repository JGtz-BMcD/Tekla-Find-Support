using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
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
  readonly TextBox search = new TextBox {Name="SupportSearch",MinHeight=28,VerticalContentAlignment=VerticalAlignment.Center};
  public SupportPane() {
   var panel = new DockPanel();
   var entry=new StackPanel {Margin=new Thickness(10,6,10,2)};
   var caption=new Label {Content="_Support number or tag",Target=search,Padding=new Thickness(0,0,0,2)};
   AutomationProperties.SetLabeledBy(search,caption);
   AutomationProperties.SetAutomationId(search,search.Name);
   entry.Children.Add(caption);entry.Children.Add(search);
   DockPanel.SetDock(entry,Dock.Top);panel.Children.Add(entry);
   search.TextChanged+=(s,e)=>{if(currentHost==host && finder!=null)finder.Search(search.Text);};
   search.PreviewKeyDown+=(s,e)=>{
    if(finder==null)return;
    if(e.Key==Key.Enter){e.Handled=true;finder.Go();}
    else if(e.Key==Key.Down){e.Handled=true;finder.SelectFirst();}
   };
   var commands = new WrapPanel();
   AddCommand(commands,"Pick","Section here",()=>{if(finder.HasSelection)finder.SectionSelected();else Pick();});
   AddCommand(commands,"PickPoint","Pick in model",Pick);
   AddCommand(commands,"Larger","Larger box",()=>Command("--larger"));
   AddCommand(commands,"Smaller","Smaller box",()=>Command("--smaller"));
   AddCommand(commands,"Clear","Clear box",()=>Command("--clear"));
   DockPanel.SetDock(commands,Dock.Bottom);
   panel.Children.Add(commands);
   panel.Children.Add(host);
   Content = panel;
   Loaded += (s,e)=>Attach();
   Unloaded += (s,e)=>{if (currentHost==host) {host.Child=null;currentHost=null;finder.FocusEditor=null;finder.EditQuery=null;}};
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
   search.Text=finder.Query??"";
   finder.FocusEditor=()=>{Keyboard.Focus(search);search.SelectAll();};
   finder.EditQuery=value=>{search.Text=value;};
   finder.Show();
   Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{if(IsVisible && currentHost==host)search.Focus();}));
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
