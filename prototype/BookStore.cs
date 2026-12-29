using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml.Linq;

namespace ReadingDemo {
    internal class Chapter {
        public int Number;
        public string Title;
        public List<string> Paragraphs = new List<string>();
        public string Body { get { return string.Join("\n\n", Paragraphs); } }
    }
    internal class Progress {
        public int Current { get; set; }
        public int Safe { get; set; }
        public int Position { get; set; }
        public int ViewChapter { get; set; }
        public List<int> Bookmarks { get; set; }
        public Dictionary<string,string> Notes { get; set; }
        public Progress() { Current=1; Safe=0; ViewChapter=0; Bookmarks=new List<int>(); Notes=new Dictionary<string,string>(); }
    }
    internal class Book {
        public string Name, FileName, Id, Warning;
        public Image Cover;
        public Progress Progress = new Progress();
        public List<Chapter> Chapters;
        public bool Sample;
    }
    internal class Store {
        public readonly string DataDir;
        public List<Book> Books = new List<Book>();
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        readonly Dictionary<string,Progress> saved = new Dictionary<string,Progress>();
        public Store(string baseDir) {
            DataDir=Path.Combine(baseDir,"demo_data");
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(Path.Combine(DataDir,"imports"));
            try { var state=json.Deserialize<Dictionary<string,Progress>>(File.ReadAllText(Path.Combine(DataDir,"reading.json"),Encoding.UTF8)); if(state!=null) foreach(var pair in state) saved[pair.Key]=pair.Value; } catch {}
            string normalized=baseDir.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            Discover(normalized);
            var parent=Directory.GetParent(normalized);
            if(parent!=null&&Directory.Exists(Path.Combine(parent.FullName,"tools")))Discover(parent.FullName);
            foreach(var f in Directory.GetFiles(Path.Combine(DataDir,"imports"))) if(IsBook(f)) AddFile(f,Path.GetFileNameWithoutExtension(f),null);
            if(Books.Count==0) AddSample();
        }
        static bool IsBook(string file) { string x=Path.GetExtension(file).ToLowerInvariant(); return x==".epub"||x==".txt"; }
        void Discover(string root) {
            if(!Directory.Exists(root))return;
            foreach(string d in Directory.GetDirectories(root,"novel-*")) {
                string src=Path.Combine(d,"novel"); if(!Directory.Exists(src)) continue;
                string[] files=Directory.GetFiles(src).Where(IsBook).ToArray(); if(files.Length!=1)continue;
                var p=new Progress(); string name=Path.GetFileName(d).Substring(6);
                try { var obj=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(d,"reading_progress.json"),Encoding.UTF8)); if(obj.ContainsKey("book"))name=Convert.ToString(obj["book"]); p.Current=Convert.ToInt32(obj["current_chapter"]); p.Safe=Convert.ToInt32(obj["spoiler_safe_through_chapter"]); }catch{}
                AddFile(files[0],name,p);
            }
        }
        Book AddFile(string file,string name,Progress initial) {
            if(Books.Any(b=>string.Equals(b.FileName,file,StringComparison.OrdinalIgnoreCase)))return null;
            var book=new Book {FileName=file,Name=name,Id=Path.GetFullPath(file),Progress=initial??new Progress()};
            if(saved.ContainsKey(book.Id))book.Progress=saved[book.Id];
            if(book.Progress.Bookmarks==null)book.Progress.Bookmarks=new List<int>();
            if(book.Progress.Notes==null)book.Progress.Notes=new Dictionary<string,string>();
            if(Path.GetExtension(file).Equals(".epub",StringComparison.OrdinalIgnoreCase))try { ReadCover(book); }catch{}
            Books.Add(book); return book;
        }
        public Book Import(string file) {
            if(!IsBook(file))throw new Exception("请选择 EPUB 或 TXT 文件。");
            if(Books.Any(b=>string.Equals(b.FileName,file,StringComparison.OrdinalIgnoreCase)))return Books.First(b=>string.Equals(b.FileName,file,StringComparison.OrdinalIgnoreCase));
            string dest=Path.Combine(DataDir,"imports",Path.GetFileName(file));
            if(File.Exists(dest))dest=Path.Combine(DataDir,"imports",Path.GetFileNameWithoutExtension(file)+"_"+Guid.NewGuid().ToString("N").Substring(0,6)+Path.GetExtension(file));
            File.Copy(file,dest,false);
            var book=AddFile(dest,Path.GetFileNameWithoutExtension(file),null);
            return book;
        }
        public void Save() {
            foreach(var b in Books)saved[b.Id]=b.Progress;
            var target=Path.Combine(DataDir,"reading.json"); var tmp=target+".tmp";
            File.WriteAllText(tmp,json.Serialize(saved),new UTF8Encoding(false));
            if(File.Exists(target))File.Replace(tmp,target,null);else File.Move(tmp,target);
        }
        void AddSample() {
            var b=new Book {Name="雾山来信",Id="sample-original-demo",Sample=true,Chapters=new List<Chapter>()};
            string[] names={"雨落在镇上","旧钟楼","一封没有署名的信","山间的微光"};
            string[] bodies={
                "雨从清晨落到黄昏，镇上的青石路泛着湿润的光。林舟撑着伞走进邮局，柜台后的人正忙着整理一捆信件。\n\n他来这里寻找三年前失踪的地图。管理员告诉他，旧钟楼旁的书店还保留着一份手写目录。\n\n林舟道谢，沿着河岸向钟楼走去。远处的山影被薄雾遮住，街灯一盏盏亮起。",
                "钟楼下的书店只开着一盏灯。书架上放着几份旧地图，每一份都标着不同年代的山路。\n\n店主从抽屉里拿出一本蓝色封皮的笔记，指给林舟看一处被圈起来的地名。\n\n他记下地名，把笔记放回原处。",
                "翌日清晨，林舟在门前找到一封没有署名的信。信中写着山路的起点和一条提醒：遇见岔路时，先看水流。",
                "林舟背起行囊，沿溪谷走进山间。薄雾慢慢散去，树叶间透出清晨的光。"
            };
            for(int i=0;i<names.Length;i++)b.Chapters.Add(new Chapter{Number=i+1,Title="第"+(i+1)+"章  "+names[i],Paragraphs=bodies[i].Split(new[]{"\n\n"},StringSplitOptions.RemoveEmptyEntries).ToList()});
            b.Progress.Current=2;b.Progress.Safe=1;
            if(saved.ContainsKey(b.Id))b.Progress=saved[b.Id]; Books.Add(b);
        }
        static string ReadEntry(ZipArchive zip,string name) { var e=zip.GetEntry(name);if(e==null)throw new Exception("EPUB 文件缺少："+name);using(var reader=new StreamReader(e.Open(),Encoding.UTF8,true))return reader.ReadToEnd(); }
        static string Attr(XElement e,string n) { var a=e.Attribute(n);return a==null?"":a.Value; }
        static XElement Package(ZipArchive zip,out string opf) {var doc=XDocument.Parse(ReadEntry(zip,"META-INF/container.xml")); var root=doc.Descendants().FirstOrDefault(e=>e.Name.LocalName=="rootfile"); if(root==null)throw new Exception("EPUB 缺少书籍清单。");opf=Attr(root,"full-path");return XDocument.Parse(ReadEntry(zip,opf)).Root;}
        static string EntryPath(string opf,string href) { var baseUri=new Uri("http://book.local/"+opf);return Uri.UnescapeDataString(new Uri(baseUri,href.Split('#')[0]).AbsolutePath.TrimStart('/')); }
        static void ReadCover(Book b) {
            using(var z=ZipFile.OpenRead(b.FileName)) {
                string opf;var p=Package(z,out opf);var manifest=p.Descendants().Where(e=>e.Name.LocalName=="item").ToList();
                var cover=manifest.FirstOrDefault(e=>Attr(e,"properties").Split(' ').Contains("cover-image"));
                if(cover==null) {var meta=p.Descendants().FirstOrDefault(e=>e.Name.LocalName=="meta"&&Attr(e,"name")=="cover");if(meta!=null)cover=manifest.FirstOrDefault(e=>Attr(e,"id")==Attr(meta,"content"));}
                if(cover==null)cover=manifest.FirstOrDefault(e=>Attr(e,"media-type").StartsWith("image/")&&Attr(e,"href").ToLowerInvariant().Contains("cover"));
                if(cover!=null) {var en=z.GetEntry(EntryPath(opf,Attr(cover,"href"))); if(en!=null)using(var s=en.Open())using(var im=Image.FromStream(s))b.Cover=new Bitmap(im);}
            }
        }
        static int Num(string raw) {
            int x;if(int.TryParse(raw,out x))return x;
            string chars="零〇一二两三四五六七八九";int[] vals={0,0,1,2,2,3,4,5,6,7,8,9};
            int number=0,section=0,total=0;bool units=false;
            foreach(char ch in raw) {int k=chars.IndexOf(ch);if(k>=0){number=number*10+vals[k];continue;} int v=ch=='十'?10:ch=='百'?100:ch=='千'?1000:ch=='万'?10000:0;if(v==0)return -1;units=true;if(v==10000){total+=(section+number==0?1:section+number)*v;section=0;}else section+=(number==0?1:number)*v;number=0;}
            return units?total+section+number:number;
        }
        static Regex heading=new Regex(@"^\s*第\s*([0-9０-９零〇一二两三四五六七八九十百千万]+)\s*章\s*(.*?)\s*$",RegexOptions.Compiled);
        static IEnumerable<string> HtmlLines(string data) {
            data=Regex.Replace(data,@"<(script|style|head|nav)\b[^>]*>[\s\S]*?</\1\s*>","",RegexOptions.IgnoreCase);
            data=Regex.Replace(data,@"</?(?:h[1-6]|p|div|li|section|article|blockquote|pre|br)\b[^>]*>","\n",RegexOptions.IgnoreCase);
            data=Regex.Replace(data,@"<[^>]+>","");
            foreach(string s in data.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)) {string line=Regex.Replace(WebUtility.HtmlDecode(s),@"\s+"," ").Trim();if(line.Length>0)yield return line;}
        }
        static IEnumerable<string> Lines(Book b) {
            if(Path.GetExtension(b.FileName).ToLowerInvariant()==".txt") {
                byte[] raw=File.ReadAllBytes(b.FileName);string content;
                if(raw.Length>=2&&((raw[0]==255&&raw[1]==254)||(raw[0]==254&&raw[1]==255)))content=(raw[0]==255?Encoding.Unicode:Encoding.BigEndianUnicode).GetString(raw,2,raw.Length-2);
                else {try{content=new UTF8Encoding(false,true).GetString(raw);}catch{content=Encoding.GetEncoding("GB18030").GetString(raw);}}
                foreach(var l in content.Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries)) {var s=l.Trim().TrimStart('\uFEFF');if(s.Length>0)yield return s;}yield break;
            }
            using(var zip=ZipFile.OpenRead(b.FileName)) {
                string opf;var p=Package(zip,out opf);var items=p.Descendants().Where(e=>e.Name.LocalName=="item").ToDictionary(e=>Attr(e,"id"),e=>Attr(e,"href"));
                foreach(var item in p.Descendants().Where(e=>e.Name.LocalName=="itemref")) {
                    string href;if(!items.TryGetValue(Attr(item,"idref"),out href))continue;
                    string entry=EntryPath(opf,href);string ext=Path.GetExtension(entry).ToLowerInvariant();if(ext!=".html"&&ext!=".xhtml"&&ext!=".htm")continue;
                    foreach(var s in HtmlLines(ReadEntry(zip,entry)))yield return s;
                }
            }
        }
        public static void Load(Book book) {
            if(book.Chapters!=null)return;var result=new List<Chapter>();Chapter current=null;
            foreach(var line in Lines(book)) {
                var m=line.Length<=100?heading.Match(line):Match.Empty;
                if(m.Success) {
                    int n=Num(m.Groups[1].Value.Normalize(NormalizationForm.FormKC));
                    if(n<1)throw new Exception("无法识别章节编号。");
                    if(current!=null&&n<=current.Number) { book.Warning="检测到第"+n+"章编号重复或重置，演示仅加载此前无歧义章节。";result.RemoveAll(c=>c.Number>=n);break; }
                    current=new Chapter{Number=n,Title=line};result.Add(current);
                }else if(current!=null)current.Paragraphs.Add(line);
            }
            if(result.Count==0)throw new Exception("未识别到标准章节标题（第…章）。此原型暂不支持该文件的目录格式。");
            book.Chapters=result;
        }
        public static List<Chapter> Search(Book book,string term,int safe) {
            if(book.Chapters==null||string.IsNullOrWhiteSpace(term))return new List<Chapter>();
            return book.Chapters.Where(c=>c.Number<=safe&&(c.Title.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0||c.Paragraphs.Any(p=>p.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0))).Take(8).ToList();
        }
    }
}
