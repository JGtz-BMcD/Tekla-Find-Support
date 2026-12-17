using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace SupportDrawings {
 internal sealed partial class FinderForm {
  readonly CheckBox nearby=new CheckBox {Text="Show nearby labels",AutoSize=true};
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
    finder.UpdateLabels();
    if(args[0]!="--pick") {
     string note=args[0]=="--clear"?"Finder section cleared.":"Section clearance: "+finder.Display.Settings.ClearanceInches+" in per side.";
     status.Text=note;Tekla.Structures.Model.Operations.Operation.DisplayPrompt(note);
    }
   } catch(Exception ex){status.Text=ex.Message;Tekla.Structures.Model.Operations.Operation.DisplayPrompt(ex.Message);}
  }
  FinderDisplay.Anchor ChooseLocation(System.Collections.Generic.List<FinderDisplay.Anchor> hits) {
   using(var dialog=Dialog("Choose the support at this point",360)){
    var list=new ListBox{Dock=DockStyle.Fill,HorizontalScrollbar=true,IntegralHeight=false};
    list.Items.AddRange(hits.ToArray());
    var ok=Footer(dialog,"Section support",true);
    ok.Enabled=false;
    list.SelectedIndexChanged+=(s,e)=>ok.Enabled=list.SelectedIndex>=0;
    list.DoubleClick+=(s,e)=>{if(ok.Enabled)ok.PerformClick();};
    dialog.Controls.Add(list);list.BringToFront();
    return dialog.ShowDialog(this)==DialogResult.OK?list.SelectedItem as FinderDisplay.Anchor:null;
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
   var body=new Panel{Dock=DockStyle.Fill,AutoScroll=true};
   var grid=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=2,RowCount=0};
   grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   body.Controls.Add(grid);form.Controls.Add(body);return grid;
  }
  static void Field(TableLayoutPanel grid,string caption,Control input) {
   int row=grid.RowCount++;grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
   input.Margin=new Padding(4,5,4,5);
   var label=input as Label;
   if(label!=null) {
    Action wrap=()=>label.MaximumSize=new Size(Math.Max(100,grid.ClientSize.Width-grid.GetColumnWidths()[0]-16),0);
    grid.SizeChanged+=(s,e)=>wrap();
    wrap();
   }
   if(caption.Length>0)grid.Controls.Add(new Label{Text=caption,AutoSize=true,Margin=new Padding(4,8,12,4)},0,row);
   grid.Controls.Add(input,1,row);
  }
  Form Dialog(string title,int height) {
   var work=Screen.FromControl(this).WorkingArea;
   float scale;
   using(var graphics=CreateGraphics())scale=graphics.DpiX/96f;
   var form=new Form{Text=title,StartPosition=FormStartPosition.CenterParent,Font=Font,
    AutoScaleMode=AutoScaleMode.None,MinimizeBox=false,MaximizeBox=false,Padding=new Padding((int)(12*scale))};
   form.ClientSize=new Size((int)(680*scale),(int)(height*scale));
   form.Size=new Size(Math.Min(form.Width,work.Width),Math.Min(form.Height,work.Height));
   form.MinimumSize=new Size(Math.Min(form.Width,(int)(420*scale)),Math.Min(form.Height,(int)(220*scale)));
   return form;
  }
  static Button Footer(Form f,string title,bool cancel) {
   var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,FlowDirection=FlowDirection.RightToLeft,WrapContents=true};
   var ok=new Button{Text=title,AutoSize=true,Padding=new Padding(8,3,8,3),DialogResult=DialogResult.OK};
   bar.Controls.Add(ok);f.AcceptButton=ok;
   if(cancel){
    var back=new Button{Text="Cancel",AutoSize=true,Padding=ok.Padding,DialogResult=DialogResult.Cancel};
    bar.Controls.Add(back);f.CancelButton=back;
   }else f.CancelButton=ok;
   f.Controls.Add(bar);bar.SendToBack();return ok;
  }

  void EditSources() {
   if(finder.Team==null)throw new InvalidOperationException("Open a Tekla model and refresh first.");
   using(var f=Dialog("Project data sources",330)){
    var grid=Fields(f);
    var book=new TextBox{Dock=DockStyle.Fill,Text=finder.WorkbookLink};
    var index=new TextBox{Dock=DockStyle.Fill,Text=finder.LocationLink};
    Field(grid,"Engineering workbook",book);Field(grid,"",new Label{AutoSize=true,Text="SharePoint link to the .xlsx workbook"});
    Field(grid,"Support locations",index);
    var browse=new Button{AutoSize=true,Text="Browse for index…"};Field(grid,"",browse);
    Field(grid,"",new Label{AutoSize=true,Text="SharePoint .json link or local index. Blank uses the bundled index."});
    browse.Click+=(s,e)=>{using(var pick=new OpenFileDialog{Filter="Support index (*.json)|*.json",InitialDirectory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PipeSupportSteel","Indexes")})if(pick.ShowDialog(f)==DialogResult.OK)index.Text=pick.FileName;};
    Footer(f,"Connect and refresh",true);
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
   using(var f=Dialog("Support view settings",320)){
    var grid=Fields(f);
    var range=Number(v.RangeFeet,1,1000);Field(grid,"Nearby label range (ft)",range);
    var limit=Number(v.Limit,1,500);Field(grid,"Maximum labels in view",limit);
    var gap=Number(v.ClearanceInches,1,240);Field(grid,"Section clearance per side (in)",gap);
    var group=new CheckBox{AutoSize=true,Text="One label per support location",Checked=v.Group};Field(grid,"",group);
    var colors=new CheckBox{AutoSize=true,Text="Use workbook design-status colors",Checked=v.StatusColors};Field(grid,"",colors);
    Footer(f,"Apply",true);
    if(f.ShowDialog(this)!=DialogResult.OK)return;
    if(finder.Display.HasBox)finder.Display.Resize((int)gap.Value-v.ClearanceInches);
    else v.ClearanceInches=(int)gap.Value;
    v.RangeFeet=(int)range.Value;v.Limit=(int)limit.Value;v.Group=group.Checked;v.StatusColors=colors.Checked;
    finder.Display.Save();finder.Display.ClearNearby();finder.UpdateLabels();overlayTimer.Start();

   }
  }
  static NumericUpDown Number(int value,int min,int max){return new NumericUpDown{Minimum=min,Maximum=max,Value=Math.Max(min,Math.Min(max,value)),Width=95};}
 }
}
