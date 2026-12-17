using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SupportDrawings {
 internal sealed partial class FinderForm : Form {
  readonly SupportFinder finder = new SupportFinder();
  internal string Query {get;private set;}
  internal Action<string> EditQuery;
  internal Action FocusEditor;
  internal void Search(string value) {Query=value;Filter();}
  internal void Go() {Run(()=>Navigate(false));}
  internal void SelectFirst() {
   if(results.Items.Count==0)return;
   results.SelectedIndex=0;results.Focus();
  }
  internal bool HasSelection {get{return results.SelectedItem!=null;}}
  internal void SectionSelected() {Run(()=>Navigate(true));}
  readonly ListBox results = new ListBox { Dock = DockStyle.Fill };
  readonly CheckBox welds = new CheckBox { Text = "Include connected welds in selection", AutoSize = true };
  readonly Label status = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
  readonly Label model = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
  readonly Label indexInfo = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
  readonly ComboBox source = new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=180};
  enum Scope {All, Steel, Mechanical, Workbook}
  Scope SelectedScope {get{return (Scope)source.SelectedIndex;}}
  bool HasLocation(string tag) {return finder.Mechanical!=null && finder.Mechanical.Locations.ContainsKey(tag);}
  bool UseSteel(string tag) {
   return SelectedScope!=Scope.Mechanical && finder.HasSteel(tag) && (SelectedScope!=Scope.Workbook || !HasLocation(tag));
  }
  public FinderForm() {
   Text = "Find support | Tekla 2024";
   Font = new Font("Segoe UI",10);
   ClientSize = new Size(620,540);
   MinimumSize = Size.Empty;
   StartPosition = FormStartPosition.CenterScreen;
   var layout = new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(12), ColumnCount=2, RowCount=6 };
   layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
   layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,58));
   layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,56));
   var refresh = new Button { Text="Refresh", AutoSize=true };
   var go = new Button { Text="Go to support", AutoSize=true };
   Controls.Add(layout);
   layout.Controls.Add(model,0,0); layout.SetColumnSpan(model,2);
   var tools=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,WrapContents=true};
   var excel=new Button {Text="Go from Excel cell",AutoSize=true};
   var link=new Button {Text="Data sources…",AutoSize=true};
   source.Items.AddRange(new string[]{"All supports","Steel in Tekla","Mechanical locations","Workbook tags"}); source.SelectedIndex=0;
   tools.Controls.Add(source);tools.Controls.Add(refresh);tools.Controls.Add(excel);tools.Controls.Add(link);
   var display=new Button {Text="View settings…",AutoSize=true};tools.Controls.Add(display);
   display.Click+=(s,e)=>Run(EditDisplay);
   var about=new Button {Text="About",AutoSize=true};tools.Controls.Add(about);aboutButton=about;
   about.Click+=(s,e)=>ShowAbout();
   tools.SetFlowBreak(about,true);
   tools.Controls.Add(nearby);
   nearby.CheckedChanged+=(s,e)=>Run(()=>{if(finder.Display.Settings==null)return;finder.Display.Settings.Nearby=nearby.Checked;finder.Display.Save();finder.Display.ClearNearby();finder.UpdateLabels();});
   layout.Controls.Add(tools,0,1);layout.SetColumnSpan(tools,2);
   layout.Controls.Add(indexInfo,0,2);layout.SetColumnSpan(indexInfo,2);
   layout.Controls.Add(results,0,3); layout.SetColumnSpan(results,2);
   var actions=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,WrapContents=true};
   actions.Controls.Add(go);actions.Controls.Add(welds);
   layout.Controls.Add(actions,0,4);layout.SetColumnSpan(actions,2);
   layout.Controls.Add(status,0,5); layout.SetColumnSpan(status,2);
   source.SelectedIndexChanged+=(s,e)=>Run(()=>{finder.Display.ClearBox();finder.ClearLabels();Filter();});
   link.Click+=(s,e)=>Run(EditSources);
   excel.Click+=(s,e)=>Run(FromExcel);

   refresh.Click += (s,e) => Run(()=>{if(syncing)return;RefreshTags(false);Sync(true,null,null);});
   go.Click += (s,e) => Go();
   results.MouseDoubleClick += (s,e) => { if (results.IndexFromPoint(e.Location)>=0) Go(); };
   var menu=new ContextMenuStrip();
   menu.Items.Add("Section this support",null,(s,e)=>SectionSelected());
   results.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Right)results.SelectedIndex=results.IndexFromPoint(e.Location);};
   menu.Opening+=(s,e)=>e.Cancel=results.SelectedIndex<0;
   results.ContextMenuStrip=menu;
   results.SelectedIndexChanged+=(s,e)=>DescribeSelection();
   results.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){Go();e.SuppressKeyPress=true;}};
   AcceptButton = go;
   Shown += (s,e) => Run(()=>{RefreshTags(true);Sync(false,null,null);});
   overlayTimer.Tick+=(s,e)=>{if(nearby.Checked)try{finder.UpdateLabels();}catch(Exception ex){overlayTimer.Stop();status.Text=ex.Message;}};
   overlayTimer.Start();
   var versionTimer=new Timer {Interval=60*60*1000};
   Shown+=(s,e)=>{CheckVersion(false);versionTimer.Start();};
   versionTimer.Tick+=(s,e)=>CheckVersion(false);
   Disposed+=(s,e)=>versionTimer.Dispose();
   FormClosed+=(s,e)=>{syncCancel.Cancel();overlayTimer.Dispose();try{finder.Display.Clear();}catch{/* Model may have closed already. */}};
  }

  void Run(Action action) {
   try { UseWaitCursor=true; action(); }
   catch (Exception ex) { status.Text=ex.Message; }
   finally { UseWaitCursor=false; }
  }
  void FromExcel() {
   object app=null,cell=null;
   string value;
   try {
    app=Marshal.GetActiveObject("Excel.Application");
    cell=((dynamic)app).ActiveCell;
    if(cell==null) throw new InvalidOperationException("Select a support tag or number cell in desktop Excel.");
    value=Convert.ToString(((dynamic)cell).Text).Trim();
   } catch(COMException) {throw new InvalidOperationException("Select a support cell in desktop Excel, or paste its tag into the search box.");}
   finally {if(cell!=null) Marshal.ReleaseComObject(cell); if(app!=null) Marshal.ReleaseComObject(app);}
   if(value.Length==0) throw new InvalidOperationException("The selected Excel cell is empty.");
   source.SelectedIndex=(int)Scope.Mechanical;
   EditQuery(value);
   if(results.Items.Count==0)source.SelectedIndex=(int)Scope.All;
   if(results.Items.Count==1) {
    string tag=(string)results.Items[0];
    bool exact=String.Equals(value,tag,StringComparison.OrdinalIgnoreCase)
     || System.Text.RegularExpressions.Regex.IsMatch(value,@"^(TS-)?[0-9]+$",System.Text.RegularExpressions.RegexOptions.IgnoreCase)
     || HasLocation(tag) && finder.Mechanical.Locations[tag].Any(i=>String.Equals(value,i.Label,StringComparison.OrdinalIgnoreCase));
    if(exact) Go();
    else status.Text="Partial tag. Check the full tag and press Enter to go.";
   }
  }
  void RefreshTags(bool allowCache) {
   results.Items.Clear();
   model.Text = "";
   finder.Open(allowCache);
   nearby.Checked=finder.Display.Settings.Nearby;overlayTimer.Start();
   model.Text = finder.ModelName;

   Filter();
  }
  void Filter() {
   var scope=SelectedScope;
   var mechanical=finder.Mechanical==null?Enumerable.Empty<string>():finder.Mechanical.Locations.Keys;
   var workbook=finder.Workbook==null?Enumerable.Empty<string>():finder.Workbook.Tags.Keys;
   var tags=finder.Tags;
   switch(scope) {
    case Scope.All:
     tags=tags.Concat(mechanical).Concat(workbook).Distinct(StringComparer.OrdinalIgnoreCase);
     indexInfo.Text="All project tags. Opens Tekla steel when modeled, otherwise the mechanical location.";break;
    case Scope.Steel:
     indexInfo.Text="Tagged parts and connected welds in Tekla. "+finder.SteelStatus;break;
    case Scope.Mechanical:
     tags=mechanical;indexInfo.Text="Reference locations for placing steel. "+finder.MechanicalStatus;break;
    case Scope.Workbook:
     tags=workbook;indexInfo.Text=finder.Workbook==null?"Connect the engineering workbook in Data sources.":"Design tags and status from Excel. Last synced "+finder.Workbook.CheckedUtc.ToLocalTime().ToString("g");break;
   }
   string query=(Query??"").Trim();
   string before=results.SelectedItem as string;
   var matches=tags.Where(tag=>SupportFinder.Matches(tag,query) || (query.Length>0 && scope!=Scope.Steel &&
    HasLocation(tag) && finder.Mechanical.Locations[tag].Any(i=>string.Equals(i.Label,query,StringComparison.OrdinalIgnoreCase))))
    .OrderBy(tag=>tag,StringComparer.OrdinalIgnoreCase).ToArray();
   results.BeginUpdate();
   try {
    results.Items.Clear();results.Items.AddRange(matches);
    if(matches.Length==1)results.SelectedIndex=0;
    else if(before!=null && results.Items.Contains(before))results.SelectedItem=before;
   } finally {results.EndUpdate();}
   DescribeSelection();
  }
  void DescribeSelection() {
   var tag=results.SelectedItem as string;
   welds.Enabled=tag!=null && UseSteel(tag);
   if(tag==null) {
    status.Text=results.Items.Count==0?"No matching support in this filter.":"Select a support or type a tag above.";
    return;
   }
   var origins=new System.Collections.Generic.List<string>();
   if(finder.HasSteel(tag))origins.Add("Tekla steel");
   if(HasLocation(tag))origins.Add("mechanical location");
   PipeSupportSteel.DesignState state;
   if(finder.Workbook!=null && finder.Workbook.Tags.TryGetValue(tag,out state)) {
    var rules=finder.Team.TrackerLayout.EffectiveRules(finder.Team);
    origins.Add((int)state>0 && (int)state<=rules.Count?"workbook · "+rules[(int)state-1].Name:"workbook");
   }
   status.Text=tag+" · "+string.Join(" · ",origins);
   if(!HasLocation(tag) && !finder.HasSteel(tag))status.Text+=" · No model location yet.";
  }
  void Navigate(bool section) {
   var tag=results.SelectedItem as string;
   if(tag==null){status.Text="Choose a support from the list.";return;}
   if(UseSteel(tag)) {
    var target=finder.ReadTarget(tag);
    if(section)finder.SectionSteel(target);else finder.Display.ClearBox();
    target.Show(welds.Checked);
    status.Text=string.Format("{0} · {1} tagged parts · {2} connected welds",tag,target.Parts.Count,target.Welds.Count);
   } else {
    if(!HasLocation(tag)){status.Text=tag+" · No model location yet.";return;}
    finder.ShowMechanical(tag,section);
    status.Text=tag+" · Mechanical location";
   }
   if(section)status.Text+=" · Section created.";
   else if(FocusEditor!=null)FocusEditor();
  }
 }
}