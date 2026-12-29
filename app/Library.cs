using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Shiye {
class Chapter {
    public int N; public string Title,Body; public bool IsSection;
    internal Chapter ForQuestion(){return (Chapter)MemberwiseClone();}
    [ScriptIgnore] byte[] grams;
    // Bloom prefilter for adjacent characters. Exact comparisons decide the hits.
    public bool MightContain(string word){
        if(word.Length<2)return true;
        if(grams==null){
            byte[] bits=new byte[2048];
            for(int i=1;i<Body.Length;i++){
                int hash=(Body[i-1]*1031+Body[i])&16383;
                bits[hash>>3]|=(byte)(1<<(hash&7));
            }
            grams=bits;
        }
        for(int j=1;j<word.Length;j++){
            int hash=(word[j-1]*1031+word[j])&16383;
            if((grams[hash>>3]&(1<<(hash&7)))==0)return false;
        }
        return true;
    }
}
class Mark { public int Index,Offset; public string Quote="",Note=""; public bool Highlight; }
class Fact {
    public string Name="",Kind="人物",Info="",Status="事实",Target="",Relation="";
    public int Source,Limit;
    public bool Confirmed; public string EdgeId;
    public string Key(){return Name+"|"+Kind+"|"+Source+"|"+Target+"|"+Relation+"|"+Info;}
}
class Turn { public int RelationStart; public List<string> EdgeIds=new List<string>(); public string Question,Answer,Scope; public int Limit; public List<int> References=new List<int>(); }
class Chat {public List<Turn> Turns=new List<Turn>(); }
class Book {
    public string Id,Name,Category="未分类",Extension,Last="";
    public int Current=1,Safe,Index,Count,ChatIndex;
    public int ResumeChar; public int ParserVersion; public bool Sections;
    public double Offset;
    public List<Mark> Marks=new List<Mark>();
    public List<Chat> Chats=new List<Chat>{new Chat()};
    public List<Fact> Facts=new List<Fact>();
    public Dictionary<string,int> Corrections=new Dictionary<string,int>();
    [ScriptIgnore] public List<Chapter> Chapters;
    [ScriptIgnore] public int Valid;
    public void Check(){
        var seen=new HashSet<int>(); Valid=0;
        for(int i=0;i<Chapters.Count;i++){
            var ch=Chapters[i]; string key=i.ToString();
            if(Corrections.ContainsKey(key))ch.N=Corrections[key];
            if(!seen.Add(ch.N))Valid=Math.Min(Valid,Math.Max(0,ch.N-1));
            if(i==Valid&&ch.N==i+1&&!string.IsNullOrWhiteSpace(ch.Body))Valid++;
        }
        Index=Math.Max(0,Math.Min(Chapters.Count-1,Index));
        Safe=Math.Min(Safe,Valid);
    }
    public void Advance(int to,bool continuous){
        if(continuous&&to==Index+1&&to==Current&&to<=Valid&&Safe>=Current-1){
            Safe=Current;Current=to+1;
        }
        Index=to; Offset=0;ResumeChar=0;
    }
    public void SetProgress(int n,bool finished){
        if(n<1||n>Valid)throw new Exception("章节编号尚未校对，无法更新到这里。");
        Current=n; Safe=finished?n:n-1;
    }
    public IEnumerable<Chapter> Allowed(int end){
        if(end<0||end>Valid)throw new Exception("超出已核实的章节范围。");
        return Chapters.Take(end);
    }
}
class Preferences {
    public string Provider="",Url="",Model="",Font="Microsoft YaHei",Paper="#F3F6F8";
    public bool Paged,Stream=true,ShowUnreadTitles=true;
    public int Size=21,Spacing=0,Margin=62,Line=18;
}
static class Json {
    static JavaScriptSerializer Codec(){return new JavaScriptSerializer{MaxJsonLength=100000000};}
    public static object ReadObject(string raw){return Codec().DeserializeObject(raw);}
    public static string Pack(object o){return Codec().Serialize(o);}
    public static T Unpack<T>(string s){return Codec().Deserialize<T>(s);}
}
// Only a fixed set of statements is used. All values are bound as UTF-16.
class Db:IDisposable {
    const string D="winsqlite3.dll"; IntPtr db;
    [DllImport(D,CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int sqlite3_open16(string file,out IntPtr db);
    [DllImport(D)] static extern int sqlite3_close(IntPtr db);
    [DllImport(D)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
    [DllImport(D,CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int bytes,out IntPtr stmt,IntPtr tail);
    [DllImport(D,CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int sqlite3_bind_text16(IntPtr stmt,int index,string value,int len,IntPtr copy);
    [DllImport(D)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(D)] static extern IntPtr sqlite3_column_text16(IntPtr stmt,int i);
    [DllImport(D)] static extern int sqlite3_finalize(IntPtr stmt);
    void Check(int n){if(n!=0)throw new IOException("SQLite "+Marshal.PtrToStringUni(sqlite3_errmsg16(db)));}
    public Db(string file){
        Check(sqlite3_open16(file,out db));
        Run("create table if not exists records(id text primary key, value text not null)");
        var v=Get("schema");if(v==null)Put("schema","1");else if(v!="1")throw new IOException("此数据版本需要新版程序。");
    }
    public List<string> Run(string sql,params string[] values){
        lock(this){
            IntPtr st; Check(sqlite3_prepare16_v2(db,sql,-1,out st,IntPtr.Zero));
            try{
                for(int i=0;i<values.Length;i++)Check(sqlite3_bind_text16(st,i+1,values[i],-1,new IntPtr(-1)));
                var result=new List<string>();int n;
                while((n=sqlite3_step(st))==100)result.Add(Marshal.PtrToStringUni(sqlite3_column_text16(st,0)));
                if(n!=101)Check(n);return result;
            }finally{sqlite3_finalize(st);}
        }
    }
    public void Put(string id,string value){Run("insert or replace into records(id,value) values(?,?)",id,value);}
    public string Get(string id){return Run("select value from records where id=?",id).FirstOrDefault();}
    public void Dispose(){lock(this){if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}}}
}
class Library:IDisposable {
    public string Root,Files; public Db DB; public Preferences Pref;
    public List<Book> Books=new List<Book>(); public string Secret="";
    public Library(string root){
        Root=root; Files=Path.Combine(root,"books");Directory.CreateDirectory(Files);
        DB=new Db(Path.Combine(root,"reader.db"));
        Pref=Json.Unpack<Preferences>(DB.Get("settings")??"{}");
        foreach(var s in DB.Run("select value from records where id like 'book:%'")){
            var b=Json.Unpack<Book>(s);
            if(!System.Text.RegularExpressions.Regex.IsMatch(b.Id,"^[a-f0-9]{64}$")||!(b.Extension==".epub"||b.Extension==".txt")||!File.Exists(Source(b)))throw new IOException("书籍资料不完整。");
            Books.Add(b);
        }
        try{
            var encrypted=File.ReadAllBytes(Path.Combine(root,"local.key"));
            string[] pair=Json.Unpack<string[]>(Encoding.UTF8.GetString(ProtectedData.Unprotect(encrypted,null,DataProtectionScope.CurrentUser)));
            if(pair[0]==Pref.Url)Secret=pair[1];
        }catch{}
    }
    public void SaveSettings(){DB.Put("settings",Json.Pack(Pref));}
    public void Key(string key){
        var path=Path.Combine(Root,"local.key");
        if(key.Length==0)File.Delete(path);
        else File.WriteAllBytes(path,ProtectedData.Protect(Encoding.UTF8.GetBytes(Json.Pack(new[]{Pref.Url,key})),null,DataProtectionScope.CurrentUser));
        Secret=key;
    }
    public string Source(Book b){return Path.Combine(Files,b.Id+b.Extension);}
    public void Save(Book b){DB.Put("book:"+b.Id,Json.Pack(b));}
    public void Open(Book b){
        if(b.Chapters==null){
            string cached=DB.Get("text:"+b.Id);
            b.Chapters=cached==null?Parser.Parse(Source(b)):Json.Unpack<List<Chapter>>(cached);
            if(b.ParserVersion<2&&cached!=null){
                // Restore missing subtitles in place. Keep stable indices, chapter text and mark offsets.
                List<Chapter> parsed;
                try{parsed=Parser.Parse(Source(b));}catch{b.Check();return;}
                if(b.Safe==0&&b.Chapters[0].Body.Length==0&&b.Marks.Count==0&&b.Facts.Count==0&&b.Chats.All(c=>c.Turns.Count==0)&&b.Corrections.Count==0&&parsed[0].IsSection){
                    var old=b.Chapters[b.Index];
                    DB.Put("prior:"+b.Id,cached);
                    b.Chapters=parsed;b.Count=parsed.Count;b.Sections=true;
                    b.Index=Math.Max(0,parsed.FindIndex(c=>c.Title==old.Title));
                    b.Offset=0;b.ResumeChar=0;
                }
                if(parsed.Count==b.Chapters.Count&&parsed.Select(x=>x.N).SequenceEqual(b.Chapters.Select(x=>x.N))){
                    for(int i=0;i<parsed.Count;i++){
                        var old=b.Chapters[i];var fresh=parsed[i];
                        if(fresh.Title.Length>old.Title.Length&&fresh.Title.StartsWith(old.Title,StringComparison.Ordinal))old.Title=fresh.Title;
                    }
                    DB.Put("text:"+b.Id,Json.Pack(b.Chapters));b.ParserVersion=2;
                }else{
                    var titles=parsed.GroupBy(x=>x.N).Where(x=>x.Count()==1).ToDictionary(x=>x.Key,x=>x.First());
                    foreach(var old in b.Chapters){
                        Chapter fresh;
                        if(titles.TryGetValue(old.N,out fresh)&&fresh.Title.Length>old.Title.Length&&fresh.Title.StartsWith(old.Title,StringComparison.Ordinal)&&old.Body.StartsWith(fresh.Title.Substring(old.Title.Length).Trim()+"\n",StringComparison.Ordinal))old.Title=fresh.Title;
                    }
                    DB.Put("text:"+b.Id,Json.Pack(b.Chapters));b.ParserVersion=2;
                }
                Save(b);
            }
            b.Check();
        }
    }
    static string Digest(string f){using(var s=File.OpenRead(f))using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(s)).Replace("-","").ToLowerInvariant();}
    public Book Import(string file,string title=null,int current=1,int safe=0,string archive=null){
        string id=Digest(file);var match=Books.Find(b=>b.Id==id);if(match!=null)return match;
        var book=new Book{Id=id,Extension=Path.GetExtension(file).ToLowerInvariant(),Name=title??Path.GetFileNameWithoutExtension(file)};
        if(book.Extension!=".txt"&&book.Extension!=".epub")throw new IOException("仅支持 EPUB 和 TXT。");
        string baseName=book.Name;int suffix=2;
        while(Books.Any(b=>b.Name==book.Name))book.Name=baseName+" ("+(suffix++)+")";
        book.Chapters=Parser.Parse(file);book.Count=book.Chapters.Count;book.Sections=book.Chapters[0].IsSection;book.ParserVersion=2;book.Check();
        book.Current=Math.Max(1,current);book.Safe=Math.Max(0,Math.Min(book.Valid,Math.Min(current,safe)));
        book.Index=Math.Max(0,book.Chapters.FindIndex(c=>c.N==book.Current));
        if(!File.Exists(Source(book)))File.Copy(file,Source(book));
        if(Digest(Source(book))!=id)throw new IOException("原文校验失败，请检查已有副本。");
        if(archive!=null&&Directory.Exists(archive))foreach(var f in Directory.GetFiles(archive,"*",SearchOption.AllDirectories)){
            var dest=Path.Combine(Files,id+".archive",f.Substring(archive.Length+1));Directory.CreateDirectory(Path.GetDirectoryName(dest));if(!File.Exists(dest))File.Copy(f,dest);
        }
        lock(DB){
            DB.Run("begin");
            try{DB.Put("text:"+id,Json.Pack(book.Chapters));Save(book);DB.Run("commit");}
            catch{DB.Run("rollback");throw;}
        }
        Books.Add(book);return book;
    }
    public string Migrate(string folder){
        var errors=new List<string>();
        foreach(string d in Directory.GetDirectories(folder,"novel-*")){
            var dir=Path.Combine(d,"novel");if(!Directory.Exists(dir))continue;
            var files=Directory.GetFiles(dir).Where(x=>new[]{".txt",".epub"}.Contains(Path.GetExtension(x).ToLowerInvariant())).ToArray();
            if(files.Length==0)continue;
            try{
                if(files.Length!=1)throw new Exception("多个版本，请分别导入。");
                var path=Path.Combine(d,"reading_progress.json");
                var p=File.Exists(path)?Json.Unpack<Dictionary<string,object>>(File.ReadAllText(path)):null;
                Import(files[0],p==null?Path.GetFileName(d).Substring(6):p["book"].ToString(),p==null?1:Convert.ToInt32(p["current_chapter"]),p==null?0:Convert.ToInt32(p["spoiler_safe_through_chapter"]),Path.Combine(d,"archive"));
            }catch(Exception ex){errors.Add(Path.GetFileName(d)+"  "+ex.Message);}
        }
        return string.Join("\n",errors);
    }
    public void Backup(string file){
        lock(DB)using(var z=ZipFile.Open(file,ZipArchiveMode.Create)){
            using(var src=new FileStream(Path.Combine(Root,"reader.db"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))using(var dst=z.CreateEntry("reader.db").Open())src.CopyTo(dst);
            foreach(var path in Directory.GetFiles(Files,"*",SearchOption.AllDirectories))z.CreateEntryFromFile(path,path.Substring(Root.Length+1).Replace('\\','/'));
        }
    }
    public static void Restore(string file,string stage){
        if(Directory.Exists(stage))throw new IOException("恢复目标已存在。");
        Directory.CreateDirectory(stage);
        using(var z=ZipFile.OpenRead(file)){
            if(z.GetEntry("reader.db")==null)throw new IOException("不是拾页备份。");
            foreach(var e in z.Entries){
                if(e.FullName!="reader.db"&&!e.FullName.StartsWith("books/",StringComparison.Ordinal))throw new IOException("备份包含未知内容。");
                string path=Path.GetFullPath(Path.Combine(stage,e.FullName));
                if(!path.StartsWith(Path.GetFullPath(stage)+"\\",StringComparison.OrdinalIgnoreCase)||e.FullName.Contains(":")||e.FullName.Contains(".."))throw new IOException("路径异常。");
                Directory.CreateDirectory(Path.GetDirectoryName(path));e.ExtractToFile(path);
            }
        }
        using(var lib=new Library(stage)){
            if(lib.DB.Run("pragma integrity_check").First()!="ok")throw new IOException("备份损坏。");
            foreach(var b in lib.Books){if(Digest(lib.Source(b))!=b.Id)throw new IOException("原文校验失败。");lib.Open(b);}
        }
    }
    public void Dispose(){DB.Dispose();}
}
}
