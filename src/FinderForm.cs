using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SupportDrawings {
 internal sealed partial class FinderForm : Form {
  readonly SupportFinder finder = new SupportFinder();
  readonly TextBox search = new TextBox { Dock = DockStyle.Fill };
  readonly ListBox results = new ListBox { Dock = DockStyle.Fill };
  readonly CheckBox welds = new CheckBox { Text = "Include connected welds in selection", AutoSize = true };
  readonly Label status = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
  readonly Label model = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
  readonly Label indexInfo = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
  readonly ComboBox source = new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=145};
  bool IsMechanical {get {return source.SelectedIndex!=0;}}
  bool IsWorkbook {get {return source.SelectedIndex==2;}}
  bool syncingSection;
  internal void FocusSearch(){search.Focus();search.SelectAll();}

  public FinderForm() {
   Text = "Find support | Tekla 2024";
   Font = new Font("Segoe UI",10);
   ClientSize = new Size(620,540);
   MinimumSize = Size.Empty;
   StartPosition = FormStartPosition.CenterScreen;
   var layout = new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(12), ColumnCount=2, RowCount=8 };
   layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
   layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
   layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
   layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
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
   source.Items.AddRange(new string[]{"Modeled steel","Mechanical supports","Engineering workbook"}); source.SelectedIndex=0;
   tools.Controls.Add(source);tools.Controls.Add(excel);tools.Controls.Add(link);
   var display=new Button {Text="View settings…",AutoSize=true};tools.Controls.Add(display);
   display.Click+=(s,e)=>Run(EditDisplay);
   var about=new Button {Text="About",AutoSize=true};tools.Controls.Add(about);aboutButton=about;
   about.Click+=(s,e)=>ShowAbout();
   tools.SetFlowBreak(about,true);
   tools.Controls.Add(nearby);tools.Controls.Add(section);
   var clear=new Button {Text="Clear box",AutoSize=true};tools.Controls.Add(clear);
   clear.Click+=(s,e)=>Run(()=>{section.Checked=false;finder.Display.ClearBox();});
   nearby.CheckedChanged+=(s,e)=>Run(()=>{if(finder.Display.Settings==null)return;finder.Display.Settings.Nearby=nearby.Checked;finder.Display.Save();finder.Display.ClearNearby();finder.UpdateLabels();});
   section.CheckedChanged+=(s,e)=>Run(()=>{finder.AutoSection=section.Checked;if(syncingSection)return;if(!section.Checked)finder.Display.ClearBox();else if(results.SelectedItem!=null)Navigate();});
   layout.Controls.Add(tools,0,1);layout.SetColumnSpan(tools,2);
   layout.Controls.Add(indexInfo,0,2);layout.SetColumnSpan(indexInfo,2);
   layout.Controls.Add(new Label { Text="Support number or tag", AutoSize=true },0,3);
   layout.Controls.Add(search,0,4); layout.Controls.Add(refresh,1,4);
   layout.Controls.Add(results,0,5); layout.SetColumnSpan(results,2);
   var actions=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,WrapContents=true};
   actions.Controls.Add(go);actions.Controls.Add(welds);
   layout.Controls.Add(actions,0,6);layout.SetColumnSpan(actions,2);
   layout.Controls.Add(status,0,7); layout.SetColumnSpan(status,2);
   source.SelectedIndexChanged+=(s,e)=>Run(()=>{finder.Display.ClearBox();finder.ClearLabels();Filter();});
   link.Click+=(s,e)=>Run(EditSources);
   excel.Click+=(s,e)=>Run(FromExcel);
   search.TextChanged += (s,e) => Filter();
   refresh.Click += (s,e) => Run(()=>{if(syncing)return;RefreshTags(false);Sync(true,null,null);});
   go.Click += (s,e) => Run(Navigate);
   results.MouseDoubleClick += (s,e) => { if (results.IndexFromPoint(e.Location)>=0) Run(Navigate); };
   var menu=new ContextMenuStrip();
   menu.Items.Add("Section this support",null,(s,e)=>Run(()=>{if(section.Checked)Navigate();else section.Checked=true;}));
   results.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Right)results.SelectedIndex=results.IndexFromPoint(e.Location);};
   menu.Opening+=(s,e)=>e.Cancel=results.SelectedIndex<0;
   results.ContextMenuStrip=menu;
   results.SelectedIndexChanged+=(s,e)=>DescribeWorkbookRow();
   search.KeyDown += (s,e) => {
    if (e.KeyCode == Keys.Down && results.Items.Count > 0) {
     results.Focus(); results.SelectedIndex = 0; e.SuppressKeyPress = true;
    }
   };
   AcceptButton = go;
   Shown += (s,e) => { Run(()=>{RefreshTags(true);Sync(false,null,null);}); search.Focus(); };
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
   source.SelectedIndex=1; search.Text=value; Filter();
   if(results.Items.Count==1) {
    string tag=(string)results.Items[0];
    bool exact=String.Equals(value,tag,StringComparison.OrdinalIgnoreCase)
     || System.Text.RegularExpressions.Regex.IsMatch(value,@"^(TS-)?[0-9]+$",System.Text.RegularExpressions.RegexOptions.IgnoreCase)
     || finder.Mechanical.Locations[tag].Any(i=>String.Equals(value,i.Label,StringComparison.OrdinalIgnoreCase));
    if(exact) Navigate();
    else status.Text="Partial tag. Check the full tag and press Enter to go.";
   }
  }
  void RefreshTags(bool allowCache) {
   results.Items.Clear();
   model.Text = "";
   finder.Open(allowCache);
   nearby.Checked=finder.Display.Settings.Nearby;overlayTimer.Start();
   model.Text = finder.ModelName;
   if(allowCache && finder.Mechanical!=null) source.SelectedIndex=1;
   Filter();
  }
  void Filter() {
   welds.Enabled=!IsMechanical;
   indexInfo.Text=IsWorkbook?(finder.Workbook==null?"Use Data sources to connect the engineering workbook.":finder.Workbook.Tags.Count+" workbook tags · Last synced "+finder.Workbook.CheckedUtc.ToLocalTime().ToString("g")):
    IsMechanical?finder.MechanicalStatus:finder.SteelStatus+" · Refresh after adding or retagging steel.";
   var tags=IsWorkbook?(finder.Workbook==null?Enumerable.Empty<string>():finder.Workbook.Tags.Keys.OrderBy(t=>t,StringComparer.OrdinalIgnoreCase)):
    IsMechanical?(finder.Mechanical==null?Enumerable.Empty<string>():finder.Mechanical.Locations.Keys.OrderBy(t=>t,StringComparer.OrdinalIgnoreCase)):finder.Tags;
   string before=results.SelectedItem as string;
   results.BeginUpdate();
   try {
    results.Items.Clear();
    results.Items.AddRange(tags.Where(tag => SupportFinder.Matches(tag,search.Text) || (IsMechanical &&
     finder.Mechanical!=null && finder.Mechanical.Locations.ContainsKey(tag) && finder.Mechanical.Locations[tag].Any(i=>String.Equals(i.Label,search.Text.Trim(),StringComparison.OrdinalIgnoreCase)))).ToArray());
    if (results.Items.Count == 1) results.SelectedIndex=0;
    else if(before!=null && results.Items.Contains(before) && !search.Focused)results.SelectedItem=before;
   } finally { results.EndUpdate(); }
   status.Text = results.Items.Count == 0 ? (IsMechanical?"No matching mechanical location in this index.":"No matching tagged steel. Refresh after modeling or retagging.") :
    results.Items.Count == 1 ? "Press Enter to frame this support." : "Choose a full tag, then press Enter.";
   DescribeWorkbookRow();
  }
  void DescribeWorkbookRow() {
   var tag=results.SelectedItem as string;
   if(!IsWorkbook || tag==null || finder.Workbook==null)return;
   PipeSupportSteel.DesignState state;
   if(!finder.Workbook.Tags.TryGetValue(tag,out state))return;
   var rules=finder.Team.TrackerLayout.EffectiveRules(finder.Team);
   string name=(int)state>0 && (int)state<=rules.Count?rules[(int)state-1].Name:"No matching design status";
   status.Text=tag+" · "+name+(finder.Mechanical!=null && finder.Mechanical.Locations.ContainsKey(tag)?" · Press Enter to frame.":" · Location unavailable.");
  }
  void Navigate() {
   var tag = results.SelectedItem as string;
   if (tag == null) { status.Text="Choose a support from the list."; return; }
   if(IsMechanical) {
    if(finder.Mechanical==null || !finder.Mechanical.Locations.ContainsKey(tag)){status.Text=tag+" · No mechanical location in the current index.";return;}
    finder.ShowMechanical(tag);
    status.Text=tag+" · Mechanical location labeled in the active view.";search.Focus();search.SelectAll();return;
   }
   var target = finder.ReadTarget(tag);
   if(finder.AutoSection)finder.SetSection(tag,false);else finder.Display.ClearBox();
   target.Show(welds.Checked);
   status.Text = String.Format("{0}  |  {1} tagged parts  |  {2} connected welds",tag,target.Parts.Count,target.Welds.Count);
   search.Focus(); search.SelectAll();
  }
 }
}
