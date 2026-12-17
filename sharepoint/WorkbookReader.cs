using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// Separate process so its SDK version and browser UI do not affect Navisworks.
internal sealed class WorkbookReader : Form
{
    private readonly WebView2 browser = new WebView2 { Dock=DockStyle.Fill };
    private readonly Label address = new Label { Dock=DockStyle.Top,Height=36,Padding=new Padding(8),AutoEllipsis=true };
    private readonly Timer timeout = new Timer();
    private readonly bool manual;
    private readonly Uri link;
    private readonly string output;
    private bool downloading, finished, triedFilePath;
    private int result=1;
    private const long MaxBytes=128L*1024*1024;
    private const string Reconnect="SharePoint needs attention. Click Check design now to sign in or review access.";

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            var uri=new Uri(Console.ReadLine());
            string output=Console.ReadLine();
            string expected=args.Length>1 && args[1]=="index"?".json":".xlsx";
            if(!String.Equals(Path.GetExtension(output),expected,StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Unexpected output file type.");
            Application.EnableVisualStyles();
            using (var form=new WorkbookReader(uri,output,args.Length>0 && args[0]=="manual"))
            {
                Application.Run(form);
                return form.result;
            }
        }
        catch (Exception ex) { Console.WriteLine(ex.GetBaseException().Message); return 1; }
    }

    private WorkbookReader(Uri uri,string path,bool interactive)
    {
        manual=interactive; link=uri; output=path;
        Text="Find Support — SharePoint";
        var work=Screen.FromPoint(Cursor.Position).WorkingArea;
        Size=new Size(Math.Min(960,work.Width),Math.Min(760,work.Height));
        MinimumSize=new Size(Math.Min(480,Width),Math.Min(360,Height));
        StartPosition=FormStartPosition.CenterScreen;
        // Start silently even for manual checks. Reveal the browser only when the
        // site presents an actual page that needs attention.
        Opacity=0; ShowInTaskbar=false;
        var retry = new Button { Text="Retry download", Dock=DockStyle.Bottom, AutoSize=true, Padding=new Padding(6) };
        retry.Click+=delegate { if (!downloading && browser.CoreWebView2!=null) browser.CoreWebView2.Navigate(link.AbsoluteUri); };
        Controls.Add(browser); Controls.Add(address); Controls.Add(retry);
        timeout.Interval=manual?300000:80000;
        timeout.Tick+=delegate { Finish(false,manual?"SharePoint did not deliver the workbook before the check timed out.":Reconnect); };
        FormClosing+=delegate { if (!finished) Console.WriteLine("SharePoint check canceled."); };
        Shown+=async delegate {
            try
            {
                timeout.Start();
                var options=new CoreWebView2EnvironmentOptions { AllowSingleSignOnUsingOSPrimaryAccount=true };
                var profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PipeSupportSteel","SharePointBrowser");
                var env=await CoreWebView2Environment.CreateAsync(null,profile,options);
                if (IsDisposed || finished) return;
                await browser.EnsureCoreWebView2Async(env);
                if (IsDisposed || finished) return;
                var core=browser.CoreWebView2;
                core.Settings.AreDevToolsEnabled=false;
                core.Settings.AreDefaultContextMenusEnabled=false;
                core.NewWindowRequested+=delegate(object sender,CoreWebView2NewWindowRequestedEventArgs e) { e.Handled=true; };
                core.LaunchingExternalUriScheme+=delegate(object sender,CoreWebView2LaunchingExternalUriSchemeEventArgs e) { e.Cancel=true; };
                core.NavigationStarting+=delegate(object sender,CoreWebView2NavigationStartingEventArgs e) {
                    Uri page;
                    if (!Uri.TryCreate(e.Uri,UriKind.Absolute,out page) || page.Scheme!="https") { e.Cancel=true; return; }
                    address.Text=page.GetLeftPart(UriPartial.Authority);
                };
                core.NavigationCompleted+=delegate(object sender,CoreWebView2NavigationCompletedEventArgs e) {
                    if (finished || downloading || (!e.IsSuccess && e.WebErrorStatus==CoreWebView2WebErrorStatus.ConnectionAborted)) return;
                    if (!e.IsSuccess) { Finish(false,"SharePoint navigation failed ("+e.WebErrorStatus+")."); return; }
                    // Redirects or SSO scripts can complete without user input.
                    var delay=new Timer { Interval=manual?1500:10000 };
                    string page=core.Source;
                    delay.Tick+=delegate {
                        delay.Stop(); delay.Dispose();
                        if (finished || IsDisposed || downloading || core.Source!=page) return;
                        Uri current;
                        if (!triedFilePath && Uri.TryCreate(page,UriKind.Absolute,out current) && current.Host==link.Host)
                        {
                            triedFilePath=true;
                            var direct=FileDownloadEndpoint(link);
                            if (direct!=null) { core.Navigate(direct.AbsoluteUri); return; }
                        }
                        if (manual) { ShowInTaskbar=true; Opacity=1; Activate(); }
                        else Finish(false,Reconnect);
                    };
                    delay.Start();
                };
                core.DownloadStarting+=StartDownload;
                core.Navigate(link.AbsoluteUri);
            }
            catch(Exception ex) { if (!IsDisposed) Finish(false,"Could not start the SharePoint browser. "+ex.GetBaseException().Message); }
        };
    }

    private static Uri FileDownloadEndpoint(Uri source)
    {
        // A path-based sharing link can land in Excel for the web after sign-in.
        // Ask the same site's standard download handler for that exact file.
        var path=source.AbsolutePath;
        if (path.StartsWith("/:x:/r/",StringComparison.OrdinalIgnoreCase) || path.StartsWith("/:u:/r/",StringComparison.OrdinalIgnoreCase)) path=path.Substring(6);
        if ((!path.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".json",StringComparison.OrdinalIgnoreCase)) || path.StartsWith("/:")) return null;
        var parts=path.TrimStart('/').Split('/');
        string site="";
        if (parts.Length>2 && (parts[0].Equals("sites",StringComparison.OrdinalIgnoreCase) || parts[0].Equals("teams",StringComparison.OrdinalIgnoreCase)))
            site="/"+parts[0]+"/"+parts[1];
        return new Uri(source.GetLeftPart(UriPartial.Authority)+site+"/_layouts/15/download.aspx?SourceUrl="+Uri.EscapeDataString(Uri.UnescapeDataString(path)));
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    private void StartDownload(object sender,CoreWebView2DownloadStartingEventArgs e)
    {
        e.Handled=true;
        var operation=e.DownloadOperation;
        Uri file;
        if (finished || downloading || !Uri.TryCreate(operation.Uri,UriKind.Absolute,out file) ||
            file.Scheme!="https" || !file.IsDefaultPort || !string.Equals(file.Host,link.Host,StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetExtension(e.ResultFilePath),Path.GetExtension(output),StringComparison.OrdinalIgnoreCase))
        {
            e.Cancel=true;
            if (!downloading) Finish(false,"SharePoint did not return the expected "+Path.GetExtension(output)+" file from the selected tenant.");
            return;
        }
        downloading=true;
        e.ResultFilePath=output;
        operation.BytesReceivedChanged+=delegate { if (operation.BytesReceived>MaxBytes) operation.Cancel(); };
        operation.StateChanged+=delegate {
            if (finished) return;
            if (operation.State==CoreWebView2DownloadState.Completed) Finish(true,null);
            if (operation.State==CoreWebView2DownloadState.Interrupted)
                Finish(false,"SharePoint download interrupted ("+operation.InterruptReason+").");
        };
        if (operation.TotalBytesToReceive>MaxBytes) operation.Cancel();
    }

    private void Finish(bool success,string error)
    {
        if (finished) return;
        finished=true; timeout.Stop(); result=success?0:1;
        if (!success) Console.WriteLine(error);
        BeginInvoke(new Action(Close));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timeout.Dispose();
        base.Dispose(disposing);
    }
}
