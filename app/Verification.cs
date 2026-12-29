using System;
using System.Text;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shiye {
partial class Desk {
    static void Verify(bool ok,string message){if(!ok)throw new Exception(message);}
    static void CheckRun(){
        string dir=Path.Combine(Path.GetTempPath(),"ShiyeTest-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        string report=Path.Combine(home,"checks.txt");var log=new List<string>();
        try{
            using(var l=new Library(Path.Combine(dir,"data"))){
                string path=Path.Combine(dir,"灯塔.txt");
                File.WriteAllText(path,"第1章 风雨\n林舟在码头遇见叶青。\n第一条线索是灯塔。\n第2章 归航\n选择这一句。\n同章隐藏内容。\n第3章 雪\n未来隐藏内容。");
                var b=l.Import(path,"灯塔",2,1);
                Verify(b.Valid==3&&l.Import(path)==b,"import");
                string other=Path.Combine(dir,"other.txt");File.WriteAllText(other,"第一章 旧船\n另一本书的私有信息。");
                Verify(l.Import(other,"灯塔")!=b,"version");
                b.Facts.Add(new Fact{Confirmed=true,Limit=3,Source=1,Name="林舟",Info="未来档案"});
                b.Chats[0].Turns.Add(new Turn{Question="未来提问",Answer="未来回答",Limit=3});
                var refs=new HashSet<int>();
                Verify(Assistant.Search(b,1,new[]{"隐藏内容"},refs).Count==0,"search scope");
                Verify(Assistant.History(b,b.Chats[0],1)=="","history");
                b.Advance(2,false);Verify(b.Safe==1,"jump");b.Advance(1,false);b.Advance(2,true);Verify(b.Safe==2,"advance");b.SetProgress(2,false);b.Index=1;
                log.Add("PASS  TXT, independent versions, jump, advance, rollback, search and history");
                var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
                l.Pref.Url="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+"/v1";l.Pref.Model="mock";l.SaveSettings();
                var requests=new List<string>();Result graph;
                var server=Task.Run(()=>{
                    for(int i=0;i<7;i++)using(var peer=listener.AcceptTcpClient())using(var stream=peer.GetStream()){
                        int length=0;var header=new StringBuilder();int ch;
                        while((ch=stream.ReadByte())>=0){header.Append((char)ch);if(header.ToString().EndsWith("\r\n\r\n"))break;}
                        foreach(string ln in header.ToString().Split('\n'))if(ln.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))length=int.Parse(ln.Split(':')[1]);
                        if(header.ToString().ToLower().Contains("100-continue")){var go=Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");stream.Write(go,0,go.Length);}
                        var buf=new byte[length];int offset=0;
                        while(offset<length){int count=stream.Read(buf,offset,length-offset);if(count<=0)break;offset+=count;}
                        requests.Add(Encoding.UTF8.GetString(buf));bool sse=i>0&&i!=4&&i!=6;
                        string msg=i==4?"选择":i==0?"林舟":"林舟遇见叶青。[第1章]\n@@@\n{\"Kind\":\"人物\",\"Name\":\"林舟\",\"Target\":\"叶青\",\"Relation\":\"遇见\",\"Source\":1,\"Status\":\"事实\",\"Info\":\"码头相遇\"}";
                        if(i==6)msg=Json.Pack(new{关系=new[]{new{主体="林舟",对象="叶青",章节="第一章",依据="码头相遇",关系="相遇",状态="事实"}}});
                        var part=new{content=msg};
                        var json=Json.Pack(new{choices=new[]{new{delta=part,message=part}},usage=new{total_tokens=92}});
                        var bytes=Encoding.UTF8.GetBytes(sse?"data: "+json+"\n\ndata: [DONE]\n\n":json);
                        var hdr=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: "+(sse?"text/event-stream":"application/json")+"\r\nContent-Length: "+bytes.Length+"\r\nConnection: close\r\n\r\n");
                        stream.Write(hdr,0,hdr.Length);stream.Write(bytes,0,bytes.Length);
                    }
                });
                try{
                    var engine=new Assistant(l);var ct=new CancellationTokenSource(15000);
                    var result=Task.Run(()=>engine.Ask(b,b.Chats[0],"林舟遇见谁？",1,0,"选择这一句。",2,ct.Token,s=>{})).GetAwaiter().GetResult();
                    Verify(result.Turn.References.SequenceEqual(new[]{1})&&result.Facts.Count==1&&!result.Facts[0].Confirmed,"parse");
                    foreach(var r in requests)foreach(string hidden in new[]{"同章隐藏内容","未来隐藏内容","未来提问","未来回答","未来档案","另一本书的私有信息"})Verify(!r.Contains(hidden),"unsafe "+hidden);
                    Verify(requests[1].Contains("选择这一句")&&requests[1].Contains("林舟在码头"),"no evidence");
                    b.Chats[0].Turns.Add(result.Turn);
                    var temp=Task.Run(()=>engine.Ask(b,b.Chats[0],"总结",3,1,"",0,ct.Token,s=>{})).GetAwaiter().GetResult();
                    Verify(b.Safe==1&&temp.Turn.Limit==3&&requests[2].Contains("未来隐藏内容"),"permission");
                    b.Chats[0].Turns.Add(temp.Turn);
                    var clean=Task.Run(()=>engine.Ask(b,b.Chats[0],"提取关系",1,1,"",0,ct.Token,s=>{})).GetAwaiter().GetResult();
                    Verify(!requests[3].Contains("未来隐藏内容")&&!requests[3].Contains("同章隐藏内容"),"single-use");
                    var fact=clean.Facts.First();fact.Confirmed=true;b.Facts.Add(fact);b.Chats[0].Turns.Add(clean.Turn);
                    var restricted=Task.Run(()=>engine.Ask(b,b.Chats[0],"林舟，选择这一句",2,0,"",0,ct.Token,s=>{},2,true)).GetAwaiter().GetResult();
                    Verify(!requests[4].Contains("林舟遇见谁")&&!requests[5].Contains("林舟在码头")&&requests[5].Contains("同章隐藏内容")&&!requests[5].Contains("未来隐藏内容")&&restricted.Turn.References.Count==0,"direct bounds");
                    graph=Task.Run(()=>engine.Ask(b,b.Chats[0],"关系提取",1,1,"",0,ct.Token,s=>{},1,false,true)).GetAwaiter().GetResult();
                    server.Wait();Verify(l.DB.Run("select value from records where id like 'log:%'").Count==7,"logs");
                    Verify(graph.Facts.Count==1&&graph.Turn.RelationStart==1&&!graph.Facts[0].Confirmed&&requests[6].Contains("林舟在码头")&&!requests[6].Contains("同章隐藏内容"),"graph transport");
                    log.Add("PASS  loopback structured relationship request, scoped evidence and pending result");
                    log.Add("PASS  direct range 2-2 excluded earlier and later evidence, rejected invalid reference");
                    log.Add("PASS  loopback chat, streaming, selection isolation, one-time scope, summary, references, candidate relation, usage");
                }finally{listener.Stop();}
                b.Marks.Add(new Mark{Index=0,Quote="林舟",Highlight=true,Note="test"});l.Save(b);
                string zip=Path.Combine(dir,"backup.zip");l.Backup(zip);
                using(var z=ZipFile.OpenRead(zip))Verify(!z.Entries.Any(e=>e.FullName.EndsWith(".key")),"key");
                Library.Restore(zip,Path.Combine(dir,"restored"));
                using(var restored=new Library(Path.Combine(dir,"restored"))){
                    var copy=restored.Books.Find(x=>x.Id==b.Id);restored.Open(copy);
                    Verify(copy.Marks.Count==1&&copy.Facts.Any(x=>x.Target=="叶青")&&copy.Chats[0].Turns.Count==4&&copy.Safe==1,"restore");
                }
                log.Add("PASS  backup, restore, persisted progress, marks, conversations, graph data");
                ParserChecks(dir,l,log);
                var desk=new Desk(l);desk.Width=1250;desk.Height=810;
                desk.ShowInTaskbar=false;desk.ShowActivated=false;desk.Opacity=0;desk.WindowStartupLocation=WindowStartupLocation.Manual;desk.Left=-8000;desk.Top=-8000;desk.Show();
                desk.UpdateLayout();
                desk.Shelf();desk.Snapshot("shelf");
                desk.book=b;desk.Reader();desk.ai.Visibility=Visibility.Visible;desk.Snapshot("reader");
                Verify(desk.prose.Document.Blocks.Count==2,"reading body");
                desk.Navigate(0,false);desk.Bookmark();desk.Navigate(1,false);desk.SavePosition();
                desk.UpdateLayout();
                desk.SelectTestDialog("原文预览",()=>desk.Preview(1,1,"林舟"));
                desk.SelectTestDialog("人物与势力",desk.Graph);
                desk.SelectTestDialog("阅读档案",desk.Archives);
                desk.SelectTestDialog("设置",desk.Settings);
                desk.SelectTestDialog("检索范围",desk.RangeDialog);
                desk.input.Text="test draft";desk.lib.Pref.Paper="#202825";desk.ApplyPalette();desk.UpdateLayout();
                Verify(night&&desk.input.Text=="test draft"&&desk.toc.Background==C(PanelBg)&&desk.ai.Background==C(Paper)&&desk.reading.Background==C(Surface),"global theme");
                desk.Snapshot("night");
                desk.toc.Visibility=Visibility.Visible;
                desk.SetRunning(true);desk.answer.Text="正在提取关系  第 1 / 1 批 · 第 1 章";
                desk.Snapshot("night-busy");desk.SetRunning(false);
                AttachFacts(b,graph);desk.Conversation.Turns.Add(graph.Turn);desk.RefreshChat();desk.UpdateLayout();
                var open=desk.turns.Children.OfType<System.Windows.Controls.WrapPanel>().SelectMany(row=>row.Children.OfType<System.Windows.Controls.Button>()).First(btn=>btn.Content.ToString()=="查看本次关系图");
                desk.SelectTestDialog("人物与势力",()=>open.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)),true);
                Verify(GraphRows(b,graph.Turn).Count==1&&!GraphRows(b,graph.Turn)[0].Confirmed,"preview changed pending fact");
                log.Add("PASS  Chinese relation container, scalar and chapter, busy night view, pending graph via chat button");
                var dense=new Turn{Limit=1,RelationStart=1};
                for(int j=0;j<119;j++){
                    string name="角色"+(j%27+1);
                    var item=new Fact{EdgeId=Guid.NewGuid().ToString("N"),Name=j%2==0?"林舟":name,Target=j%2==0?name:"林舟",
                        Relation=new[]{"相识","协助寻找失散多年的亲属","同行","委托送信","曾在码头见面"}[j%5],Info="模拟依据",Source=1,Limit=1,Confirmed=j%7==0};
                    dense.EdgeIds.Add(item.EdgeId);b.Facts.Add(item);
                }
                desk.SelectTestDialog("人物与势力",()=>desk.ShowGraph(dense),true);
                desk.lib.Pref.Paper="#E5EFDF";desk.ApplyPalette();desk.UpdateLayout();
                Verify(!night&&desk.reading.Background==C(Surface),"green theme");
                log.Add("PASS  theme changes, preserved draft, custom scope dialog");
                desk.SelectTestDialog("阅读进度",desk.Progress);
                desk.Close();
                log.Add("PASS  WPF shelf, reader, navigation, bookmark, citation preview, relationship graph, archive, settings, progress dialogs");
            }
            string project=Directory.GetParent(home.TrimEnd('\\')).FullName;
            if(Directory.Exists(Path.Combine(project,"tools"))){
                using(var real=new Library(Path.Combine(dir,"real"))){
                    string error=real.Migrate(project);Verify(error=="",error);
                    foreach(var b in real.Books){
                        Verify(b.Chapters[b.Index].Body.Length>0,"missing body");
                        log.Add(b.Name+" chapters="+b.Count+" current="+b.Current+" safe="+b.Safe+" validated="+b.Valid);
                        b.Chapters=null;real.Open(b);Verify(b.Chapters.Count==b.Count,"reopen");
                        var clock=System.Diagnostics.Stopwatch.StartNew();
                        var hit=new HashSet<int>();Assistant.Search(b,b.Safe,new[]{"林舟","剧情检索测试"},hit);
                        Verify(hit.All(x=>x<=b.Safe),"real scope");
                        log.Add("search "+clock.ElapsedMilliseconds+" ms, "+hit.Count+" source chapters");
                    }
                }
            }
            log.Add("PASS");
        }catch(Exception e){log.Add("FAIL "+e);Environment.ExitCode=1;}
        finally{
            File.WriteAllLines(report,log);
            if(Path.GetDirectoryName(dir)==Path.GetTempPath().TrimEnd('\\')&&Path.GetFileName(dir).StartsWith("ShiyeTest-"))Directory.Delete(dir,true);
        }
    }
    static void ParserChecks(string dir,Library lib,List<string> log){
        string path=Path.Combine(dir,"samples.txt");
        foreach(string sample in new[]{"第一回 风雨\n开场文字\n第二回 出行\n第二回的内容。","Chapter 1 Arrival\nFirst part\nChapter 2 Return\nSecond part","01. 月光\n内容\n02. 海岸\n内容","第１节 风\n第一段\n第２节 雨\n第二段"}){
            File.WriteAllText(path,sample.Replace("第二回的内容。","这里是正文。"));
            var list=Parser.Parse(path);Verify(list.Count==2&&list[1].N==2&&!list[0].IsSection,"format "+sample);
        }
        File.WriteAllText(path,"没有编号的文字也要可以阅读。",Encoding.GetEncoding("GB18030"));
        var untitled=Parser.Parse(path);Verify(untitled.Count==1&&untitled[0].IsSection&&untitled[0].Body.Contains("编号"),"fallback");
        File.WriteAllText(path,"# 起点\n内容甲\n# 终点\n内容乙");
        Verify(Parser.Parse(path).Count==2,"markdown headings");
        File.WriteAllText(path,"01 风雨\n第一段。\n02 晴天\n第二段。");
        Verify(Parser.Parse(path).Count==2,"number with space");
        File.WriteAllText(path,"第一章\n林中\n这是正文。\n第二章\n城外\n这是下一段。");
        Verify(Parser.Parse(path)[0].Title=="第一章 林中","two-line TXT chapter");
        string ep=Path.Combine(dir,"split.epub");
        using(var z=ZipFile.Open(ep,ZipArchiveMode.Create)){
            Action<string,string> put=(file,s)=>{using(var sw=new StreamWriter(z.CreateEntry(file).Open()))sw.Write(s);};
            put("META-INF/container.xml","<container><rootfile full-path='book.opf'/></container>");
            put("book.opf","<package><manifest><item id='a' href='a.html'/><item id='b' href='b.html'/></manifest><spine><itemref idref='a'/><itemref idref='b'/></spine></package>");
            put("a.html","<h2>第一章<br/><b>风雨</b></h2><p>正文甲</p>");
            put("b.html","<h2>第二章<br/>归航</h2><p>正文乙</p>");
        }
        var split=lib.Import(ep);Verify(split.Chapters[0].Title=="第一章 风雨"&&split.Chapters[0].Body=="正文甲","split title");
        split.ParserVersion=0;split.Chapters[0].Title="第一章";split.Chapters[0].Body="风雨\n正文甲";
        lib.DB.Put("text:"+split.Id,Json.Pack(split.Chapters));split.Chapters=null;lib.Open(split);
        Verify(split.Chapters[0].Title=="第一章 风雨","cached title");
        string epub=Path.Combine(dir,"nav.epub");
        using(var z=ZipFile.Open(epub,ZipArchiveMode.Create)){
            Action<string,string> put=(file,s)=>{using(var sw=new StreamWriter(z.CreateEntry(file).Open()))sw.Write(s);};
            put("META-INF/container.xml","<container><rootfile full-path='book.opf'/></container>");
            put("book.opf","<package><manifest><item id='a' href='a.html'/><item id='nav' href='nav.xhtml' properties='nav'/></manifest><spine><itemref idref='a'/></spine></package>");
            put("nav.xhtml","<html><nav><a href='a.html#x'>晨</a><a href='a.html#y'>夜</a></nav></html>");
            put("a.html","<p id='x'>正文甲</p><p id='y'>正文乙</p>");
        }
        var parts=Parser.Parse(epub);Verify(parts.Count==2&&parts[0].IsSection&&parts[1].Title=="夜"&&parts[0].Body=="正文甲","EPUB nav");
        log.Add("PASS  numbered TXT formats, GB18030 text, title-only, EPUB anchor navigation, split and cached titles");
    }
    void SelectTestDialog(string name,Action open,bool captureGraph=false){
        bool seen=false;
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
            var modal=OwnedWindows.Cast<Window>().First();
            seen=modal.Title.Contains(name);
            if(captureGraph){
                var content=(FrameworkElement)modal.Content;content.UpdateLayout();
                var bmp=new RenderTargetBitmap((int)content.ActualWidth,(int)content.ActualHeight,96,96,PixelFormats.Pbgra32);
                bmp.Render(content);
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
                using(var dest=File.Create(Path.Combine(home,"test-graph.png")))png.Save(dest);
            }
            modal.Close();
        }));
        open();Verify(seen,"Dialog not shown: "+name);
    }
    void Snapshot(string id){
        var element=(FrameworkElement)Content;
        element.Measure(new Size(1250,810));element.Arrange(new Rect(0,0,1250,810));element.UpdateLayout();
        var bmp=new RenderTargetBitmap(1250,810,96,96,PixelFormats.Pbgra32);bmp.Render(element);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(Path.Combine(home,"test-"+id+".png")))encoder.Save(f);
    }
}
}
