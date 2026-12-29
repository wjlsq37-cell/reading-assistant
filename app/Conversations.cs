using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Threading;
using System.Threading.Tasks;

namespace Shiye {
partial class Desk {
    TextBox input; TextBlock scope,attached,answer; StackPanel turns; ScrollViewer transcript; ComboBox sessions;
    Button send;string selected="";int selectionChapter,once,first,last,from,to;bool fullScan,extractRelations;bool updating;
    Chat Conversation{get{return book.Chats[book.ChatIndex];}}
    void RequestStop(){
        if(Running&&(InThread(pending)||Yes("正在处理另一对话的请求，确定停止吗？")))Stop();
    }
    void Stop(){if(cancellation!=null)cancellation.Cancel();}
    void ResetQuestion(){
        selected="";selectionChapter=once=first=last=from=to=0;fullScan=extractRelations=false;
        if(attached!=null)attached.Text="";
    }
    void SelectForAI(string op){
        if(busy)return;
        if(book.Index>=book.Valid||book.Index>=book.Safe&&Current.N!=book.Current){Alert("请选择进度以内的章节。");return;}
        selected=Selection();if(selected=="")return;
        extractRelations=false;selectionChapter=Current.N;first=last=0;if(once!=to)once=0;UpdateScope();
        if(!ai.IsVisible)Flip(ai);attached.Text="选文  "+Short(selected,55);
        input.Text=op=="自由提问"?"":op+"，说明前因与依据。";input.Focus();
    }
    void SetRange(string action){
        if(busy)return;
        bool changing=action=="关系提取"&&extractRelations;
        var begin=Field((changing?first:Math.Max(1,book.Safe-4)).ToString());var end=Field((changing?last:Math.Max(1,book.Safe)).ToString());
        string topic=input.Text;
        if(topic.StartsWith("关系提取 第"))topic=System.Text.RegularExpressions.Regex.Replace(topic,@"^关系提取 第\d+至\d+章。提取有原文依据的人物与势力关系。","");
        var subject=Field(topic);
        bool single=action=="单次授权";
        var p=Stack(T("已读至第 "+book.Safe+" 章",13,Green));
        if(!single){p.Children.Add(T("开始章"));p.Children.Add(begin);p.Children.Add(T("重点人物、势力或问题（可选）"));p.Children.Add(subject);}
        p.Children.Add(T("截止章"));p.Children.Add(end);
        p.Children.Add(T("超出已读范围须再确认，仅对本次发送有效。",13,Gray));
        if(Edit(action,p,()=>{
            int n=int.Parse(end.Text),a=single?0:int.Parse(begin.Text);
            if(n<1||n>book.Valid||!single&&(a<1||a>n))throw new Exception("请填写连续、已核实的章节范围。");
            if(n>book.Safe&&!Yes("允许本次分析至第 "+n+" 章？将发送该范围内的相关原文，不改变阅读进度。"))return false;
            if(!single&&n-a>=20&&!Yes("长范围分析会分批调用模型，可能产生较多费用。继续？"))return false;
            ResetQuestion();if(n>book.Safe)once=n;
            if(!single){
                first=a;last=n;extractRelations=action=="关系提取";
                input.Text=action+" 第"+a+"至"+n+"章。"+(action=="章节总结"?"按核心剧情、人物变化、道具及功法、关键线索组织。":action=="关系提取"?"提取有原文依据的人物与势力关系。":"按人物、势力、道具、功法、剧情、线索提取候选档案。")+subject.Text;
                attached.Text=(extractRelations?"关系提取  ":"范围  ")+a+"–"+n+" 章";
            }
            return true;
        },430,single?280:430,"应用范围"))UpdateScope();
    }
    void RangeDialog(){
        if(busy)return;
        var a=Field(Math.Max(1,from).ToString());
        var z=Field((to>0?to:Math.Max(1,book.Safe)).ToString());
        var choice=Choices(new[]{"关键词检索 · 筛选相关片段","分批通读 · 发送区间完整原文"},fullScan?"分批通读 · 发送区间完整原文":"关键词检索 · 筛选相关片段");
        string unit=book.Sections?"节":"章";
        var p=Stack(T("直接提问范围",19,Ink,true),T("开始"+unit),a,T("结束"+unit),z,
            Row(Btn("全部已读",()=>{a.Text="1";z.Text=book.Safe.ToString();}),Btn("最近 10 "+unit,()=>{a.Text=Math.Max(1,book.Safe-9).ToString();z.Text=book.Safe.ToString();}),Btn("当前"+unit,()=>{a.Text=z.Text=Current.N.ToString();})),
            T("原文使用方式"),choice,T("限定范围会排除历史对话、档案和区间外的选文。超出已读范围需单次授权。",13,Gray));
        if(Edit("检索范围",p,()=>{
            int begin=int.Parse(a.Text),end=int.Parse(z.Text);
            if(begin<1||begin>end||end>book.Valid)throw new Exception("可选范围为 1–"+book.Valid+"。");
            if(end>book.Safe&&!Yes("仅本次允许 AI 使用到第 "+end+" "+unit+"的原文，继续吗？"))return false;
            if(choice.SelectedIndex==1&&end-begin>=10&&!Yes("将向服务商分批发送 "+(end-begin+1)+" "+unit+"原文，可能产生较多费用。继续吗？"))return false;
            string quote=selected;int number=selectionChapter;ResetQuestion();
            if(number>=begin&&number<=end){selected=quote;selectionChapter=number;attached.Text="选文  "+Short(quote,45);}
            from=begin;to=end;fullScan=choice.SelectedIndex==1;if(end>book.Safe)once=end;
            return true;
        },450,482,"应用到提问"))UpdateScope();
    }
    void UpdateScope(){
        int end=last>0?last:to>0?to:Math.Max(book.Safe,once);
        scope.Text=(once>book.Safe?"本次授权":extractRelations?"关系提取":first>0||fullScan?"分批通读":from>0?"限定检索":"全部已读")+"  ·  "+(end==0?"仅选文":Math.Max(1,Math.Max(first,from))+"–"+end+(book.Sections?" 节":" 章"));
    }
    DockPanel AskPanel(){
        var p=new DockPanel();
        Add(p,Bar(Row(T("✦",20,Green),T("阅读助手",18,Ink,true)),Row(Btn("⇆",()=>{if(ai.Width>400){ai.Width=385;}else{toc.Visibility=Visibility.Collapsed;ai.Width=Math.Max(430,ActualWidth-340);}},false,true),Btn("×",()=>{if(!busy)Flip(ai);},false,true))));
        scope=T("",13,Green);Add(p,Bar(scope,Btn("检索范围",()=>{if(extractRelations)SetRange("关系提取");else RangeDialog();})));
        sessions=Choices(new[]{"新对话"},"新对话");
        sessions.SelectionChanged+=(s,e)=>{if(updating||sessions.SelectedIndex<0)return;if(pending!=null)pending.Temporary=false;book.ChatIndex=sessions.SelectedIndex;ResetQuestion();input.Clear();RefreshChat();lib.Save(book);};
        Add(p,Bar(sessions,Btn("＋",()=>{if(busy)return;if(pending!=null)pending.Temporary=false;book.Chats.Add(new Chat());book.ChatIndex=book.Chats.Count-1;ResetQuestion();input.Clear();lib.Save(book);RefreshChat();})));
        Add(p,Row(Btn("总结",()=>SetRange("章节总结")),Btn("提取档案",()=>SetRange("批量提取")),Btn("关系提取",()=>SetRange("关系提取"))));
        input=Field("",82);input.ToolTip="输入问题，Enter 发送，Shift+Enter 换行";
        input.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;Submit();}};
        send=Btn("发送  ↑",Submit,true);
        retryButton=Btn("重答",()=>{if(busy||Running)return;var t=Conversation.Turns.LastOrDefault(x=>x.Limit<=book.Safe);if(t!=null){if(t.RelationStart>0)RetryRelations(t);else{input.Text=t.Question;Submit();}}});stopButton=Btn("停止",RequestStop);var bottom=Row(retryButton,stopButton,Btn("重置范围",()=>{if(!busy){ResetQuestion();UpdateScope();}},false,true));
        Add(p,Bar(bottom,send),Dock.Bottom);Add(p,input,Dock.Bottom);
        attached=T("",12,Gray);Add(p,attached,Dock.Bottom);
        turns=Stack();transcript=Scroll(turns);Add(p,transcript);
        RefreshChat();return p;
    }
    void RetryRelations(Turn t){
        if(busy||Running)return;
        if(t.Limit>book.Safe&&!Yes("本次重试将再次授权至第 "+t.Limit+" 章，继续吗？"))return;
        if(t.Limit-t.RelationStart>=20&&!Yes("重试会重新分批调用模型，继续吗？"))return;
        ResetQuestion();first=t.RelationStart;last=t.Limit;extractRelations=true;
        if(last>book.Safe)once=last;
        input.Text=t.Question;attached.Text="关系提取  "+first+"–"+last+" 章";UpdateScope();Submit();
    }
    void RefreshChat(Turn temporary=null){
        updating=true;
        sessions.ItemsSource=book.Chats.Select((c,i)=>{var t=c.Turns.FirstOrDefault(x=>x.Limit<=book.Safe);return (i+1)+"   "+(t==null?"新对话":Short(t.Question,15));}).ToList();
        sessions.SelectedIndex=book.ChatIndex;updating=false;
        turns.Children.Clear();UpdateScope();
        foreach(var t in Conversation.Turns.Where(x=>x.Limit<=book.Safe||x==temporary)){
            turns.Children.Add(Box(T(t.Question),Light,8,8));
            if(t.Limit>book.Safe)turns.Children.Add(T("本次临时查看，重新打开后按进度隐藏。",12,Gray));
            if(!string.IsNullOrEmpty(t.Scope))turns.Children.Add(T(t.Scope,12,Gray));
            turns.Children.Add(T(t.Answer,14));
            if(t.RelationStart>0){
                var actions=new WrapPanel();
                if(t.EdgeIds!=null&&t.EdgeIds.Count>0)actions.Children.Add(Btn("查看本次关系图",()=>{if(!busy)ShowGraph(t);},true));
                actions.Children.Add(Btn("重试此范围",()=>RetryRelations(t),false,true));
                turns.Children.Add(actions);
            }
            var refs=new WrapPanel();foreach(int n in t.References)refs.Children.Add(Btn("第"+n+"章",()=>Preview(n,t.Limit),false,true));
            refs.Children.Add(Btn("复制",()=>Clipboard.SetText(t.Answer),false,true));turns.Children.Add(refs);
        }
        if(CanSee(pending)){
            turns.Children.Add(Box(T(pending.Question),Light,8,8));
            turns.Children.Add(T("本次请求 · "+pending.Scope,12,Gray));
        }
        if(turns.Children.Count==0&&!Running){
            turns.Children.Add(new Border{Height=20});
            if(lib.Pref.Url=="")turns.Children.Add(Btn("配置 AI 服务",Settings));
            else turns.Children.Add(T("输入问题，或在正文中选取一段文字。",14,Gray));
        }
        answer=T("",14);turns.Children.Add(answer);SetRunning(Running);ShowProgress(pending);transcript.ScrollToEnd();
    }
    // Keep AI work independent of the active reader, book and conversation.
    sealed class PendingAnswer {
        public Book Owner;
        public Chat Thread;
        public string Question,Scope,Latest,Progress="正在准备原文…";
        public int Limit,OriginalSafe;
        public bool Relations,Temporary;
        public readonly System.Diagnostics.Stopwatch Elapsed=System.Diagnostics.Stopwatch.StartNew();
    }
    PendingAnswer pending;
    Button stopButton,retryButton;
    bool Running {get{return cancellation!=null;}}
    bool InThread(PendingAnswer work){
        return work!=null&&book==work.Owner&&book!=null&&Conversation==work.Thread;
    }
    bool CanSee(PendingAnswer work){
        return InThread(work)&&(work.Limit<=book.Safe||work.Temporary&&book.Safe>=work.OriginalSafe);
    }
    static Book FreezeBook(Book b){
        // Chapter text is immutable. Keep separate lists and metadata for the worker.
        var snapshot=new Book{Name=b.Name,Current=b.Current,Safe=b.Safe,Valid=b.Valid,
            Index=b.Index,Count=b.Count,Sections=b.Sections,Chapters=b.Chapters.Select(c=>c.ForQuestion()).ToList()};
        snapshot.Facts=b.Facts.Where(f=>f.Confirmed&&f.Limit<=b.Safe&&f.Source<=b.Safe)
            .Select(f=>new Fact{Name=f.Name,Kind=f.Kind,Info=f.Info,Source=f.Source,Target=f.Target,
                                Relation=f.Relation,Limit=f.Limit,Status=f.Status,Confirmed=true}).ToList();
        return snapshot;
    }
    void SetRunning(bool running){
        if(send!=null){send.IsEnabled=!running;send.Content=running?"处理中":"发送  ↑";}
        if(retryButton!=null)retryButton.IsEnabled=!running;
        if(stopButton!=null)stopButton.IsEnabled=running;
    }
    void ShowProgress(PendingAnswer work){
        if(book==null||answer==null||work==null||pending!=work)return;
        if(!CanSee(work)){
            answer.Text=InThread(work)?"AI 正在处理，结果按本书进度显示。":"另一对话正在处理，完成后会自动保存。";
            return;
        }
        answer.Text=work.Progress+(work.Relations?"  ·  "+(int)work.Elapsed.Elapsed.TotalSeconds+" 秒":"");
        if(ai!=null&&ai.IsVisible&&transcript.ScrollableHeight-transcript.VerticalOffset<48)transcript.ScrollToEnd();
    }
    static void AttachFacts(Book b,Result result){
        var index=new Dictionary<string,Fact>();
        foreach(var existing in b.Facts){
            string key=existing.Key();Fact old;
            if(!index.TryGetValue(key,out old)||existing.Limit<old.Limit)index[key]=existing;
        }
        foreach(var fact in result.Facts){
            string key=fact.Key();Fact stored;
            if(!index.TryGetValue(key,out stored)||stored.Limit>fact.Limit){
                stored=fact;index[key]=fact;b.Facts.Add(fact);
            }
            if(result.Turn.RelationStart>0){
                if(string.IsNullOrEmpty(stored.EdgeId))stored.EdgeId=Guid.NewGuid().ToString("N");
                result.Turn.EdgeIds.Add(stored.EdgeId);
            }
        }
    }
    async void Submit(){
        if(busy||book==null||input.Text.Trim()=="")return;
        if(Running){Info("上一条提问仍在处理，已保留新草稿。");return;}
        if(lib.Pref.Url==""||lib.Pref.Model==""){Settings();if(lib.Pref.Url==""||lib.Pref.Model=="")return;}
        bool limited=from>0,relations=extractRelations;
        int lower=Math.Max(1,from);
        int end=last>0?last:limited?to:Math.Max(book.Safe,once),start=fullScan?from:first,chapter=selectionChapter;
        if(end>book.Safe&&once!=end){Alert("请重新授权检索范围。");return;}
        string quote=selected,q=input.Text.Trim();
        if(start==0&&end==0&&quote==""){Alert("请先更新阅读进度、选择当前章文字提问或指定单次授权。");return;}
        bool retain=limited&&end<=book.Safe&&!fullScan;
        var b=book;var chat=Conversation;
        var frozen=FreezeBook(b);var history=new Chat{Turns=chat.Turns.ToList()};
        var worker=new Assistant(lib);
        var work=new PendingAnswer{Owner=b,Thread=chat,Question=q,Scope=scope.Text,Limit=Math.Max(end,chapter),
            OriginalSafe=b.Safe,Temporary=once>b.Safe||chapter>b.Safe,Relations=relations};
        var cts=new CancellationTokenSource();cancellation=cts;pending=work;
        var ticker=new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background);
        ticker.Interval=TimeSpan.FromMilliseconds(150);
        ticker.Tick+=(s,e)=>{
            if(pending!=work)return;
            string next=Interlocked.Exchange(ref work.Latest,null);
            if(next!=null){work.Progress=next;work.Elapsed.Restart();}
            if(next!=null||relations)ShowProgress(work);
        };
        Result result=null;string error=null;
        try{
            input.Clear();ResetQuestion();if(retain){from=lower;to=end;}
            RefreshChat();
            if(prose!=null&&prose.IsVisible)prose.Focus();
            ticker.Start();
            // Coalesce streaming callbacks so the UI dispatcher remains available for input.
            result=await Task.Run(()=>worker.Ask(frozen,history,q,end,start,quote,chapter,cts.Token,
                text=>Interlocked.Exchange(ref work.Latest,text),lower,limited,relations));
            if(!relations)cts.Token.ThrowIfCancellationRequested();
            chat.Turns.Add(result.Turn);AttachFacts(b,result);lib.Save(b);
        }catch(OperationCanceledException){error="已停止。";}
        catch(Exception ex){error=ex.Message;}
        finally{
            ticker.Stop();pending=null;cancellation=null;cts.Dispose();SetRunning(false);
        }
        if(book!=null){
            if(InThread(work)){
                RefreshChat(error==null&&CanSee(work)?result.Turn:null);
                if(error!=null){
                    if(CanSee(work)&&input.Text==""&&selected==""&&first==0&&from==0)input.Text=q;
                    answer.Text=error+" 请检查提问和授权范围后重试。";transcript.ScrollToEnd();
                }
            }else if(answer!=null)answer.Text="";
        }
        if(graphRefresh!=null&&b==book&&error==null)graphRefresh();
        Info(error!=null?(InThread(work)?"AI 任务未完成 · "+error:"原对话中的 AI 任务未完成。"):!InThread(work)?"AI 已完成，结果已保存到原书的对话。":
            !CanSee(work)?"回答已保存，当前进度下已隐藏。":relations?"已提取 "+result.Facts.Count+" 条关系，打开 AI 助手查看。":"回答已保存至 AI 助手。");
    }
    void ManualFact(){
        if(busy||book.Index>=book.Valid)return;
        var f=new Fact{Source=Current.N,Limit=Math.Max(book.Safe,Current.N),Info=Selection()};
        if(EditFact(f)){book.Facts.Add(f);lib.Save(book);Info("已保存至档案，达到来源进度后可查看。");}
    }
    bool EditFact(Fact f){
        var kind=Choices(new[]{"人物","势力","道具","功法","剧情","线索"},f.Kind);
        var name=Field(f.Name);var content=Field(f.Info,102);var statusChoice=Choices(new[]{"事实","推测","未知"},f.Status);
        var to=Field(f.Target);var rel=Field(f.Relation);
        return Edit("确认档案",Stack(T("原文第 "+f.Source+" 章    ·    记录范围至 "+f.Limit+" 章",13,Gray),Row(kind,statusChoice),T("名称"),name,T("内容"),content,T("关联对象（可选）"),to,T("从名称指向关联对象的关系"),rel),()=>{
            if(name.Text.Trim()==""||content.Text.Trim()=="")throw new Exception("请填写名称与内容。");
            if((to.Text.Trim()=="")!=(rel.Text.Trim()==""))throw new Exception("请同时填写关联对象与关系。");
            if(book.Facts.Any(x=>x!=f&&x.Confirmed&&x.Limit<=book.Safe&&x.Name==name.Text&&x.Source==f.Source)&&!Yes("同章已有同名档案。保留两个版本？"))return false;
            f.Name=name.Text.Trim();f.Info=content.Text.Trim();f.Status=statusChoice.Text;f.Kind=kind.Text;f.Target=to.Text.Trim();f.Relation=rel.Text.Trim();f.Confirmed=true;return true;
        },480,550,"确认保存");
    }
    void Archives(){
        var p=new DockPanel();var filter=Field();filter.Width=178;var state=Choices(new[]{"待确认","已确认"},"待确认");
        var type=Choices(new[]{"全部","人物","势力","道具","功法","剧情","线索"},"全部");
        Add(p,Row(state,type,T("搜索"),filter));var list=Stack();Add(p,Scroll(list));
        Action refresh=null;refresh=()=>{
            list.Children.Clear();
            foreach(var f in book.Facts.Where(x=>x.Limit<=book.Safe&&x.Source<=book.Safe&&x.Confirmed==(state.SelectedIndex==1)&&(type.SelectedIndex==0||x.Kind==type.SelectedItem.ToString())&&(x.Name+x.Info+x.Target).Contains(filter.Text)).OrderByDescending(x=>x.Source)){
                var controls=Row(Btn("第"+f.Source+"章",()=>Preview(f.Source,book.Safe)));
                if(!f.Confirmed){
                    controls.Children.Add(Btn("确认 / 修改",()=>{if(EditFact(f)){lib.Save(book);refresh();}},true));
                    controls.Children.Add(Btn("忽略",()=>{book.Facts.Remove(f);lib.Save(book);refresh();}));
                }
                var name=f.Name+(string.IsNullOrEmpty(f.Target)?"":" → "+f.Target+"  "+f.Relation);
                var card=Box(Stack(T(name,16,Ink,true),T(f.Kind+"   ·   "+f.Status+"   ·   截止第 "+f.Limit+" 章",12,Gray),T(f.Info),controls),PanelBg,10,6);card.Margin=new Thickness(4,7,4,0);list.Children.Add(card);
            }
            if(list.Children.Count==0)list.Children.Add(T("当前范围内没有匹配的档案。",14,Gray));
        };
        state.SelectionChanged+=(s,e)=>refresh();type.SelectionChanged+=(s,e)=>refresh();filter.TextChanged+=(s,e)=>refresh();refresh();
        Dialog("阅读档案  ·  "+book.Name,700,620,p).ShowDialog();
    }
}
}
