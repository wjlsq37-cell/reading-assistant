using System;
using System.Collections.Generic;

using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml.Linq;

namespace Shiye { static class Parser {
        static string ReadEntry(ZipArchive zip,string name) { var e=zip.GetEntry(name)??zip.Entries.FirstOrDefault(x=>string.Equals(x.FullName,name,StringComparison.OrdinalIgnoreCase));if(e!=null && e.Length>64000000)throw new InvalidDataException("EPUB entry too large");if(e==null)throw new Exception("EPUB 文件缺少："+name);using(var source=e.Open())using(var buffer=new MemoryStream()){source.CopyTo(buffer);return Decode(buffer.ToArray());} }
        static string Attr(XElement e,string n) { var a=e.Attribute(n);return a==null?"":a.Value; }
        static XElement Package(ZipArchive zip,out string opf) {var doc=XDocument.Parse(ReadEntry(zip,"META-INF/container.xml")); var root=doc.Descendants().FirstOrDefault(e=>e.Name.LocalName=="rootfile"); if(root==null)throw new Exception("EPUB 缺少书籍清单。");opf=Attr(root,"full-path");return XDocument.Parse(ReadEntry(zip,opf)).Root;}
        static string EntryPath(string opf,string href) { var baseUri=new Uri("http://book.local/"+opf);return Uri.UnescapeDataString(new Uri(baseUri,href.Split('#')[0]).AbsolutePath.TrimStart('/')); }
        public static byte[] ReadCover(string path) {
            using(var z=ZipFile.OpenRead(path)) {
                string opf;var p=Package(z,out opf);var manifest=p.Descendants().Where(e=>e.Name.LocalName=="item").ToList();
                var cover=manifest.FirstOrDefault(e=>Attr(e,"properties").Split(' ').Contains("cover-image"));
                if(cover==null) {var meta=p.Descendants().FirstOrDefault(e=>e.Name.LocalName=="meta"&&Attr(e,"name")=="cover");if(meta!=null)cover=manifest.FirstOrDefault(e=>Attr(e,"id")==Attr(meta,"content"));}
                if(cover==null)cover=manifest.FirstOrDefault(e=>Attr(e,"media-type").StartsWith("image/")&&Attr(e,"href").ToLowerInvariant().Contains("cover"));
                if(cover!=null) {var en=z.GetEntry(EntryPath(opf,Attr(cover,"href"))); if(en!=null)using(var s=en.Open())using(var buf=new MemoryStream()){s.CopyTo(buf);return buf.ToArray();}}
            }
            return null;
        }
        internal static int Num(string raw) {
            int x;if(int.TryParse(raw,out x))return x;
            string chars="零〇一二两三四五六七八九";int[] vals={0,0,1,2,2,3,4,5,6,7,8,9};
            int number=0,section=0,total=0;bool units=false;
            foreach(char ch in raw) {int k=chars.IndexOf(ch);if(k>=0){number=number*10+vals[k];continue;} int v=ch=='十'?10:ch=='百'?100:ch=='千'?1000:ch=='万'?10000:0;if(v==0)return -1;units=true;if(v==10000){total+=(section+number==0?1:section+number)*v;section=0;}else section+=(number==0?1:number)*v;number=0;}
            return units?total+section+number:number;
        }
        static string Decode(byte[] bytes){
            if(bytes.Length>=2 && (bytes[0]==255&&bytes[1]==254||bytes[0]==254&&bytes[1]==255))
                return (bytes[0]==255?Encoding.Unicode:Encoding.BigEndianUnicode).GetString(bytes,2,bytes.Length-2);
            try{return new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF');}
            catch(DecoderFallbackException){return Encoding.GetEncoding("GB18030").GetString(bytes);}
        }
        const string Digits=@"[0-9零〇一二两三四五六七八九十百千万]+";
        static Regex heading=new Regex(@"^(?:(?:正文|卷"+Digits+@"|第"+Digits+@"卷)[ \t:·\-]*)?(?:第\s*("+Digits+@")\s*[章回节話话篇集幕]|(?:chapter|chap\.?|ch\.?)\s*(\d+)\b|(\d{1,5})\s*[.、:｜|]\s*(?=\D)|(?:章|回|卷|节)\s*("+Digits+@")\b|第?\s*("+Digits+@")\s*[、.]\s*(?=\D))(.*)$",RegexOptions.Compiled|RegexOptions.IgnoreCase);
        static int Number(string s){
            if(s.Length>150)return 0;
            var m=heading.Match(s.Normalize(NormalizationForm.FormKC).TrimStart('#',' ','【','[','《','◆','■','*'));
            if(!m.Success)return 0;
            for(int i=1;i<=5;i++)if(m.Groups[i].Success)return Num(m.Groups[i].Value);
            return 0;
        }
        static string Plain(string s){return Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(s,@"<[^>]+>"," ")),@"\s+"," ").Trim();}
        static string Title(string s){return Regex.Replace(Plain(s),@"\s*[\r\n]+\s*"," ").Trim();}
        static string Clean(string s){
            s=Regex.Replace(s,@"<(script|style|head|nav|svg)\b[^>]*>[\s\S]*?</\1\s*>","",RegexOptions.IgnoreCase);
            s=Regex.Replace(s,@"<h([1-6])\b[^>]*>([\s\S]*?)</h\1\s*>",m=>"\n"+WebUtility.HtmlEncode(Title(m.Groups[2].Value))+"\n",RegexOptions.IgnoreCase);
            s=Regex.Replace(s,@"</?(?:p|div|li|section|article|blockquote|pre|br|tr|hr)\b[^>]*>","\n",RegexOptions.IgnoreCase);
            return WebUtility.HtmlDecode(Regex.Replace(s,@"<[^>]+>","")).Trim();
        }
        static string[] Split(string s){return s.Split(new[]{'\n','\r','\u2028','\u2029'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim().TrimStart('\uFEFF')).Where(x=>x!="").ToArray();}
        class Part{public bool Mapped;public string Heading;public string[] Lines;}
        class Link{public string Id,Label;}
        static Dictionary<string,List<Link>> Navigation(ZipArchive z,XElement pkg,string opf){
            var map=new Dictionary<string,List<Link>>(StringComparer.OrdinalIgnoreCase);
            foreach(var item in pkg.Descendants().Where(e=>e.Name.LocalName=="item"&&(Attr(e,"properties").Split(' ').Contains("nav")||Attr(e,"href").EndsWith(".ncx",StringComparison.OrdinalIgnoreCase)))){
                try{
                    var file=EntryPath(opf,Attr(item,"href"));
                    var doc=XDocument.Parse(ReadEntry(z,file).Replace("&nbsp;"," "));
                    foreach(var tag in doc.Descendants().Where(e=>e.Name.LocalName=="navPoint"||e.Name.LocalName=="a"&&e.Ancestors().Any(a=>a.Name.LocalName=="nav"&&!a.Attributes().Any(k=>k.Name.LocalName=="type"&&k.Value!="toc")))){
                        string label,href;
                        if(tag.Name.LocalName=="a"){href=Attr(tag,"href");label=tag.Value;}
                        else{
                            var src=tag.Elements().FirstOrDefault(e=>e.Name.LocalName=="content");var txt=tag.Elements().FirstOrDefault(e=>e.Name.LocalName=="navLabel");
                            if(src==null||txt==null)continue;href=Attr(src,"src");label=txt.Value;
                        }
                        if(string.IsNullOrWhiteSpace(label)||href=="")continue;
                        var key=EntryPath(file,href);var id=href.Contains("#")?Uri.UnescapeDataString(href.Substring(href.IndexOf('#')+1)):"";
                        if(!map.ContainsKey(key))map[key]=new List<Link>();
                        if(!map[key].Any(x=>x.Id==id))map[key].Add(new Link{Id=id,Label=Title(label)});
                    }
                }catch(System.Xml.XmlException){}catch(InvalidDataException){}catch(UriFormatException){}
            }
            return map;
        }
        static IEnumerable<Part> Parts(string path){
            if(Path.GetExtension(path).Equals(".txt",StringComparison.OrdinalIgnoreCase)){
                yield return new Part{Heading="",Lines=Split(Decode(File.ReadAllBytes(path)))};yield break;
            }
            using(var zip=ZipFile.OpenRead(path)){
                string opf;var pkg=Package(zip,out opf);var nav=Navigation(zip,pkg,opf);
                var items=pkg.Descendants().Where(e=>e.Name.LocalName=="item").ToDictionary(e=>Attr(e,"id"));
                foreach(var refTag in pkg.Descendants().Where(e=>e.Name.LocalName=="itemref")){
                    XElement item;if(!items.TryGetValue(Attr(refTag,"idref"),out item))throw new InvalidDataException("EPUB 阅读顺序与清单不匹配。");
                    if(Attr(item,"properties").Split(' ').Contains("nav"))continue;
                    string entry=EntryPath(opf,Attr(item,"href"));
                    if(!Regex.IsMatch(entry,@"\.x?html?$",RegexOptions.IgnoreCase)&&!Attr(item,"media-type").Contains("html"))continue;
                    string raw=ReadEntry(zip,entry);
                    if(Regex.Matches(raw,@"<a\s+[^>]*href",RegexOptions.IgnoreCase).Count>=3&&Plain(raw).Length<500)continue;
                    if(Regex.IsMatch(raw,@"<nav\b",RegexOptions.IgnoreCase)&&!Regex.IsMatch(raw,@"<p\b",RegexOptions.IgnoreCase))continue;
                    List<Link> links;nav.TryGetValue(entry,out links);
                    var cuts=new SortedDictionary<int,string>();
                    if(links!=null)foreach(var link in links){
                        var pos=Regex.Match(raw,"<[^>]*\\b(?:id|name)\\s*=\\s*['\"]"+Regex.Escape(link.Id)+"['\"][^>]*>",RegexOptions.IgnoreCase);
                        if(link.Id==""||links.Count==1)cuts[0]=link.Label;
                        else if(pos.Success)cuts[pos.Index]=link.Label;
                    }
                    if(cuts.Count==0){
                        var hs=Regex.Matches(raw,@"<h([1-4])\b[^>]*>([\s\S]*?)</h\1\s*>",RegexOptions.IgnoreCase);
                        foreach(Match m in hs)cuts[hs.Count==1?0:m.Index]=Title(m.Groups[2].Value);
                        if(hs.Count==0)cuts[0]=Title(Regex.Match(raw,@"<title[^>]*>([\s\S]*?)</title>",RegexOptions.IgnoreCase).Groups[1].Value);
                    }
                    if(!cuts.ContainsKey(0))cuts.Add(0,"");
                    var posList=cuts.Keys.ToList();posList.Add(raw.Length);
                    for(int i=0;i<posList.Count-1;i++){
                        var lines=Split(Clean(raw.Substring(posList[i],posList[i+1]-posList[i])));
                        if(lines.Length==0||Regex.IsMatch(lines[0],@"^(目录|目\s+录|Contents|Table of Contents)$",RegexOptions.IgnoreCase)&&raw.Contains("href="))continue;
                        yield return new Part{Heading=cuts[posList[i]],Lines=lines,Mapped=links!=null};
                    }
                }
            }
        }
        static List<Chapter> Numbered(List<Part> parts){
            bool standard=parts.SelectMany(x=>x.Lines).Any(x=>x.Length<100&&Regex.IsMatch(x,@"^第\s*[0-9一二三四五六七八九十百千万零〇]+\s*章"));
            var result=new List<Chapter>();var body=new List<string>();Chapter cur=null;
            foreach(var part in parts){
                int toc=Number(part.Heading);
                bool sectionStarted=false;
                if(toc>0&&Number(part.Lines[0])==0){
                    sectionStarted=true;
                    if(cur!=null)cur.Body=string.Join("\n",body);
                    cur=new Chapter{N=toc,Title=part.Heading};result.Add(cur);body.Clear();
                }
                foreach(var s in part.Lines){
                    int n=toc>0&&sectionStarted?0:Number(s);
                    if(standard&&n>0&&!s.Contains("章")&&n!=toc)n=0;
                    if(n>0) sectionStarted=true;
                    if(n>0&&n!=toc&&s.Length>12&&Regex.IsMatch(s,@"[，。；！？][^，。；！？]{3,}"))n=0;
                    if(n>0){
                        if(cur!=null)cur.Body=string.Join("\n",body);
                        string title=n==toc&&part.Heading.Length>s.Length?part.Heading:s;
                        if(n==toc&&cur!=null&&cur.N==n&&body.Count==0){cur.Title=title;continue;}
                        cur=new Chapter{N=n,Title=title};result.Add(cur);body.Clear();
                    }else if(cur!=null)body.Add(s);
                }
            }
            if(cur!=null)cur.Body=string.Join("\n",body);
            return result;
        }
        public static List<Chapter> Parse(string path){
            var parts=Parts(path).Where(p=>p.Lines.Length>0).ToList();
            if(parts.Count==0)throw new InvalidDataException("没有可读取的文字。请检查文件是否为扫描版、加密版或空文件。");
            // NCX and EPUB 3 anchors provide explicit boundaries, including interludes.
            var mapped=parts.Where(p=>p.Mapped).ToList();
            if(mapped.Count>=2){
                var numbered=mapped.Where(p=>Number(p.Heading)>0).ToList();
                bool hasIntro=numbered.Count<=30&&mapped.Any(p=>Number(p.Heading)==0&&p.Lines.Length>1&&p.Lines.Sum(x=>x.Length)>180);
                if(numbered.Count==0||hasIntro){
                    var contents=new List<Chapter>();var buf=new List<string>();string title=null;
                    foreach(var part in parts){
                        if(part.Mapped){
                            if(title!=null&&buf.Count>0)contents.Add(Section(contents.Count,title,buf));
                            buf.Clear();title=part.Heading;
                        }
                        if(title==null)continue;
                        var lines=part.Lines;
                        int skip=part.Mapped&&Regex.Replace(lines[0],@"\s+","")==Regex.Replace(title,@"\s+","")?1:0;
                        buf.AddRange(lines.Skip(skip));
                    }
                    if(title!=null&&buf.Count>0)contents.Add(Section(contents.Count,title,buf));
                    if(contents.Count>0)return contents;
                }
            }
            if(parts.Count==1&&parts[0].Heading==""){
                var txt=parts[0].Lines;
                var simple=new Regex(@"^(\d{1,5}|[一二三四五六七八九十百零〇]+)(?:\s+|[、．])(.{1,50})$");
                if(!txt.Any(x=>Number(x)>0)){
                    var indices=Enumerable.Range(0,txt.Length).Where(i=>simple.IsMatch(txt[i])).ToList();
                    if(indices.Count>=2&&indices.Select(i=>Num(simple.Match(txt[i]).Groups[1].Value)).SequenceEqual(Enumerable.Range(1,indices.Count))){
                        var matching=new List<Chapter>();
                        for(int i=0;i<indices.Count;i++){
                            int pos=indices[i],end=i+1<indices.Count?indices[i+1]:txt.Length;
                            matching.Add(new Chapter{N=i+1,Title=txt[pos],Body=string.Join("\n",txt,pos+1,end-pos-1)});
                        }
                        if(matching.All(x=>x.Body.Length>0))return matching;
                    }
                }
            }
            var chapters=Numbered(parts);
            if(chapters.Count>0&&chapters.Any(c=>c.Body.Length>0)){
                if(parts.Count==1&&parts[0].Heading==""){
                    foreach(var c in chapters){
                        if(!Regex.IsMatch(c.Title,@"^第\s*"+Digits+@"\s*[章回节篇]$"))continue;
                        int cut=c.Body.IndexOf('\n');
                        if(cut>0&&cut<=28&&!Regex.IsMatch(c.Body.Substring(0,cut),@"[，。；！？“”…、：,.!]")){
                            c.Title+=" "+c.Body.Substring(0,cut);c.Body=c.Body.Substring(cut+1);
                        }
                    }
                }
                return chapters;
            }
            // Non-numbered documents are navigable by section, without inventing original chapter numbers.
            var sections=new List<Chapter>();
            if(parts.Count==1&&parts[0].Heading==""){
                var lines=parts[0].Lines;int length=0;var paragraph=new List<string>();
                bool structural=lines.Any(x=>Regex.IsMatch(x,@"^#{1,4}\s+\S|^【[^】]{1,40}】$|^第[一二三四五六七八九十百\d]+卷"));
                string title="";
                foreach(string s in lines){
                    bool heading=structural&&Regex.IsMatch(s,@"^#{1,4}\s+\S|^【[^】]{1,40}】$|^第[一二三四五六七八九十百\d]+卷");
                    if(heading||length>=14000){
                        if(paragraph.Count!=0)sections.Add(Section(sections.Count,title,paragraph));
                        title=heading?s.TrimStart('#',' '):"";paragraph.Clear();length=0;if(heading)continue;
                    }
                    for(int at=0;at<s.Length;at+=14000){
                        if(at>0){sections.Add(Section(sections.Count,title,paragraph));paragraph.Clear();length=0;title="";}
                        var piece=s.Substring(at,Math.Min(s.Length-at,14000));paragraph.Add(piece);length+=piece.Length;
                    }
                }
                if(paragraph.Count!=0)sections.Add(Section(sections.Count,title,paragraph));
            }else foreach(var part in parts){
                var contents=part.Lines.ToList();
                if(contents.Count>1&&part.Heading==contents[0])contents.RemoveAt(0);
                sections.Add(Section(sections.Count,part.Heading,contents));
            }
            if(sections.Count==0)throw new InvalidDataException("找不到正文段落。");
            return sections;
        }
        static Chapter Section(int index,string title,List<string> lines){
            return new Chapter{N=index+1,Title=string.IsNullOrWhiteSpace(title)?"分段 "+(index+1):title,Body=string.Join("\n",lines),IsSection=true};
        }
    }
}
