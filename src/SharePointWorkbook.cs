using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace PipeSupportSteel
{
    internal static class SharePointWorkbook
    {
        internal static Uri DownloadLink(Uri source)
        {
            if (!source.IsAbsoluteUri || source.Scheme != Uri.UriSchemeHttps || !source.IsDefaultPort ||
                source.UserInfo.Length != 0 || !new[] { ".sharepoint.com", ".sharepoint.us", ".sharepoint.cn", ".sharepoint.de", ".sharepoint-mil.us" }
                    .Any(suffix => source.Host.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Enter an HTTPS SharePoint Online workbook link or choose a synced .xlsx file.");
            // Preserve sharing/grant parameters and their original URL encoding.
            var query = source.Query.TrimStart('?').Split('&').Where(p => {
                var name = Uri.UnescapeDataString(p.Split('=')[0]);
                return p.Length != 0 && !name.Equals("web",StringComparison.OrdinalIgnoreCase) && !name.Equals("download",StringComparison.OrdinalIgnoreCase);
            });
            return new UriBuilder(source) { Fragment="", Query=string.Join("&",query.Concat(new[]{"download=1"})) }.Uri;
        }

        internal static T Read<T>(Uri source, bool interactive, Func<string,T> readFile, System.Threading.CancellationToken cancel, string helperPath = null, bool index = false)
        {
            cancel.ThrowIfCancellationRequested();
            var link = DownloadLink(source);
            var component = new DirectoryInfo(Path.GetDirectoryName(typeof(SharePointWorkbook).Assembly.Location));
            string helper = helperPath ?? Path.Combine(component.Parent.Parent.FullName,"SharePoint",component.Name,"WorkbookReader.exe");
            if (!File.Exists(helper)) throw new FileNotFoundException("Install the complete Pipe Support Steel bundle to enable SharePoint downloads.");
            string directory = Path.Combine(Path.GetTempPath(),"PipeSupportSteel-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string output = Path.Combine(directory,index?"locations.json":"tracker.xlsx");
            try
            {
                var start = new ProcessStartInfo(helper,(interactive?"manual":"scheduled")+(index?" index":"")) {
                    UseShellExecute=false, CreateNoWindow=true, RedirectStandardInput=true, RedirectStandardOutput=true
                };
                using (var process = Process.Start(start))
                using (cancel.Register(delegate { try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) {} catch (System.ComponentModel.Win32Exception) {} }))
                {
                    process.StandardInput.WriteLine(link.AbsoluteUri);
                    process.StandardInput.WriteLine(output);
                    process.StandardInput.Close();
                    if (!process.WaitForExit(interactive?330000:95000))
                    {
                        process.Kill(); process.WaitForExit();
                        throw new TimeoutException("SharePoint did not finish the workbook check.");
                    }
                    cancel.ThrowIfCancellationRequested();
                    if (process.ExitCode!=0)
                    {
                        string message=process.StandardOutput.ReadToEnd().Trim();
                        throw new IOException(message.Length==0?"SharePoint could not download the tracker. Use Check design now to reconnect.":message);
                    }
                }
                return readFile(output);
            }
            finally
            {
                // Each check owns this new directory, including any partial browser download.
                try { Directory.Delete(directory,true); } catch (IOException) {} catch (UnauthorizedAccessException) {}
            }
        }
    }
}
