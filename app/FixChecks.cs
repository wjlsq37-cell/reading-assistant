using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Shiye {
partial class Desk {
    static void DenseGraphChecks(){
        var stress=new Book{Safe=6,Valid=6};
        for(int i=0;i<119;i++){
            string who="关联方"+(i%27+1);
            stress.Facts.Add(new Fact{Name=i%2==0?"主角":who,Target=i%2==0?who:"主角",
                Relation="测试较长的关系名称以确认文字不会重叠"+i,Source=i%6+1,Limit=6,Info="仅供自动化布局检查"});
        }
        var rows=GraphRows(stress,null);var peers=Neighbours(rows,"主角");
        Verify(rows.Count==119&&peers.Count==27&&peers.Sum(g=>g.Rows.Count)==119,"retain all dense relations");
        Verify(Network(rows,null,0).First()=="主角","automatic center");
        foreach(int w in new[]{590,630,720,900,1350}){
            foreach(int h in new[]{245,338,440,550,700,880}){
                int capacity=GraphCapacity(h);
                for(int count=1;count<=capacity;count++){
                    var rects=new List<Rect>();
                    for(int i=-1;i<count;i++){
                        var r=NodeSlot(w,h,i,count);
                        Verify(r.X>=0&&r.Y>=0&&r.Right<=w&&r.Bottom<=h&&!rects.Any(old=>old.IntersectsWith(r)),"node overlap");
                        rects.Add(r);
                    }
                }
            }
        }
    }
    static void BackgroundChecks(Desk desk,Book b){
        var listener=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);
        listener.Start();var oldUrl=desk.lib.Pref.Url;var oldModel=desk.lib.Pref.Model;
        var release=new ManualResetEventSlim(false);string payload="";
        var server=Task.Run(()=>{
            using(var peer=listener.AcceptTcpClient())using(var stream=peer.GetStream()){
                stream.ReadTimeout=5000;
                var header=new System.Text.StringBuilder();int ch,length=0;
                while((ch=stream.ReadByte())>=0){
                    header.Append((char)ch);
                    if(header.ToString().EndsWith("\r\n\r\n"))break;
                }
                foreach(string line in header.ToString().Split('\n'))
                    if(line.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))length=int.Parse(line.Split(':')[1]);
                if(header.ToString().ToLower().Contains("100-continue")){
                    var go=System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");stream.Write(go,0,go.Length);
                }
                byte[] buffer=new byte[length];int offset=0;
                while(offset<length){int n=stream.Read(buffer,offset,length-offset);if(n==0)break;offset+=n;}
                payload=System.Text.Encoding.UTF8.GetString(buffer);
                release.Wait(5000);
                string raw=Json.Pack(new{choices=new[]{new{message=new{content="{\"relations\":[]}"}}}});
                var bytes=System.Text.Encoding.UTF8.GetBytes(raw);
                var headers=System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: "+bytes.Length+"\r\nConnection: close\r\n\r\n");
                stream.Write(headers,0,headers.Length);stream.Write(bytes,0,bytes.Length);
            }
        });
        try{
            var original=desk.Conversation;
            desk.lib.Pref.Url="http://127.0.0.1:"+((System.Net.IPEndPoint)listener.LocalEndpoint).Port+"/v1";
            desk.lib.Pref.Model="mock";
            desk.first=desk.last=1;desk.extractRelations=true;desk.input.Text="模拟关系提取";
            var prior=SynchronizationContext.Current;
            try{SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(desk.Dispatcher));desk.Submit();}
            finally{SynchronizationContext.SetSynchronizationContext(prior);}
            Verify(desk.Running&&!desk.busy&&desk.toc.IsEnabled&&desk.toc.IsHitTestVisible&&desk.reading.IsEnabled&&desk.toolbar.IsEnabled,"reading lock");
            desk.Navigate(1,true);desk.Navigate(2,true);desk.Bookmark();
            Verify(b.Index==2&&b.Safe==2&&b.Marks.Any(m=>m.Index==2),"navigate during AI");
            desk.Flip(desk.ai);desk.Flip(desk.ai);desk.ApplyPalette();
            desk.Shelf();
            var other=new Book{Name="另一本测试书",Id=new string('1',64),Extension=".txt",Valid=1,Safe=1,Count=1,
                Chapters=new List<Chapter>{new Chapter{N=1,Title="第1章 测试",Body="其他书正文"}}};
            desk.book=other;desk.Reader();desk.input.Text="另一本书的新草稿";
            release.Set();
            var frame=new System.Windows.Threading.DispatcherFrame();
            var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(35)};
            var watch=System.Diagnostics.Stopwatch.StartNew();
            timer.Tick+=(s,e)=>{if(!desk.Running||watch.ElapsedMilliseconds>10000)frame.Continue=false;};
            timer.Start();System.Windows.Threading.Dispatcher.PushFrame(frame);timer.Stop();
            Verify(!desk.Running&&server.Wait(1000),"background did not finish");
            Verify(desk.book==other&&desk.input.Text=="另一本书的新草稿"&&desk.Conversation.Turns.Count==0,"changed other chat");
            Verify(original.Turns.Last().Limit==1&&original.Turns.Last().Answer.Contains("未找到")&&!payload.Contains("乙拜丙为师")&&!payload.Contains("未授权内容"),"range changed during AI");
            var saved=Json.Unpack<Book>(desk.lib.DB.Get("book:"+b.Id));
            Verify(saved.Index==2&&saved.Marks.Any(m=>m.Index==2)&&saved.Chats[0].Turns.Count==original.Turns.Count,"stale book overwrite");
            desk.book=b;desk.Reader();
        }finally{
            release.Set();listener.Stop();
            desk.lib.Pref.Url=oldUrl;desk.lib.Pref.Model=oldModel;
        }
    }
    static void VerifyFix(){
        string dir=Path.Combine(Path.GetTempPath(),"ShiyeFix-"+Guid.NewGuid().ToString("N"));
        var report=new List<string>();
        try{
            Directory.CreateDirectory(dir);
            Verify(Json.Unpack<Preferences>("{\"Stream\":true}").ShowUnreadTitles,"legacy settings");
            var b=new Book{Name="测试",Count=3,Current=1,Index=0,Safe=1,Chapters=new List<Chapter>{
                new Chapter{N=1,Title="第一章 码头",Body="甲遇见乙。"+new string('雨',13995)},
                new Chapter{N=2,Title="第二章 灯塔",Body="乙拜丙为师。"+new string('水',700)},
                new Chapter{N=3,Title="第三章 夜航",Body="未授权内容。"}}};
            b.Check();
            string edge="{\"Name\":\"甲\",\"Target\":\"乙\",\"Relation\":\"遇见\",\"Info\":\"码头相遇\",\"Source\":1,\"Confirmed\":true}";
            string json="{\n\"relations\":[\n"+edge+",\n"+edge+"\n]}";
            var allowed=new HashSet<int>{1};
            var clean=RelationScan.Parse("答复\n@@@\n"+edge,allowed,1);
            Verify(clean.Edges.Count==1&&!clean.Edges[0].Confirmed,"legacy relation");
            var localized=RelationScan.Parse("[{\"主体\":\"甲\",\"对象\":\"乙\",\"关系\":\"遇见\",\"依据\":\"甲遇见乙\",\"章节\":\"第一章\"}]",allowed,1);
            Verify(localized.Edges.Count==1&&localized.Edges[0].Relation=="遇见"&&localized.Edges[0].Source==1,"alternate fields");
            var wrapped=RelationScan.Parse("{\"关系\":[{\"主体\":\"甲\",\"对象\":\"乙\",\"关系\":\"遇见\",\"依据\":\"甲遇见乙\",\"章节\":\"第一章\"}]}",allowed,1);
            Verify(wrapped.Edges.Count==1&&wrapped.Invalid==0,"Chinese relation wrapper and scalar");
            Verify(RelationScan.Parse("{\"关系\":\"遇见\"}",allowed,1).Edges.Count==0,"incomplete relation rejected");
            Verify(RelationScan.Parse(edge,new HashSet<int>{2},2).Outside==1,"batch boundary");
            Verify(RelationScan.Parse("{\"relations\":[]}",allowed,1).ListSeen,"empty response");
            Verify(RelationScan.Parse("bad",allowed,1).Invalid==1,"malformed response");
            var empty=RelationScan.Run(b,1,1,"空结果",CancellationToken.None,s=>{},(body,token)=>Task.FromResult("[]")).GetAwaiter().GetResult();
            Verify(empty.Facts.Count==0&&empty.Turn.Answer.Contains("未找到"),"explained empty result");
            int calls=0;bool safe=true;
            var result=RelationScan.Run(b,1,2,"测试",CancellationToken.None,s=>{},(body,token)=>{
                safe=safe&&!body.Contains("未授权内容");
                if(++calls==2)throw new IOException("HTTP 429");
                return Task.FromResult("~~~json\n"+json+"\n~~~");
            }).GetAwaiter().GetResult();
            Verify(calls==2&&safe&&result.Facts.Count==1&&result.Turn.Answer.Contains("HTTP 429"),"partial batch");
            AttachFacts(b,result);
            Verify(GraphRows(b,null).Count==0&&GraphRows(b,result.Turn).Count==1&&!b.Facts[0].Confirmed,"temporary graph");
            b.Safe=2;
            Verify(GraphRows(b,null).Count==1&&GraphRows(b,Json.Unpack<Turn>(Json.Pack(result.Turn))).Count==1,"pending graph");
            b.Safe=1;
            using(var cancel=new CancellationTokenSource()){
                var stopped=RelationScan.Run(b,1,2,"停止",cancel.Token,s=>{},(body,token)=>{
                    cancel.Cancel();return Task.FromResult(json);
                }).GetAwaiter().GetResult();
                Verify(stopped.Facts.Count==1&&stopped.Turn.Answer.Contains("已停止"),"cancelled batch");
            }
            report.Add("PASS  relation formats, partial failure, cancellation, duplicate, pending graph, scope");
            using(var libTest=new Library(Path.Combine(dir,"test"))){
                b.Id=new string('0',64);b.Extension=".txt";b.Chapters[0].Body="甲遇见乙。";
                File.WriteAllText(libTest.Source(b),"第一章 码头\n甲遇见乙。");
                libTest.Books.Add(b);
                var desk=new Desk(libTest);
                desk.Width=1250;desk.Height=810;desk.ShowInTaskbar=false;desk.ShowActivated=false;desk.Opacity=0;
                desk.WindowStartupLocation=WindowStartupLocation.Manual;desk.Left=-8000;desk.Top=-8000;
                desk.Show();desk.book=b;desk.Reader();desk.UpdateLayout();
                Verify(desk.chapters.Items.Count==3&&desk.chapters.Items[2].ToString().Contains("夜航")&&b.Safe==1,"all titles");
                desk.revealTitles.IsChecked=false;
                desk.revealTitles.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Verify(!Json.Unpack<Preferences>(libTest.DB.Get("settings")).ShowUnreadTitles,"saved title option");
                libTest.Pref.Paper="#202825";desk.ApplyPalette();desk.toc.Visibility=Visibility.Visible;
                desk.SetRunning(true);desk.UpdateLayout();
                Verify(!desk.chapters.Items[2].ToString().Contains("夜航")&&desk.revealTitles.IsChecked==false,"retained hidden titles");
                desk.chapters.ApplyTemplate();
                var surface=desk.chapters.Template.FindName("ChapterSurface",desk.chapters) as Border;
                Verify(night&&desk.chapters.IsEnabled&&surface!=null&&surface.Background==C(PanelBg),"night list during AI");
                desk.SetRunning(false);
                desk.SelectTestDialog("人物与势力",()=>desk.ShowGraph(result.Turn));
                Verify(desk.toc.IsHitTestVisible&&desk.chapters.IsEnabled&&b.Safe==1,"restored list");
                DenseGraphChecks();
                BackgroundChecks(desk,b);
                report.Add("PASS  119 relationships, 27 peers, 270 layouts, delayed HTTP, navigation, bookmarks, switching books and scope");
                desk.Close();
            }
            report.Add("PASS  WPF night directory, AI busy state, title visibility and saved settings");
            report.Add("PASS");
        }catch(Exception e){report.Add("FAIL "+e);Environment.ExitCode=1;}
        finally{
            File.WriteAllLines(Path.Combine(home,"fix-checks.txt"),report);
            try{Directory.Delete(dir,true);}catch(IOException){}
        }
    }
}
}
