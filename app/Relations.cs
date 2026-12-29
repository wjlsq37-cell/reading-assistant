using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Shiye {
partial class Desk {
    Action graphRefresh;
    void Graph(){ShowGraph(null);}
    static List<Fact> GraphRows(Book b,Turn batch){
        var ids=batch==null?null:new HashSet<string>(batch.EdgeIds??new List<string>());
        int max=batch==null?b.Safe:batch.Limit;
        return b.Facts.Where(f=>f.Source>=1&&f.Source<=max&&f.Limit<=max&&
            !string.IsNullOrWhiteSpace(f.Name)&&!string.IsNullOrWhiteSpace(f.Target)&&!string.IsNullOrWhiteSpace(f.Relation)&&
            (ids==null||f.Source>=batch.RelationStart&&!string.IsNullOrEmpty(f.EdgeId)&&ids.Contains(f.EdgeId))).ToList();
    }
    // One entry per neighbour. Never place relation text on a crossing or shared path.
    sealed class LinkGroup {
        public string Peer;
        public List<Fact> Rows;
        public bool HasPending {get{return Rows.Any(f=>!f.Confirmed);}}
    }
    static List<LinkGroup> Neighbours(IEnumerable<Fact> rows,string root){
        return rows.Where(f=>(f.Name==root||f.Target==root)&&f.Name!=f.Target)
            .GroupBy(f=>f.Name==root?f.Target:f.Name)
            .Select(g=>new LinkGroup{Peer=g.Key,Rows=g.OrderByDescending(f=>f.Confirmed).ThenByDescending(f=>f.Source).ToList()})
            .OrderByDescending(x=>x.Rows.Count).ThenByDescending(x=>x.Rows.Max(f=>f.Source)).ThenBy(x=>x.Peer).ToList();
    }
    static List<string> Network(IEnumerable<Fact> rows,string root,int levels){
        var links=new Dictionary<string,HashSet<string>>();
        foreach(var f in rows){
            if(!links.ContainsKey(f.Name))links.Add(f.Name,new HashSet<string>());
            if(!links.ContainsKey(f.Target))links.Add(f.Target,new HashSet<string>());
            links[f.Name].Add(f.Target);links[f.Target].Add(f.Name);
        }
        var names=links.Keys.OrderByDescending(n=>links[n].Count).ThenBy(n=>n).ToList();
        if(root==null||levels==0||!links.ContainsKey(root))return names;
        var seen=new HashSet<string>{root};var layer=new List<string>{root};
        for(int i=0;i<levels&&layer.Count>0;i++)layer=layer.SelectMany(n=>links[n]).Where(n=>seen.Add(n)).ToList();
        return names.Where(n=>seen.Contains(n)).ToList();
    }
    static TextBlock GraphLabel(string text,int size,string color,bool bold=false){
        var t=T(text,size,color,bold);
        t.Margin=new Thickness(0,1,0,1);t.TextWrapping=TextWrapping.NoWrap;
        t.TextTrimming=TextTrimming.CharacterEllipsis;t.ToolTip=text;
        return t;
    }
    static Rect NodeSlot(double w,double h,int i,int total){
        if(i<0)return new Rect(w/2-64,h/2-41,128,82);
        int col=i%2,row=i/2,count=(total+1-col)/2;
        double cw=Math.Min(215,Math.Floor((w-290)/2));
        double pitch=Math.Min(114,(h-12)/Math.Max(1,count));
        return new Rect(col==0?14:w-14-cw,h/2+(row-(count-1)*.5)*pitch-37,cw,74);
    }
    static int GraphCapacity(double h){return Math.Min(12,Math.Max(2,(int)((h-12)/88))*2);}
    void ShowGraph(Turn batch){
        if(busy||book==null)return;
        int ceiling=batch==null?book.Safe:batch.Limit;
        string unit=book.Sections?"节":"章";
        var p=new DockPanel();
        var modal=Dialog("人物与势力关系图"+(batch==null?"":"  ·  本次提取"),1150,760,p);
        modal.MinWidth=Math.Min(890,modal.MaxWidth);modal.MinHeight=Math.Min(535,modal.MaxHeight);
        var focus=Field();focus.Width=145;focus.ToolTip="输入姓名或势力名，按回车切换中心";
        var state=Choices(new[]{"全部关系","已确认","待确认"},"全部关系");
        var depth=Choices(new[]{"所有人物","直接关系","两层关系","全部层级"},"所有人物");
        var until=Field(ceiling.ToString());until.Width=62;
        var count=T("",13,Gray);var pageInfo=T("",13,Gray);
        var viewport=new Grid{ClipToBounds=true,Background=C(PanelBg)};
        var surface=new Canvas{Background=Brushes.Transparent};
        var transform=new MatrixTransform();surface.RenderTransform=transform;viewport.Children.Add(surface);
        var detail=Stack();var scroll=Scroll(detail);
        var side=Box(scroll,Surface,10,15);side.Width=267;side.Margin=new Thickness(12,0,0,0);
        var field=Box(viewport,PanelBg,3,16);
        string center=null,chosen=null;bool extract=false;int page=0;
        var past=new System.Collections.Generic.Stack<string>();
        var rows=new List<Fact>();var names=new List<string>();var peers=new List<LinkGroup>();
        Action draw=null,rebuild=null,showIndex=null;Action<string> change=null;
        Action<LinkGroup> inspect=null;
        var prev=Btn("‹ 上页",()=>{if(page>0){page--;chosen=null;draw();}},false,true);
        var next=Btn("下页 ›",()=>{page++;chosen=null;draw();},false,true);
        var back=Btn("‹ 返回",()=>{if(past.Count!=0){center=past.Pop();page=0;chosen=null;rebuild();}},false,true);
        Action clearSide=()=>{detail.Children.Clear();scroll.ScrollToTop();};
        change=name=>{
            if(name!=center&&center!=null)past.Push(center);
            center=name;chosen=null;page=0;focus.Clear();rebuild();
        };
        Action<Fact> evidence=f=>{
            var head=GraphLabel(f.Name+" → "+f.Target,14,Ink,true);
            var item=Stack(head,T(f.Relation,15,Green,true),
                T((f.Confirmed?"已确认":"待确认")+"  ·  "+f.Status,12,Gray),T(f.Info,13));
            var buttons=new WrapPanel();
            buttons.Children.Add(Btn("第 "+f.Source+" "+unit,()=>Preview(f.Source,ceiling)));
            if(!f.Confirmed){
                if(f.Limit<=book.Safe&&f.Source<=book.Safe){
                    buttons.Children.Add(Btn("确认 / 修改",()=>{if(EditFact(f)){lib.Save(book);rebuild();}},true));
                }else item.Children.Add(T("进度达到第 "+f.Limit+" "+unit+" 后可确认",12,Gray));
            }
            item.Children.Add(buttons);var card=Box(item,Paper,10,12);card.Margin=new Thickness(0,5,0,4);
            detail.Children.Add(card);
        };
        inspect=g=>{
            clearSide();
            detail.Children.Add(T(g.Peer,19,Ink,true));
            detail.Children.Add(T("与 "+center+" 相关的 "+g.Rows.Count+" 条记录",13,Gray));
            detail.Children.Add(Bar(Btn("以此为中心",()=>change(g.Peer),true),Btn("人物索引",()=>{chosen=null;draw();},false,true)));
            foreach(var f in g.Rows)evidence(f);
        };
        Action<string> listIndex=term=>{
            clearSide();
            var pool=term==""?Network(rows,center,depth.SelectedIndex==3?int.MaxValue:depth.SelectedIndex):names.Where(n=>n.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0).ToList();
            detail.Children.Add(T(term==""?"人物与势力":"搜索结果",17,Ink,true));
            detail.Children.Add(T("共 "+pool.Count+" 个 · 点击切换中心",12,Gray));
            if(term==""){
                if(depth.Parent is Panel)((Panel)depth.Parent).Children.Remove(depth);
                detail.Children.Add(depth);
            }
            var counts=rows.SelectMany(f=>new[]{f.Name,f.Target}).GroupBy(n=>n).ToDictionary(g=>g.Key,g=>g.Count());
            foreach(var name in pool){
                var line=Btn("",()=>change(name),name==center,true);
                line.Padding=new Thickness(9,6,9,6);line.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                line.Content=Bar(GraphLabel(name,14,name==center?OnAccent:Ink,true),GraphLabel(counts[name]+" 条",12,name==center?OnAccent:Gray));
                detail.Children.Add(line);
            }
        };
        showIndex=()=>listIndex("");
        depth.SelectionChanged+=(s,e)=>{if(chosen==null)showIndex();};
        Action search=()=>{
            string term=focus.Text.Trim();
            var matches=names.Where(n=>n.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0).ToList();
            if(term!=""&&names.Contains(term))change(term);
            else if(term!=""&&matches.Count==1)change(matches[0]);
            else {chosen=null;draw();listIndex(term);}
        };
        focus.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;search();}};
        Action<double,Point> zoom=(factor,point)=>{
            var m=transform.Matrix;double scale=Math.Min(2.6,Math.Max(.6,m.M11*factor));
            m.ScaleAt(scale/m.M11,scale/m.M11,point.X,point.Y);transform.Matrix=m;
        };
        Func<Point> middle=()=>new Point(viewport.ActualWidth/2,viewport.ActualHeight/2);
        Action fit=()=>{
            double d=Math.Min(1,Math.Min(viewport.ActualWidth/surface.Width,viewport.ActualHeight/surface.Height));
            if(d>0)transform.Matrix=new Matrix(d,0,0,d,0,0);
        };
        draw=()=>{
            if(viewport.ActualWidth<5||viewport.ActualHeight<5)return;
            surface.Children.Clear();
            double width=surface.Width=Math.Max(590,viewport.ActualWidth);
            double height=surface.Height=Math.Max(245,viewport.ActualHeight);
            surface.HorizontalAlignment=HorizontalAlignment.Left;surface.VerticalAlignment=VerticalAlignment.Top;
            fit();
            int capacity=GraphCapacity(height),pages=Math.Max(1,(peers.Count+capacity-1)/capacity);
            page=Math.Max(0,Math.Min(page,pages-1));
            var visible=peers.Skip(page*capacity).Take(capacity).ToList();
            prev.IsEnabled=page>0;next.IsEnabled=page+1<pages;back.IsEnabled=past.Count>0;
            pageInfo.Text=(page+1)+" / "+pages;
            count.Text=rows.Count+" 条关系  ·  "+rows.Count(f=>!f.Confirmed)+" 条待确认  ·  "+names.Count+" 个人物与势力";
            if(center==null){
                clearSide();surface.Children.Add(T("此范围没有匹配关系。请调整筛选或点击“提取关系”。",14,Gray));return;
            }
            if(chosen!=null&&!visible.Any(g=>g.Peer==chosen))chosen=null;
            var c=NodeSlot(width,height,-1,visible.Count);
            var boxes=new Dictionary<string,Rect>{{center,c}};
            var cards=new Dictionary<string,Border>();
            var wires=new List<UIElement>();
            Action paint=()=>{
                foreach(var wire in wires)surface.Children.Remove(wire);wires.Clear();
                for(int i=0;i<visible.Count;i++){
                    var g=visible[i];var r=boxes[g.Peer];var a=boxes[center];bool left=r.X<a.X;
                    int lane=i/2,lanes=(visible.Count+1-i%2)/2;
                    Point start=new Point(left?a.Left:a.Right,a.Y+a.Height*(lane+1)/(lanes+1));
                    Point finish=new Point(left?r.Right:r.Left,r.Y+r.Height/2);
                    double bend=(finish.X-start.X)*.46;
                    var path=new Path{Stroke=C(g.Peer==chosen?Green:Gray),StrokeThickness=g.Peer==chosen?2.3:1.5,
                        Data=new PathGeometry(new[]{new PathFigure(start,new PathSegment[]{
                            new BezierSegment(new Point(start.X+bend,start.Y),new Point(finish.X-bend,finish.Y),finish,true)},false)}),
                        Opacity=g.Peer==chosen?1:.72,IsHitTestVisible=false};
                    if(g.HasPending)path.StrokeDashArray=new DoubleCollection{4,3};
                    wires.Add(path);
                    Action<Point,int> arrow=(tip,sign)=>{
                        wires.Add(new Polygon{Fill=path.Stroke,IsHitTestVisible=false,Points=new PointCollection{tip,
                            new Point(tip.X-sign*8,tip.Y-4),new Point(tip.X-sign*8,tip.Y+4)}});
                    };
                    if(g.Rows.Any(f=>f.Name==center))arrow(finish,left?-1:1);
                    if(g.Rows.Any(f=>f.Target==center))arrow(start,left?1:-1);
                }
                foreach(var wire in wires)surface.Children.Add(wire);
            };
            Action<string,Rect,Border> place=(key,rect,card)=>{
                card.Width=rect.Width;card.Height=rect.Height;card.Cursor=Cursors.Hand;
                Canvas.SetLeft(card,rect.X);Canvas.SetTop(card,rect.Y);Panel.SetZIndex(card,2);
                surface.Children.Add(card);cards[key]=card;
                Point origin=new Point();bool moved=false;
                card.MouseLeftButtonDown+=(s,e)=>{
                    e.Handled=true;
                    if(e.ClickCount==2&&key!=center){change(key);return;}
                    origin=e.GetPosition(surface);moved=false;card.CaptureMouse();
                };
                card.MouseMove+=(s,e)=>{
                    if(!card.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed)return;
                    double dy=e.GetPosition(surface).Y-origin.Y;if(Math.Abs(dy)<4)return;
                    var candidate=boxes[key];candidate.Y=Math.Max(4,Math.Min(height-candidate.Height-4,candidate.Y+dy));
                    var padded=candidate;padded.Inflate(0,6);
                    if(boxes.Any(kv=>kv.Key!=key&&padded.IntersectsWith(kv.Value)))return;
                    boxes[key]=candidate;Canvas.SetTop(card,candidate.Y);origin=e.GetPosition(surface);moved=true;paint();
                };
                card.MouseLeftButtonUp+=(s,e)=>{
                    e.Handled=true;if(!card.IsMouseCaptured)return;card.ReleaseMouseCapture();if(moved)return;
                    chosen=key==center?null:key;
                    foreach(var kv in cards.Where(pair=>pair.Key!=center)){
                        kv.Value.BorderBrush=C(kv.Key==chosen?Green:Rule);kv.Value.Background=C(kv.Key==chosen?Light:Paper);
                    }
                    paint();if(chosen==null)showIndex();else inspect(visible.First(g=>g.Peer==chosen));
                };
            };
            var mainName=GraphLabel(center,17,OnAccent,true);mainName.TextAlignment=TextAlignment.Center;
            var meta=GraphLabel(peers.Count+" 个直接关联",12,OnAccent);meta.TextAlignment=TextAlignment.Center;
            var core=Stack(mainName,meta);core.VerticalAlignment=VerticalAlignment.Center;var main=Box(core,Accent,10,19);
            place(center,c,main);
            for(int i=0;i<visible.Count;i++){
                var g=visible[i];var r=NodeSlot(width,height,i,visible.Count);boxes[g.Peer]=r;
                var f=g.Rows[0];
                var title=Bar(GraphLabel(g.Peer,15,Ink,true),GraphLabel(g.Rows.Count+" 条",12,Gray));
                var summary=GraphLabel(((f.Name==center)==(i%2==1)?"→ ":"← ")+f.Relation,13,Green);
                summary.ToolTip=f.Name+" → "+f.Target+" · "+f.Relation;
                var body=Stack(title,new Border{Height=4},summary);body.VerticalAlignment=VerticalAlignment.Center;
                var card=Box(body,g.Peer==chosen?Light:Paper,11,14);
                card.BorderThickness=new Thickness(1);card.BorderBrush=C(g.Peer==chosen?Green:Rule);
                card.ToolTip="单击查看全部依据，双击设为中心";place(g.Peer,r,card);
            }
            paint();
            if(chosen==null)showIndex();else inspect(visible.First(g=>g.Peer==chosen));
        };
        rebuild=()=>{
            int n;if(!int.TryParse(until.Text,out n)||n<0||n>ceiling){Alert("截止序号应在 0–"+ceiling+" 之间。");return;}
            rows=GraphRows(book,batch).Where(f=>f.Source<=n&&(state.SelectedIndex==0||f.Confirmed==(state.SelectedIndex==1))).ToList();
            names=Network(rows,null,0);
            if(center==null||!names.Contains(center)){center=names.FirstOrDefault();page=0;chosen=null;}
            peers=Neighbours(rows,center);draw();
        };
        state.SelectionChanged+=(s,e)=>{page=0;chosen=null;rebuild();};
        until.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;rebuild();}};
        viewport.SizeChanged+=(s,e)=>{if(modal.IsLoaded)draw();};
        viewport.MouseWheel+=(s,e)=>{zoom(e.Delta>0?1.12:1/1.12,e.GetPosition(viewport));e.Handled=true;};
        Point startDrag=new Point();
        viewport.MouseLeftButtonDown+=(s,e)=>{startDrag=e.GetPosition(viewport);viewport.CaptureMouse();};
        viewport.MouseMove+=(s,e)=>{
            if(!viewport.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed)return;
            var pt=e.GetPosition(viewport);var changeBy=pt-startDrag;startDrag=pt;
            var m=transform.Matrix;m.Translate(changeBy.X,changeBy.Y);transform.Matrix=m;
        };
        viewport.MouseLeftButtonUp+=(s,e)=>viewport.ReleaseMouseCapture();
        var controls=new WrapPanel();
        foreach(var child in new UIElement[]{back,focus,Btn("查找",search),state,T("截至"),until,T(unit),
            Btn("筛选",rebuild),Btn("重置",()=>{focus.Clear();past.Clear();center=chosen=null;page=0;until.Text=ceiling.ToString();state.SelectedIndex=depth.SelectedIndex=0;rebuild();},false,true)})
            controls.Children.Add(child);
        Add(p,Bar(controls,Btn("提取关系",()=>{extract=true;modal.Close();},true)));
        var footer=Bar(Row(Btn("−",()=>zoom(.85,middle()),false,true),Btn("适应窗口",fit,false,true),Btn("＋",()=>zoom(1.18,middle()),false,true)),Row(prev,pageInfo,next));
        Add(p,Bar(count,T("虚线含待确认关系  ·  单击看依据，双击切换中心",12,Gray)));
        Add(p,footer,Dock.Bottom);Add(p,side,Dock.Right);Add(p,field);
        modal.Loaded+=(s,e)=>rebuild();
        if(batch==null)graphRefresh=rebuild;
        try{modal.ShowDialog();}
        finally{if(batch==null)graphRefresh=null;}
        if(extract){if(!ai.IsVisible)Flip(ai);SetRange("关系提取");}
    }
}
}
