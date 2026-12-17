using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PipeSupportSteel
{
    internal enum DesignState { Unknown, Released, InDesign, Third, Fourth }

    internal sealed class DesignTracker
    {
        private sealed class Condition
        {
            internal int Column, AlsoColumn;
            internal HashSet<string> Values, AlsoValues;
            internal bool Matches(string[] cells){return Values.Contains(cells[Column].Trim()) && (AlsoColumn<0||AlsoValues.Contains(cells[AlsoColumn].Trim()));}
        }
        private readonly Condition[] conditions;
        private readonly string[] names;
        internal DesignTracker() : this(new DesignLayout()) {}
        internal DesignTracker(DesignLayout layout)
        {
            var rules=layout.EffectiveRules();
            var columns=layout.Headers();
            Func<string,int> index=header=>Array.FindIndex(columns,c=>string.Equals(c,(header??"").Trim(),StringComparison.OrdinalIgnoreCase));
            names=rules.Select(r=>r.Name).ToArray();
            conditions=rules.Select(r=>new Condition{Column=index(r.Column),Values=DesignLayout.Values(r.Values),AlsoColumn=index(r.AlsoColumn),AlsoValues=DesignLayout.Values(r.AlsoValues)}).ToArray();
        }
        internal readonly Dictionary<string, DesignState> Tags = new Dictionary<string, DesignState>(StringComparer.OrdinalIgnoreCase);
        internal int InputRows, UnmatchedFormat;

        private DesignState ClassifyRow(string[] cells)
        {
            for(int i=0;i<conditions.Length;i++) if(conditions[i].Matches(cells)) return (DesignState)(i+1);
            return DesignState.Unknown;
        }
        internal void Add(TagMatcher matcher, string[] cells)
        {
            if (string.IsNullOrWhiteSpace(cells[0])) return;
            InputRows++;
            var tag = matcher.Match(cells[0]) ?? matcher.Match(Regex.Replace(cells[0].Trim(), @"\s*-\s*", "-"));
            if (tag == null) { UnmatchedFormat++; return; }
            var state = ClassifyRow(cells);
            DesignState previous;
            Tags[tag.Full] = Tags.TryGetValue(tag.Full, out previous) && previous != state ? DesignState.Unknown : state;
        }

        internal DesignState Find(string tag)
        {
            DesignState state;
            return Tags.TryGetValue(tag, out state) ? state : DesignState.Unknown;
        }

        internal string Summary(IEnumerable<string> modelTags)
        {
            var indexed = new HashSet<string>(modelTags, StringComparer.OrdinalIgnoreCase);
            return InputRows + " tracker rows • " + Tags.Count + " distinct project tags\n" +
                string.Join(" • ",names.Select((name,i)=>Tags.Values.Count(s=>(int)s==i+1)+" "+name))+" • " +
                Tags.Values.Count(s => s == DesignState.Unknown) + " default\n" +
                Tags.Keys.Count(indexed.Contains) + " match the current index (" + indexed.Count + " indexed tags).\n" +
                UnmatchedFormat + " rows outside the project naming rules.";
        }

        internal static DesignTracker Load(string source, ProjectSettings settings, bool interactive = false, System.Threading.CancellationToken cancel = default(System.Threading.CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(source)) throw new InvalidOperationException("Choose the structural tracker in Settings → Status first.");
            var layout = settings.TrackerLayout ?? new DesignLayout();
            layout.Validate();
            Uri uri;
            if (Uri.TryCreate(source, UriKind.Absolute, out uri) && !uri.IsFile)
                return SharePointWorkbook.Read(uri,interactive,path => LoadFile(path,settings,layout),cancel);
            return LoadFile(source,settings,layout);
        }

        private static DesignTracker LoadFile(string source,ProjectSettings settings,DesignLayout layout)
        {
            using (var file = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
                return ReadWorkbook(zip, new TagMatcher(settings), layout);
        }

        private static readonly XNamespace Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static XElement Part(ZipArchive zip, string name)
        {
            var entry = zip.GetEntry(name);
            if (entry == null) throw new InvalidDataException("Workbook part missing: " + name);
            using (var stream = entry.Open())
            using (var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 32000000 }))
                return XElement.Load(reader);
        }

        private static string TextRuns(XElement cell)
        {
            return string.Concat(cell.Descendants(Sheet + "t").Where(t => t.Parent.Name != Sheet + "rPh").Select(t => t.Value));
        }

        private static string Value(XElement cell, string[] strings)
        {
            var type = (string)cell.Attribute("t");
            var value = (string)cell.Element(Sheet + "v") ?? "";
            if (type == "s") return strings[int.Parse(value, System.Globalization.CultureInfo.InvariantCulture)];
            if (type == "inlineStr") return TextRuns(cell);
            return type == "e" ? "" : value;
        }

        // The setup dialog samples only the leading rows, on explicit request.
        internal static Dictionary<string,List<Dictionary<string,string>>> Sample(string source,System.Threading.CancellationToken cancel)
        {
            Func<string,Dictionary<string,List<Dictionary<string,string>>>> read=path=>{
                var sheets=new Dictionary<string,List<Dictionary<string,string>>>(StringComparer.OrdinalIgnoreCase);
                using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
                    var rels=Part(zip,"xl/_rels/workbook.xml.rels").Elements().ToArray();
                    XNamespace rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
                    Func<XElement,string> target=r=>new Uri(new Uri("https://package.local/xl/workbook.xml"),(string)r.Attribute("Target")).AbsolutePath.TrimStart('/');
                    var shared=rels.FirstOrDefault(r=>(string)r.Attribute("Type")==rel.NamespaceName+"/sharedStrings");
                    var strings=shared==null?new string[0]:Part(zip,target(shared)).Elements(Sheet+"si").Select(TextRuns).ToArray();
                    foreach(var s in Part(zip,"xl/workbook.xml").Descendants(Sheet+"sheet")){
                        cancel.ThrowIfCancellationRequested();
                        var link=rels.FirstOrDefault(r=>(string)r.Attribute("Id")==(string)s.Attribute(rel+"id")&&(string)r.Attribute("Type")==rel.NamespaceName+"/worksheet");
                        if(link==null)continue;
                        var rows=new List<Dictionary<string,string>>();sheets.Add((string)s.Attribute("name"),rows);
                        using(var stream=zip.GetEntry(target(link)).Open())
                        using(var xml=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,MaxCharactersInDocument=32000000})){
                            while(rows.Count<80 && xml.ReadToFollowing("row",Sheet.NamespaceName)){
                                cancel.ThrowIfCancellationRequested();
                                using(var subtree=xml.ReadSubtree()){
                                    var row=new Dictionary<string,string>();
                                    foreach(var cell in XElement.Load(subtree).Elements(Sheet+"c").Take(128)){
                                        string value=Value(cell,strings).Trim();
                                        if(value.Length>0 && value.Length<=240)row[new string(((string)cell.Attribute("r")??"").TakeWhile(char.IsLetter).ToArray())]=value;
                                    }
                                    rows.Add(row);
                                }
                            }
                        }
                    }
                }
                return sheets;
            };
            Uri uri;
            return Uri.TryCreate(source,UriKind.Absolute,out uri)&&!uri.IsFile?SharePointWorkbook.Read(uri,true,read,cancel):read(source);
        }
        private static DesignTracker ReadWorkbook(ZipArchive zip, TagMatcher matcher, DesignLayout layout)
        {
            var sheet = Part(zip, "xl/workbook.xml").Descendants(Sheet + "sheet").FirstOrDefault(
                s => string.Equals((string)s.Attribute("name"), layout.Worksheet.Trim(), StringComparison.OrdinalIgnoreCase));
            if (sheet == null) throw new InvalidDataException("Worksheet not found: " + layout.Worksheet);
            XNamespace relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            string id = (string)sheet.Attribute(relationships + "id");
            var rels = Part(zip, "xl/_rels/workbook.xml.rels").Elements().ToArray();
            Func<XElement, string> target = rel => new Uri(new Uri("https://package.local/xl/workbook.xml"), (string)rel.Attribute("Target")).AbsolutePath.TrimStart('/');
            var sheetRel = rels.Single(r => (string)r.Attribute("Id") == id);
            var shared = rels.FirstOrDefault(r => (string)r.Attribute("Type") == relationships.NamespaceName + "/sharedStrings");
            var strings = shared == null ? new string[0] : Part(zip, target(shared)).Elements(Sheet + "si").Select(TextRuns).ToArray();
            var result = new DesignTracker(layout);
            var headers = layout.Headers();
            string[] columns = null;
            foreach (var row in Part(zip, target(sheetRel)).Descendants(Sheet + "row"))
            {
                var fields = new string[headers.Length];
                for (int i = 0; i < fields.Length; i++) fields[i] = "";
                foreach (var cell in row.Elements(Sheet + "c"))
                {
                    string address = (string)cell.Attribute("r") ?? "";
                    int end = 0;
                    while (end < address.Length && char.IsLetter(address[end])) end++;
                    string col = address.Substring(0, end);
                    if (columns == null)
                    {
                        string header = Value(cell, strings).Trim();
                        int i = Array.FindIndex(headers, h => string.Equals(h, header, StringComparison.OrdinalIgnoreCase));
                        if (i >= 0) fields[i] = col;
                    }
                    else
                    {
                        int i = Array.IndexOf(columns, col);
                        if (i >= 0) fields[i] = Value(cell, strings);
                    }
                }
                if (columns != null) result.Add(matcher, fields);
                else if (fields.All(c => c.Length > 0)) columns = fields;
            }
            if (columns == null) throw new InvalidDataException(layout.Worksheet + " needs the headers " + string.Join(", ", headers) + ".");
            return result;
        }
    }
}
