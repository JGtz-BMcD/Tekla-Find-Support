using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace PipeSupportSteel
{
    public sealed class OnlineLibraryPreferences
    {
        public bool Enabled{get;set;}public string Repository{get;set;}public string Branch{get;set;}public string CatalogPath{get;set;}
        public OnlineLibraryPreferences(){Repository="https://github.com/JGtz-BMcD/NWD-Supplemental-Steel";Branch="main";CatalogPath="preset-library/index.json";}
        internal string Slug(){Uri uri;if(!Uri.TryCreate(Repository,UriKind.Absolute,out uri)||uri.Scheme!="https"||uri.Host!="github.com"||!uri.IsDefaultPort||!string.IsNullOrEmpty(uri.UserInfo)||!string.IsNullOrEmpty(uri.Query)||!string.IsNullOrEmpty(uri.Fragment))throw new ArgumentException("Enter a public GitHub repository URL: https://github.com/owner/repository");var parts=uri.AbsolutePath.Trim('/').Split('/');if(parts.Length!=2||parts.Any(part=>!Regex.IsMatch(part,@"^[A-Za-z0-9_.-]+$")||part=="."||part==".."))throw new ArgumentException("Use the repository URL, without a file or release path.");if(parts[1].EndsWith(".git",StringComparison.OrdinalIgnoreCase))parts[1]=parts[1].Substring(0,parts[1].Length-4);if(parts[1].Length==0)throw new ArgumentException("Enter a repository name.");return string.Join("/",parts);}
        internal static bool RelativePath(string value){return !string.IsNullOrWhiteSpace(value)&&value.Length<=500&&!value.StartsWith("/")&&!value.Contains("\\")&&!value.Contains(":")&&!value.Contains("%")&&!value.Contains("?")&&!value.Contains("#")&&!value.Any(char.IsControl)&&value.Split('/').All(part=>part.Length>0&&part!="."&&part!="..");}
        internal void Validate(){Slug();if(string.IsNullOrWhiteSpace(Branch)||Branch.Length>200||!Regex.IsMatch(Branch,@"^[A-Za-z0-9][A-Za-z0-9_./-]*$")||Branch.Contains("..")||Branch.EndsWith("/")||Branch.Contains("//"))throw new ArgumentException("Enter a valid branch or commit name.");if(!RelativePath(CatalogPath)||!CatalogPath.EndsWith(".json",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Enter the catalogue's repository-relative JSON path.");}
    }
    internal static class ZoomVisibility
    {
        internal static int Pixels(int level){return (int)Math.Round(5*Math.Pow(100,Math.Max(0,Math.Min(100,level))/100.0));}
        internal static int Level(int pixels){return (int)Math.Round(Math.Max(0,Math.Min(100,100*Math.Log(Math.Max(1,pixels)/5.0)/Math.Log(100))));}
    }
    public sealed class ExclusionRule
    {
        public bool Enabled { get; set; }
        public string Field { get; set; }
        public string Category { get; set; }
        public string Property { get; set; }
        public string Contains { get; set; }
        public ExclusionRule() { Enabled=true; Field="Name"; Category=""; Property=""; Contains=""; }
        internal bool Matches(string value) { return !string.IsNullOrWhiteSpace(Contains) && (value??"").IndexOf(Contains.Trim(),StringComparison.OrdinalIgnoreCase)>=0; }
        internal void Validate() {
            if(!Enabled)return;
            if(Field!="Name"&&Field!="Class name"&&Field!="Property")throw new ArgumentException("Choose Name, Class name, or Property for each exclusion.");
            if(string.IsNullOrWhiteSpace(Contains)||Contains.Length>200)throw new ArgumentException("Each enabled exclusion needs text to match (up to 200 characters).");
            if(Field=="Property"&&(string.IsNullOrWhiteSpace(Category)||string.IsNullOrWhiteSpace(Property)))throw new ArgumentException("Property exclusions need both a category and property name.");
        }
    }
    public sealed class TagPropertySource
    {
        public string Category {get;set;}
        public string Property {get;set;}
        internal bool IsObjectName {get{return string.Equals(Category,"Item",StringComparison.OrdinalIgnoreCase)&&string.Equals(Property,"Name",StringComparison.OrdinalIgnoreCase);}}
        public override string ToString(){return IsObjectName?"Object name (selection tree)":Category+" → "+Property;}
    }
    public sealed class TagPart
    {
        public string Text {get;set;}
        public string Separator {get;set;}
        public string Variation {get;set;}
        public bool Visible {get;set;}
    }
    internal static class SampleTags
    {
        internal static readonly string[] Modes={"Keep exactly", "Same letters, vary digits", "Any letters/digits", "Letters only", "Digits only", "Same digit count", "Support number", "Support number (same length)"};
        internal static List<TagPart> Split(string sample)
        {
            if(string.IsNullOrWhiteSpace(sample)||sample.Length>256||!Regex.IsMatch(sample,@"^[A-Za-z0-9][A-Za-z0-9_. /:-]*[A-Za-z0-9]$"))throw new ArgumentException("Enter a sample tag using letters, digits and separators such as dashes or underscores.");
            var parts=Regex.Matches(sample,@"(?<sep>[^A-Za-z0-9]*)(?<part>[A-Za-z0-9]+)").Cast<Match>().Select(m=>new TagPart{Text=m.Groups["part"].Value,Separator=m.Groups["sep"].Value,Variation="Keep exactly",Visible=true}).ToList();
            if(!parts.Any(p=>Regex.IsMatch(p.Text,@"^\d+$"))){var last=parts.Last();var suffix=Regex.Match(last.Text,@"^(.*?)(\d+)$");if(suffix.Success&&suffix.Groups[1].Length>0){last.Text=suffix.Groups[1].Value;parts.Add(new TagPart{Text=suffix.Groups[2].Value,Separator="",Visible=true,Variation="Support number"});}}
            var number=parts.LastOrDefault(p=>Regex.IsMatch(p.Text,@"^\d+$"));if(number==null)throw new ArgumentException("The sample needs a numeric support identifier, for example 5001.");
            number.Variation="Support number";
            foreach(var part in parts.Where(p=>p!=number&&Regex.IsMatch(p.Text,@"[A-Za-z]")&&Regex.IsMatch(p.Text,@"\d")))part.Variation="Same letters, vary digits";
            return parts;
        }
        internal static bool IsNumber(TagPart part){return part.Variation=="Support number"||part.Variation=="Support number (same length)";}
        private static string PartExpression(TagPart part)
        {
            switch(part.Variation){
                case "Keep exactly":return Regex.Escape(part.Text);
                case "Same letters, vary digits":return Regex.Replace(Regex.Escape(part.Text),@"\d+",m=>@"\d{"+m.Length+"}");
                case "Any letters/digits":return "[A-Za-z0-9]+";
                case "Letters only":return "[A-Za-z]+";
                case "Digits only":case "Support number":return @"\d+";
                case "Same digit count":case "Support number (same length)":return @"\d{"+part.Text.Length+"}";
                default:throw new ArgumentException("Choose an allowed variation for each tag piece.");
            }
        }
        internal static Regex Compile(List<TagPart> parts)
        {
            if(parts==null||parts.Count<1||parts.Count>32||parts.Any(p=>p==null||string.IsNullOrEmpty(p.Text)||p.Text.Length>128||!Regex.IsMatch(p.Text,"^[A-Za-z0-9]+$")||p.Separator==null||p.Separator.Length>16||!Regex.IsMatch(p.Separator,@"^[-_. /:]*$")))throw new ArgumentException("Use a valid sample tag with up to 32 pieces.");
            if(parts.Count(IsNumber)!=1)throw new ArgumentException("Mark exactly one numeric piece as Support number.");
            if(!parts.Any(p=>p.Visible))throw new ArgumentException("Select at least one piece to display.");
            if(!parts.Any(p=>p.Variation=="Keep exactly"||(p.Variation=="Same letters, vary digits"&&p.Text.Any(char.IsLetter))))throw new ArgumentException("Keep a fixed project or support prefix to avoid matching unrelated objects.");
            string expression="";for(int i=0;i<parts.Count;i++){var p=parts[i];string value=PartExpression(p);if(!Regex.IsMatch(p.Text,"^(?:"+value+")$",RegexOptions.IgnoreCase))throw new ArgumentException("The selected variation must accept its sample piece: "+p.Text);expression+=Regex.Escape(p.Separator)+"(?<p"+i+">"+(IsNumber(p)?"(?<number>"+value+")":value)+")";}
            return new Regex(@"(?<![A-Za-z0-9_-])"+expression+@"(?![A-Za-z0-9_-])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
        }
        internal static string Display(List<TagPart> parts,string full)
        {
            var match=Compile(parts).Match(full);if(!match.Success)throw new ArgumentException("Tag does not match the selected sample layout.");
            string text="";for(int i=0;i<parts.Count;i++)if(parts[i].Visible)text+=(text.Length==0?"":parts[i].Separator)+match.Groups["p"+i].Value;return text;
        }
        internal static string NativePattern(List<TagPart> parts){return string.Concat(parts.Select(p=>p.Separator+(IsNumber(p)?"{number}":p.Variation=="Keep exactly"?p.Text:"*")));}
        internal static NamingRule Rule(List<TagPart> parts)
        {
            Compile(parts);
            return new NamingRule{Parts=parts,Pattern=NativePattern(parts),Label="{tag}"};
        }
    }
    public sealed class NamingRule
    {
        public string Pattern { get; set; }
        public string Label { get; set; }
        public List<TagPart> Parts {get;set;}
        private static readonly Regex LabelToken = new Regex(@"\{(?<token>number|tag|after:[^{}]+)\}", RegexOptions.CultureInvariant);
        public NamingRule() { Pattern = "*-TS-{number}"; Label = "TS-{number}"; }
        internal Regex Compile()
        {
            if(Parts!=null)return SampleTags.Compile(Parts);
            if (string.IsNullOrWhiteSpace(Pattern) || Pattern.Split(new[] { "{number}" }, StringSplitOptions.None).Length != 2)
                throw new ArgumentException("Each naming pattern must contain {number} exactly once.");
            if (string.IsNullOrWhiteSpace(Label) || !LabelToken.IsMatch(Label) || LabelToken.Replace(Label, "").IndexOfAny(new[] { '{', '}' }) >= 0)
                throw new ArgumentException("Each label must use {number}, {tag}, or {after:prefix}.");
            return new Regex(@"(?<![A-Za-z0-9-])" + Regex.Escape(Pattern.Trim()).Replace(@"\*", @"[A-Za-z0-9_-]*?").Replace(@"\{number}", @"(?<number>\d+)") + @"(?![A-Za-z0-9-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        }
        internal string FormatLabel(string full, string number)
        {
            if(Parts!=null)return SampleTags.Display(Parts,full);
            return LabelToken.Replace(Label, match => {
                string token = match.Groups["token"].Value;
                if (token == "number") return number;
                if (token == "tag") return full;
                string prefix = token.Substring("after:".Length);
                return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? full.Substring(prefix.Length) : full;
            });
        }
    }
    public sealed class TrackerStatusRule
    {
        public string Name {get;set;}
        public string Column {get;set;}
        public string Values {get;set;}
        public string AlsoColumn {get;set;}
        public string AlsoValues {get;set;}
        public string Color {get;set;}
        public bool Highlight {get;set;}
        public TrackerStatusRule(){Highlight=true;}
        internal string Description { get { return Column+" = "+Values+(string.IsNullOrWhiteSpace(AlsoColumn)?"":" and "+AlsoColumn+" = "+AlsoValues); } }
    }
    public sealed class DesignLayout
    {
        public List<TrackerStatusRule> Statuses { get; set; }
        internal List<TrackerStatusRule> EffectiveRules(ProjectSettings project=null)
        {
            if(Statuses!=null) return Statuses;
            return new List<TrackerStatusRule> {
                new TrackerStatusRule { Name="Released / ready to model", Column=SingleStatus?StatusHeader:ActionHeader, Values=SingleStatus?GreenValues:ReadyActionValues,
                    AlsoColumn=SingleStatus?null:ReleaseHeader, AlsoValues=SingleStatus?null:ReleasedGateValues, Color=project==null?"#0A662E":project.ReleasedColor, Highlight=project==null||project.HighlightReleased },
                new TrackerStatusRule { Name="In design", Column=SingleStatus?StatusHeader:EngineerHeader, Values=SingleStatus?YellowValues:ActiveEngineerValues,
                    AlsoColumn=SingleStatus?null:ReleaseHeader, AlsoValues=SingleStatus?null:UnreleasedGateValues, Color=project==null?"#FFD133":project.InDesignColor, Highlight=project==null||project.HighlightInDesign }
            };
        }
        public string Worksheet { get; set; }
        public bool SingleStatus { get; set; }
        public string TagHeader { get; set; }
        public string ReleaseHeader { get; set; }
        public string EngineerHeader { get; set; }
        public string ActionHeader { get; set; }
        public string StatusHeader { get; set; }
        public string ReleasedGateValues { get; set; }
        public string UnreleasedGateValues { get; set; }
        public string ReadyActionValues { get; set; }
        public string ActiveEngineerValues { get; set; }
        public string GreenValues { get; set; }
        public string YellowValues { get; set; }

        public DesignLayout()
        {
            Worksheet = "Summary"; TagHeader = "Tag"; ReleaseHeader = "Released";
            EngineerHeader = "Engineer Status"; ActionHeader = "Action"; StatusHeader = "Status";
            ReleasedGateValues = "Released";
            UnreleasedGateValues = "Hold; Not released; Unreleased";
            ReadyActionValues = "Ready to model; Being modeled; Up to date";
            ActiveEngineerValues = "In progress; In design; Under QC; Under Q4";
            GreenValues = "Ready to model; Complete"; YellowValues = "In design; In progress";
        }
        internal string[] Headers()
        {
            if (Statuses!=null) return new[]{TagHeader}.Concat(Statuses.SelectMany(r=>new[]{r.Column,r.AlsoColumn}).Where(v=>!string.IsNullOrWhiteSpace(v))).Select(s=>s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var names = SingleStatus ? new[] { TagHeader, StatusHeader } : new[] { TagHeader, ReleaseHeader, EngineerHeader, ActionHeader };
            return names.Select(n => (n ?? "").Trim()).ToArray();
        }
        internal static HashSet<string> Values(string input)
        {
            return new HashSet<string>((input ?? "").Split(';').Select(v => v.Trim()).Where(v => v.Length != 0), StringComparer.OrdinalIgnoreCase);
        }
        internal void Validate()
        {
            if (Statuses!=null) {
                if (string.IsNullOrWhiteSpace(Worksheet)||string.IsNullOrWhiteSpace(TagHeader)) throw new ArgumentException("Enter the worksheet name and support tag column.");
                if(Statuses.Count<1||Statuses.Count>4)throw new ArgumentException("Choose one to four design statuses.");
                var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"Unknown / unmatched"};
                foreach(var r in Statuses){
                    if(r==null||string.IsNullOrWhiteSpace(r.Name)||!names.Add(r.Name.Trim()))throw new ArgumentException("Give each status a unique name.");
                    if(string.IsNullOrWhiteSpace(r.Column)||Values(r.Values).Count==0||(Values(r.AlsoValues).Count==0) != string.IsNullOrWhiteSpace(r.AlsoColumn))throw new ArgumentException("Complete the column and matching values for "+r.Name+".");
                    if(string.Equals(TagHeader.Trim(),r.Column.Trim(),StringComparison.OrdinalIgnoreCase)||string.Equals(TagHeader.Trim(),(r.AlsoColumn??"").Trim(),StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Choose a status column different from the tag column.");
                    if(!Regex.IsMatch(r.Color??"", @"\A#[0-9A-Fa-f]{6}\z"))throw new ArgumentException("Choose a label color for "+r.Name+".");
                }
                return;
            }
            string[] headers = Headers();
            if (string.IsNullOrWhiteSpace(Worksheet) || headers.Any(string.IsNullOrEmpty) || headers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != headers.Length)
                throw new ArgumentException("Enter a worksheet name and a different column heading for each tracker field.");
            if (!SingleStatus && (new[] { ReleasedGateValues, UnreleasedGateValues, ReadyActionValues, ActiveEngineerValues }.Any(v => Values(v).Count == 0) ||
                Values(ReleasedGateValues).Overlaps(Values(UnreleasedGateValues))))
                throw new ArgumentException("Enter values for each handoff rule. The two release gate lists must be distinct.");
            if (SingleStatus && (Values(GreenValues).Count == 0 || Values(YellowValues).Count == 0 || Values(GreenValues).Overlaps(Values(YellowValues))))
                throw new ArgumentException("Enter distinct values for released and in-design statuses. Separate multiple values with semicolons.");
        }
    }
    public sealed class ProjectSettings
    {
        public List<NamingRule> Rules { get; set; }
        public List<ExclusionRule> Exclusions { get; set; }
        public List<string> TagPropertyCategories { get; set; }
        public List<TagPropertySource> TagPropertySources {get;set;}
        internal IEnumerable<TagPropertySource> EffectiveTagSources(){return TagPropertySources??new[]{new TagPropertySource{Category="Item",Property="Name"}}.Concat(TagPropertyCategories.SelectMany(c=>new[]{"Name","Tag","Support Tag","Supp Steel Tag"}.Select(p=>new TagPropertySource{Category=c,Property=p}))).GroupBy(p=>p.Category+"\n"+p.Property,StringComparer.OrdinalIgnoreCase).Select(g=>g.First());}
        public int Transparency { get; set; }
        public string FocusBackgroundMode { get; set; }
        public int LabelPixels { get; set; }
        public int MaxLabels { get; set; }
        public bool DynamicLabels { get; set; }
        public bool ScaleLabelsWithZoom { get; set; }
        public int MinSupportPixels { get; set; }
        public int? LabelDistanceLevel { get; set; }
        internal int DistanceLevel { get { return LabelDistanceLevel??ZoomVisibility.Level(MinSupportPixels); } set { LabelDistanceLevel=value; } }
        public int MaxSupportPixels { get; set; }
        public bool OneLabelPerLocation { get; set; }
        public double LocationMergeMm { get; set; }
        internal double LocationMergeInches { get { return LocationMergeMm/25.4; } set { LocationMergeMm=value*25.4; } }
        public string LabelTextColor { get; set; }
        public string LabelBackgroundColor { get; set; }
        public int LabelBackgroundOpacity { get; set; }
        public bool ShowLabelBackground { get; set; }
        public bool KeepNearbyPipes { get; set; }
        public double PipeToleranceMm { get; set; }
        public int PipeSearchSeconds { get; set; }
        public string ReleasedColor { get; set; }
        public string InDesignColor { get; set; }
        public bool HighlightReleased { get; set; }
        public bool HighlightInDesign { get; set; }
        public string DesignWorkbook { get; set; }
        public DesignLayout TrackerLayout { get; set; }
        public int DesignCheckMinutes { get; set; }
        public string StatusCsv { get; set; }
        public string TagColumn { get; set; }
        public string StructuralColumn { get; set; }
        public string MechanicalColumn { get; set; }
        public ProjectSettings()
        {
            TrackerLayout = new DesignLayout();
            ReleasedColor = "#0A662E"; InDesignColor = "#FFD133";
            HighlightReleased = HighlightInDesign = true;
            Rules = new List<NamingRule> { new NamingRule() }; Transparency = 85; LabelPixels = 14; MaxLabels = 500;
            Exclusions = new List<ExclusionRule>();
            foreach(string field in new[]{"Name","Class name"})foreach(string text in new[]{"Cable Tray","CableTray"})Exclusions.Add(new ExclusionRule{Field=field,Contains=text});
            FocusBackgroundMode = "hide";
            DynamicLabels = true; ScaleLabelsWithZoom = false; MinSupportPixels = 80; MaxSupportPixels = 0;
            OneLabelPerLocation = true; LocationMergeMm = 1000; LabelTextColor = "#FFFFFF";
            LabelBackgroundColor = "#102131"; LabelBackgroundOpacity = 85; ShowLabelBackground = true;
            TagPropertyCategories = new List<string> { "Item", "Smart3D", "Standard", "Element", "BMCD" };
            PipeToleranceMm = 100; PipeSearchSeconds = 10; StatusCsv = ""; TagColumn = "Supp Steel Tag";
            StructuralColumn = "Release To Structural For Design"; MechanicalColumn = "Release To Mechanical For Support Attachment";
        }
        internal void Validate()
        {
            // Retain legacy JSON fields for compatibility; the unsafe feature has no execution path.
            KeepNearbyPipes=false;ScaleLabelsWithZoom=false;
            if (TrackerLayout == null) TrackerLayout = new DesignLayout();
            TrackerLayout.Validate();
            if (DesignCheckMinutes < 0 || DesignCheckMinutes > 10080) throw new ArgumentException("Use 0 to 10080 minutes for structural tracker checks.");
            if (Rules == null || Rules.Count == 0) throw new ArgumentException("Add at least one naming convention.");
            foreach (var rule in Rules) rule.Compile();
            if(Exclusions==null)Exclusions=new List<ExclusionRule>();
            if(Exclusions.Count>64)throw new ArgumentException("Use at most 64 exclusion rules.");
            foreach(var exclusion in Exclusions) { if(exclusion==null)throw new ArgumentException("An exclusion row is empty."); exclusion.Validate(); }
            if (TagPropertyCategories == null || TagPropertyCategories.Count > 64 || TagPropertyCategories.Any(c => string.IsNullOrWhiteSpace(c) || c.Length > 200)) throw new ArgumentException("Enter up to 64 property category names, separated by semicolons. Leave the list empty to search item names only.");
            if(TagPropertySources!=null&&(TagPropertySources.Count==0||TagPropertySources.Count>64||TagPropertySources.Any(p=>p==null||string.IsNullOrWhiteSpace(p.Category)||string.IsNullOrWhiteSpace(p.Property)||p.Category.Length>200||p.Property.Length>200)))throw new ArgumentException("Choose at least one tag property, with a category and property name for each.");
            if (Transparency < 0 || Transparency > 100 || LabelPixels < 10 || LabelPixels > 48 || MaxLabels < 1 || MaxLabels > 10000)
                throw new ArgumentException("One or more settings are outside the allowed range.");
            if(LabelDistanceLevel.HasValue&&(LabelDistanceLevel.Value<0||LabelDistanceLevel.Value>100))throw new ArgumentException("Label distance level must be 0–100.");
            if (MinSupportPixels < 1 || MinSupportPixels > 10000 || MaxSupportPixels < 0 || MaxSupportPixels > 100000 || (MaxSupportPixels > 0 && MaxSupportPixels <= MinSupportPixels) || LocationMergeMm < 0 || LocationMergeMm > 10160 || LabelBackgroundOpacity < 0 || LabelBackgroundOpacity > 100)
                throw new ArgumentException("Check label zoom limits, location merge tolerance, and background opacity.");
            if (new[] { LabelTextColor, LabelBackgroundColor, ReleasedColor, InDesignColor }.Any(c => !Regex.IsMatch(c ?? "", @"\A#[0-9a-fA-F]{6}\z"))) throw new ArgumentException("Label colors must use #RRGGBB format.");
            if (new[] { TagColumn, StructuralColumn, MechanicalColumn }.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("Status column names cannot be blank.");
            if(FocusBackgroundMode!="hide"&&FocusBackgroundMode!="transparent")throw new ArgumentException("Choose Hide or Transparent for the Focus background.");
        }
        internal static string PathFor(string model)
        {
            string key;
            using (var hash = System.Security.Cryptography.SHA256.Create()) key = BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes((model ?? "unsaved").ToUpperInvariant()))).Replace("-", "").Substring(0, 20);
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PipeSupportSteel", key + ".json");
        }
        internal static ProjectSettings Load(string model)
        {
            string path = PathFor(model);
            var settings = File.Exists(path) ? new JavaScriptSerializer().Deserialize<ProjectSettings>(File.ReadAllText(path)) : new ProjectSettings();
            if (settings == null) throw new InvalidDataException("Project settings are empty: " + path);
            settings.Validate(); return settings;
        }
        internal void Save(string model)
        {
            Validate(); string path = PathFor(model); Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp"; File.WriteAllText(temp, new JavaScriptSerializer().Serialize(this));
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }
    }
    internal sealed class TagMatch
    {
        internal string Full, Label, Number;
    }
    internal sealed class TagMatcher
    {
        private readonly List<KeyValuePair<NamingRule, Regex>> rules;
        internal TagMatcher(ProjectSettings settings) { rules = settings.Rules.Select(r => new KeyValuePair<NamingRule, Regex>(r, r.Compile())).ToList(); }
        internal TagMatch Match(string value)
        {
            foreach (var rule in rules) {
                var match = rule.Value.Match(value ?? ""); if (!match.Success) continue;
                string number = match.Groups["number"].Value;
                string full = match.Value.ToUpperInvariant();
                return new TagMatch { Full = full, Number = number, Label = rule.Key.FormatLabel(full, number) };
            }
            return null;
        }
        internal static bool Search(TagMatch tag, string query)
        {
            query = (query ?? "").Trim();
            if (Regex.IsMatch(query, @"^\d+$")) return tag.Number.TrimStart('0') == query.TrimStart('0');
            return string.Equals(tag.Label, query, StringComparison.OrdinalIgnoreCase) || string.Equals(tag.Full, query, StringComparison.OrdinalIgnoreCase) || tag.Full.EndsWith("-" + query, StringComparison.OrdinalIgnoreCase);
        }
    }
}
