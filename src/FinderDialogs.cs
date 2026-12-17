using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace SupportDrawings {
 internal sealed partial class FinderForm {
  readonly CheckBox nearby=new CheckBox {Text="Show nearby labels",AutoSize=true};
  readonly CheckBox section=new CheckBox {Text="Section selected support",AutoSize=true};
  readonly System.Windows.Forms.Timer overlayTimer=new System.Windows.Forms.Timer {Interval=1100};
  CancellationTokenSource syncCancel=new CancellationTokenSource();
  Action queuedSync;
  bool syncing;
  internal void RibbonCommand(string[] args) {
   try {
    finder.CheckModel();
    switch(args[0]) {
     case "--pick":
      finder.SectionAt(args,ChooseLocation);break;
     case "--larger":finder.Display.Resize(6);break;
     case "--smaller":finder.Display.Resize(-6);break;
     case "--clear":finder.Display.ClearBox();break;
     default:return;
    }
    syncingSection=true;
    try {section.Checked=finder.Display.HasBox;}finally{syncingSection=false;}
    finder.UpdateLabels();
    if(args[0]!="--pick") {
     string note=args[0]=="--clear"?"Finder section cleared.":"Section clearance: "+finder.Display.Settings.ClearanceInches+" in per side.";
     status.Text=note;Tekla.Structures.Model.Operations.Operation.DisplayPrompt(note);
    }
   } catch(Exception ex){status.Text=ex.Message;Tekla.Structures.Model.Operations.Operation.DisplayPrompt(ex.Message);}
  }
  FinderDisplay.Anchor ChooseLocation(System.Collections.Generic.List<FinderDisplay.Anchor> hits) {
   using(var dialog=Dialog("Choose the support at this point",220)){
    var list=new ListBox{Dock=DockStyle.Fill};list.Items.AddRange(hits.ToArray());
    var ok=new Button{Dock=DockStyle.Bottom,Text="Section support",DialogResult=DialogResult.OK,Enabled=false};
    list.SelectedIndexChanged+=(s,e)=>ok.Enabled=list.SelectedIndex>=0;
    dialog.Controls.Add(list);dialog.Controls.Add(ok);dialog.AcceptButton=ok;dialog.TopMost=true;
    dialog.StartPosition=FormStartPosition.CenterScreen;
    return dialog.ShowDialog()==DialogResult.OK?list.SelectedItem as FinderDisplay.Anchor:null;
   }
  }
  async void Sync(bool interactive,string workbook,string index) {
   if(syncing || finder.Team==null)return;
   syncing=true;
   try {
    string link=index??finder.LocationLink;
    string note="";
    if(!String.IsNullOrWhiteSpace(link) && (index!=null || SupportFinder.IsOnline(link))) {
     try {
      status.Text="Loading support locations…";
      if(SupportFinder.IsOnline(link))await finder.SyncLocations(link,interactive,syncCancel.Token);else finder.LinkMechanical(link);
     } catch(Exception e){if(syncCancel.IsCancellationRequested)return;note="Location index: "+e.Message;}
    }
    string book=workbook??finder.WorkbookLink;
    if(!String.IsNullOrWhiteSpace(book)) {
     try {status.Text="Checking SharePoint workbook…";await finder.SyncWorkbook(book,interactive,syncCancel.Token);}
     catch(Exception e){if(syncCancel.IsCancellationRequested)return;note+=(note==""?"":"  ")+"Workbook: "+e.Message;}
    }
    if(IsDisposed)return;
    finder.Display.ClearNearby();finder.UpdateLabels();Filter();
    if(note!="") status.Text=note+"  Open Data sources to reconnect.";
   }catch(Exception e){if(!IsDisposed)status.Text=e.Message;}finally{
    syncing=false;
    var queued=queuedSync;queuedSync=null;
    if(queued!=null && !IsDisposed && !Disposing) {
     syncCancel.Dispose();syncCancel=new CancellationTokenSource();BeginInvoke(queued);
    }
   }
  }
  static TableLayoutPanel Fields(Form form) {
   var grid=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),ColumnCount=2,AutoScroll=true};
   grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   form.Controls.Add(grid);return grid;
  }
  static void Field(TableLayoutPanel grid,string caption,Control input) {
   int row=grid.RowCount++;grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
   grid.Controls.Add(new Label{Text=caption,AutoSize=true,Margin=new Padding(3,8,10,6)},0,row);
   grid.Controls.Add(input,1,row);
  }
  static Form Dialog(string title,int height) {return new Form{Text=title,ClientSize=new Size(570,height),StartPosition=FormStartPosition.CenterParent,Font=new Font("Segoe UI",10),MinimizeBox=false,MaximizeBox=false};}
  static Button Accept(Form f,TableLayoutPanel grid,string title) {
   var ok=new Button {Text=title,AutoSize=true,DialogResult=DialogResult.OK};Field(grid,"",ok);f.AcceptButton=ok;return ok;
  }
  void EditSources() {
   if(finder.Team==null)throw new InvalidOperationException("Open a Tekla model and refresh first.");
   using(var f=Dialog("Project data sources",255)){
    var grid=Fields(f);
    var book=new TextBox{Dock=DockStyle.Fill,Text=finder.WorkbookLink};
    var index=new TextBox{Dock=DockStyle.Fill,Text=finder.LocationLink};
    Field(grid,"Engineering workbook",book);Field(grid,"",new Label{AutoSize=true,Text="SharePoint link to the .xlsx workbook"});
    Field(grid,"Support locations",index);
    var browse=new Button{AutoSize=true,Text="Browse for index…"};Field(grid,"",browse);
    Field(grid,"",new Label{AutoSize=true,Text="SharePoint .json link or local index. Blank uses the bundled index."});
    browse.Click+=(s,e)=>{using(var pick=new OpenFileDialog{Filter="Support index (*.json)|*.json",InitialDirectory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PipeSupportSteel","Indexes")})if(pick.ShowDialog(f)==DialogResult.OK)index.Text=pick.FileName;};
    Accept(f,grid,"Connect and refresh");
    if(f.ShowDialog(this)!=DialogResult.OK)return;
    if(String.IsNullOrWhiteSpace(book.Text))throw new InvalidOperationException("Enter the workbook link.");
    string loc=index.Text.Trim();
    string workbook=book.Text.Trim();
    Action connect=()=>Run(()=>{
     if(loc.Length==0 && finder.LocationLink.Length>0)finder.UseBundled();
     Sync(true,workbook,loc.Length==0?null:loc);
    });
    if(syncing){queuedSync=connect;syncCancel.Cancel();}else connect();
   }
  }
  void EditDisplay() {
   var v=finder.Display.Settings;if(v==null)return;
   using(var f=Dialog("Support view settings",250)){
    var grid=Fields(f);
    var range=Number(v.RangeFeet,1,1000);Field(grid,"Nearby label range (ft)",range);
    var limit=Number(v.Limit,1,500);Field(grid,"Maximum labels in view",limit);
    var gap=Number(v.ClearanceInches,1,240);Field(grid,"Section clearance per side (in)",gap);
    var group=new CheckBox{AutoSize=true,Text="One label per support location",Checked=v.Group};Field(grid,"",group);
    var colors=new CheckBox{AutoSize=true,Text="Use workbook design-status colors",Checked=v.StatusColors};Field(grid,"",colors);
    Accept(f,grid,"Apply");
    if(f.ShowDialog(this)!=DialogResult.OK)return;
    v.RangeFeet=(int)range.Value;v.Limit=(int)limit.Value;v.ClearanceInches=(int)gap.Value;v.Group=group.Checked;v.StatusColors=colors.Checked;
    finder.Display.Save();finder.Display.ClearNearby();finder.UpdateLabels();overlayTimer.Start();
    if(section.Checked && results.SelectedItem!=null)Navigate();
   }
  }
  static NumericUpDown Number(int value,int min,int max){return new NumericUpDown{Minimum=min,Maximum=max,Value=Math.Max(min,Math.Min(max,value)),Width=95};}
 }
}
