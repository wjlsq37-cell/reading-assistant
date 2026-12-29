using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Input;
using System.Threading;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Shiye {
partial class Desk {
    Border reading,toc,ai; RichTextBox prose; ListBox chapters; TextBox find;
    TextBlock caption; Button star; ComboBox mode; bool immersive;CheckBox revealTitles;
    List<int> shown=new List<int>();int renderSerial;
    Chapter Current { get{return book.Chapters[book.Index];} }
    void SavePosition(){
        if(book==null||reading==null||prose==null)return;
        if(prose.IsLoaded&&prose.ExtentHeight>prose.ViewportHeight){
            book.Offset=prose.VerticalOffset/(prose.ExtentHeight-prose.ViewportHeight);
            var top=prose.GetPositionFromPoint(new Point(12,3),true);
            if(top!=null)book.ResumeChar=top.DocumentStart.GetOffsetToPosition(top);
        }
        lib.Save(book);
    }
    void Reader(){
        immersive=false;ResetQuestion();
        toolbar=Row(Btn("☰  目录",()=>Flip(toc),false,true),Btn("进度",Progress,false,true),Btn("排版",Settings,false,true),Btn("档案",Archives,false,true),Btn("关系图",Graph,false,true),Btn("✦  AI 助手",()=>Flip(ai),true));
        Frame(Bar(Row(Btn("‹  书架",Shelf,false,true),T(Short(book.Name,14),17,Ink,true)),toolbar));
        toc=Float(Contents(),PanelBg,11,20);toc.Width=246;toc.Margin=new Thickness(12,7,0,3);Add(screen,toc,Dock.Left);
        ai=Float(AskPanel(),Paper,13,20);ai.Width=385;ai.Margin=new Thickness(0,7,12,3);ai.Visibility=Visibility.Collapsed;Add(screen,ai,Dock.Right);
        var middle=new DockPanel();caption=T("",23,Ink,true);caption.MaxHeight=90;caption.TextTrimming=TextTrimming.CharacterEllipsis;caption.HorizontalAlignment=HorizontalAlignment.Center;caption.Margin=new Thickness(6,20,6,20);
        Add(middle,caption);
        var bar=new DockPanel();star=Btn("书签",Bookmark);
        Add(bar,Btn("‹ 上章",()=>Navigate(book.Index-1,false)),Dock.Left);
        Add(bar,Btn("下章 ›",()=>Navigate(book.Index+1,true)),Dock.Right);
        var controls=Row(star,Btn("笔记",()=>Annotate(false)));controls.HorizontalAlignment=HorizontalAlignment.Center;Add(bar,controls);
        bar.Margin=new Thickness(6,9,6,9);Add(middle,bar,Dock.Bottom);
        prose=new RichTextBox{BorderThickness=new Thickness(0),IsReadOnly=true,IsDocumentEnabled=true,Background=Brushes.Transparent,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,IsReadOnlyCaretVisible=false};
        var cm=new ContextMenu();
        foreach(string op in new[]{"解读选文","追溯剧情","人物与道具","自由提问","加入档案","高亮","笔记","复制"}){
            var item=new MenuItem{Header=op};item.Click+=(s,e)=>{
                if(op=="复制")prose.Copy();else if(op=="高亮"||op=="笔记")Annotate(op=="高亮");
                else if(op=="加入档案")ManualFact();else SelectForAI(op);
            };cm.Items.Add(item);
        }
        prose.ContextMenu=cm;
        prose.PreviewMouseLeftButtonUp+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{if(!prose.Selection.IsEmpty&&prose.IsMouseOver){cm.PlacementTarget=prose;cm.IsOpen=true;}}));
        prose.PreviewMouseWheel+=(s,e)=>{if(lib.Pref.Paged){e.Handled=true;Page(e.Delta<0);}};
        Add(middle,prose);reading=Float(middle,Surface,0,21);reading.Margin=new Thickness(11,7,11,3);Add(screen,reading);
        if(ActualWidth<1080)toc.Visibility=Visibility.Collapsed;
        ai.MaxWidth=Math.Max(370,ActualWidth-330);
        Render();RefreshList();
    }
    void Flip(Border target){
        target.Visibility=target.IsVisible?Visibility.Collapsed:Visibility.Visible;
        if(target.Visibility==Visibility.Visible&&ActualWidth<1090)(target==ai?toc:ai).Visibility=Visibility.Collapsed;
        if(target==ai&&ai.IsVisible)input.Focus();
    }
    string Spaced(string s){return lib.Pref.Spacing==0?s:Regex.Replace(s,@"(?<=\S)(?=\S)",new string('\u200A',lib.Pref.Spacing));}
    string Selection(){return prose.Selection.Text.Replace("\u200A","").Replace("\r","").Trim();}
    void Render(){
        var p=lib.Pref;var c=Current;var paper=C(Surface);
        var color=((SolidColorBrush)paper).Color;
        bool dark=color.R*0.3+color.G*0.6+color.B*0.1<132;
        reading.Background=paper;caption.Foreground=C(dark?"#E4E5E1":Ink);
        caption.Text=book.Sections?"第 "+(book.Index+1)+" 节  ·  "+c.Title:c.Title;
        string textBody=c.Body;
        int split=c.Body.IndexOf('\n');
        if(split>0&&split<100&&c.Title.EndsWith(" "+c.Body.Substring(0,split),StringComparison.Ordinal))textBody=c.Body.Substring(split+1);
        double inset=Math.Min(p.Margin,Math.Max(10,(ActualWidth-735)/2));
        var doc=new FlowDocument{FontFamily=new FontFamily(p.Font),PagePadding=new Thickness(inset,5,inset,30),FontSize=p.Size,LineHeight=p.Size*p.Line/10.0,Foreground=caption.Foreground,TextAlignment=TextAlignment.Left};
        int offset=c.Body.Length-textBody.Length;var marks=book.Marks.Where(x=>x.Index==book.Index&&x.Highlight).ToList();
        foreach(string paragraph in textBody.Split('\n')){
            var para=new Paragraph{TextIndent=p.Size*2,Margin=new Thickness(0,0,0,p.Size*.42)};
            int at=0;
            foreach(var m in marks.OrderBy(m=>m.Offset)){
                int a=Math.Max(0,m.Offset-offset),z=Math.Min(paragraph.Length,m.Offset+m.Quote.Length-offset);
                if(z<=a||z<=at)continue;
                a=Math.Max(a,at);para.Inlines.Add(new Run(Spaced(paragraph.Substring(at,a-at))));
                para.Inlines.Add(new Run(Spaced(paragraph.Substring(a,z-a))){Background=C(dark?"#615427":"#F6E4A3")});at=z;
            }
            para.Inlines.Add(new Run(Spaced(paragraph.Substring(at))));doc.Blocks.Add(para);offset+=paragraph.Length+1;
        }
        prose.Document=doc;
        int serial=++renderSerial;double fraction=book.Offset;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle,new Action(()=>{if(serial==renderSerial&&book!=null){prose.UpdateLayout();prose.ScrollToVerticalOffset(fraction*Math.Max(0,prose.ExtentHeight-prose.ViewportHeight));
            if(fraction>0.001&&fraction<0.999&&book.ResumeChar>0){
                var pos=doc.ContentStart.GetPositionAtOffset(book.ResumeChar);
                if(pos!=null){var rect=pos.GetCharacterRect(LogicalDirection.Forward);if(!rect.IsEmpty)prose.ScrollToVerticalOffset(Math.Max(0,prose.VerticalOffset+rect.Y));}
            }}}));
        UpdateStar();UpdateInfo();
    }
    void UpdateInfo(){
        string msg="第 "+Current.N+" 章    ·    进度 "+book.Current+"    ·    防剧透至第 "+book.Safe+" 章";
        if(book.Valid<book.Count)msg+="    ·    第 "+(book.Valid+1)+" 章起编号异常，需在目录中校对";
        Info(book.Sections?"按目录或文本分段    ·    "+msg.Replace("章","节"):msg);
    }
    void UpdateStar(){star.Content=book.Marks.Any(m=>m.Index==book.Index&&m.Quote==""&&m.Note=="")?"★ 已收藏":"☆ 书签";}
    void Bookmark(){
        var m=book.Marks.Find(x=>x.Index==book.Index&&x.Quote==""&&x.Note=="");
        if(m!=null)book.Marks.Remove(m);else book.Marks.Add(new Mark{Index=book.Index});
        UpdateStar();SavePosition();RefreshList();
    }
    void Annotate(bool high){
        string q=Selection();if(high&&q==""){Info("请先选择要高亮的文字。");return;}
        string before=new TextRange(prose.Document.ContentStart,prose.Selection.Start).Text.Replace("\r","").Replace("\u200A","");
        var note=Field("",115);
        if(!high&&!Edit("添加笔记",Stack(T("第 "+Current.N+" 章   "+Short(q,75)),note),()=>note.Text.Trim()!=""))return;
        SavePosition();book.Marks.Add(new Mark{Index=book.Index,Quote=q,Note=note.Text.Trim(),Highlight=high,Offset=before.Length+Math.Max(0,Current.Body.Length-new TextRange(prose.Document.ContentStart,prose.Document.ContentEnd).Text.Replace("\r","").Replace("\u200A","").TrimEnd('\n').Length)});
        lib.Save(book);RefreshList();Render();
    }
    DockPanel Contents(){
        var p=new DockPanel();mode=Choices(new[]{"章节目录","书签","笔记与高亮","搜索已读原文"},"章节目录");Add(p,mode);
        find=Field();find.ToolTip="按章号、标题或关键词查找";Add(p,find);
        revealTitles=new CheckBox{IsChecked=lib.Pref.ShowUnreadTitles,Content="显示未读章节标题",Margin=new Thickness(7,9,5,9),ToolTip="仅显示目录标题，AI 防剧透范围保持不变"};
        revealTitles.Click+=(s,e)=>{lib.Pref.ShowUnreadTitles=revealTitles.IsChecked==true;lib.SaveSettings();RefreshList();};Add(p,revealTitles,Dock.Bottom);
        var clear=Btn("章节校对",Correct);clear.Visibility=book.Valid==book.Count?Visibility.Collapsed:Visibility.Visible;Add(p,clear,Dock.Bottom);
        chapters=new ListBox{BorderThickness=new Thickness(0),Background=C(PanelBg),Foreground=C(Ink),Padding=new Thickness(2)};
        ScrollViewer.SetHorizontalScrollBarVisibility(chapters,ScrollBarVisibility.Disabled);
        var item=new FrameworkElementFactory(typeof(TextBlock));item.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding());item.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);item.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);item.SetValue(FrameworkElement.MaxHeightProperty,46d);chapters.ItemTemplate=new DataTemplate{VisualTree=item};
        Add(p,chapters);mode.SelectionChanged+=(s,e)=>RefreshList();find.TextChanged+=(s,e)=>RefreshList();
        chapters.PreviewMouseLeftButtonUp+=(s,e)=>{if(ItemsControl.ContainerFromElement(chapters,e.OriginalSource as DependencyObject)!=null)GoToList();};
        chapters.KeyDown+=(s,e)=>{if(e.Key==Key.Enter)GoToList();};return p;
    }
    List<Mark> shownMarks=new List<Mark>();
    void GoToList(){
        if(busy)return;
        int i=chapters.SelectedIndex;if(i<0||i>=shown.Count)return;
        if(mode.SelectedIndex==2){
            var m=shownMarks[i];var note=Field(m.Note,110);var d=Stack(T(Short(m.Quote,150)),note);
            bool del=false;var button=Btn("删除此记录",()=>{if(Yes("删除这条记录？")){del=true;Window.GetWindow(d).DialogResult=true;}});d.Children.Add(button);
            if(Edit("笔记与高亮",d,()=>true,475,390,"保存并定位")){
                if(del)book.Marks.Remove(m);else m.Note=note.Text;
                SavePosition();Navigate(m.Index,false);RefreshList();
                if(!del)Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
                    int off=0;foreach(Paragraph para in prose.Document.Blocks){
                        int len=new TextRange(para.ContentStart,para.ContentEnd).Text.Replace("\u200A","").Length+1;
                        if(off+len>m.Offset){para.BringIntoView();break;}off+=len;
                    }
                }));
            }
        }else if(mode.SelectedIndex==3)Preview(shown[i]+1,book.Safe,find.Text);
        else Navigate(shown[i],false);
    }
    void RefreshList(){
        shown.Clear();shownMarks.Clear();var lines=new List<string>();string term=find.Text.Trim();
        if(mode.SelectedIndex==2){
            foreach(var m in book.Marks.Where(x=>(x.Note!=""||x.Quote!="")&&x.Index<book.Current&&(x.Quote+x.Note).Contains(term))){
                shown.Add(m.Index);shownMarks.Add(m);lines.Add("第"+book.Chapters[m.Index].N+"章  "+Short(m.Note==""?m.Quote:m.Note,12));}
        }else for(int i=0;i<book.Count;i++){
            var c=book.Chapters[i];string title=revealTitles.IsChecked==true||i<book.Safe||i==book.Index||i+1==book.Current?(book.Sections?(i+1)+"  ·  "+c.Title:c.Title):(book.Sections?"分段 "+c.N:"第"+c.N+"章");
            if(mode.SelectedIndex==1&&!book.Marks.Any(m=>m.Index==i&&m.Quote==""&&m.Note==""))continue;
            if(mode.SelectedIndex==3){
                if(i>=book.Safe||term==""||!c.MightContain(term)||!c.Body.Contains(term))continue;
                title="第"+c.N+"章  "+Short(c.Body.Substring(Math.Max(0,c.Body.IndexOf(term,StringComparison.Ordinal)-3)),12);
            }else if(!title.Contains(term)&&!c.N.ToString().Contains(term))continue;
            shown.Add(i);lines.Add(title);
        }
        chapters.ItemsSource=lines;
        int index=shown.IndexOf(book.Index);chapters.SelectedIndex=index;
        if(index>=0)chapters.ScrollIntoView(lines[index]);
    }
    void Navigate(int target,bool continuous){
        if(target<0||target>=book.Count||busy)return;
        SavePosition();book.Advance(target,continuous);lib.Save(book);Render();RefreshList();RefreshChat();
    }
    void Progress(){
        if(busy)return;var n=Field(book.Current.ToString());var done=new CheckBox{Content=book.Sections?"此节已读完":"此章已读完",IsChecked=book.Current<=book.Safe,Margin=new Thickness(6,12,6,12)};
        if(Edit("阅读进度",Stack(T(book.Sections?"读到目录第几节":"读到第几章"),n,done,T(book.Sections?"按目录或文本分段计数，序号与原文章号可能不同。":"未读完时，AI 只能检索到上一章。",13,Gray)),()=>{
            int k;if(!int.TryParse(n.Text,out k))return false;book.SetProgress(k,done.IsChecked==true);return true;
        },400,270)){
            if(pending!=null&&pending.Owner==book&&book.Safe<pending.OriginalSafe)pending.Temporary=false;
        ResetQuestion();book.Index=book.Current-1;book.Offset=0;book.ResumeChar=0;lib.Save(book);Reader();
        }
    }
    void Correct(){
        if(busy)return;
        int idx=book.Index;
        if(idx<book.Valid){Alert("连续唯一的编号到第 "+book.Valid+" 章。请先在目录选中需校对的章节。");return;}
        var label=T("原文标题  "+Current.Title);var n=Field(Current.N.ToString());
        var info=T("仅在核对原文后调整。安全范围只开放从第 1 章起连续、唯一的编号。",13,Gray);
        if(Edit("校对当前章节",Stack(label,T("实际章号"),n,info),()=>{
            int x;if(!int.TryParse(n.Text,out x)||x<1)return false;
            if(x<=book.Valid)throw new Exception("不能与已核实章节重复。");
            book.Corrections[idx.ToString()]=x;book.Check();lib.Save(book);return true;
        })){Reader();}
    }
    void Preview(int number,int limit,string search=""){
        if(number<1||number>limit||number>book.Valid)return;
        var c=book.Chapters[number-1];var box=Field(c.Body,90);box.Height=double.NaN;box.IsReadOnly=true;box.FontSize=18;box.FontFamily=new FontFamily(lib.Pref.Font);box.VerticalContentAlignment=VerticalAlignment.Top;
        var d=Dialog(c.Title+"  ·  原文预览",780,670,box);d.Loaded+=(s,e)=>{if(search!=""){int i=box.Text.IndexOf(search,StringComparison.Ordinal);if(i>=0){box.Focus();box.Select(i,search.Length);box.ScrollToLine(box.GetLineIndexFromCharacterIndex(i));}}};d.ShowDialog();
    }
    void Page(bool forward){
        if(forward){if(prose.VerticalOffset>=Math.Max(0,prose.ExtentHeight-prose.ViewportHeight)-2)Navigate(book.Index+1,true);else prose.PageDown();}
        else if(prose.VerticalOffset<=1){if(book.Index>0){Navigate(book.Index-1,false);Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>prose.ScrollToEnd()));}}else prose.PageUp();
    }
    void Keys(object s,KeyEventArgs e){
        if(book==null||busy)return;
        if(e.Key!=Key.F11&&e.Key!=Key.Escape&&(Keyboard.FocusedElement is TextBox||Keyboard.FocusedElement is PasswordBox))return;
        if(e.Key==Key.F11||e.Key==Key.Escape&&immersive){
            immersive=!immersive;WindowStyle=immersive?WindowStyle.None:WindowStyle.SingleBorderWindow;
            WindowState=immersive?WindowState.Maximized:WindowState.Normal;
            screen.Children[0].Visibility=statusBar.Visibility=immersive?Visibility.Collapsed:Visibility.Visible;
            if(immersive)toc.Visibility=ai.Visibility=Visibility.Collapsed;
        }else if(e.Key==Key.B&&Keyboard.Modifiers==ModifierKeys.Control)Bookmark();
        else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){toc.Visibility=Visibility.Visible;mode.SelectedIndex=3;find.Focus();}
        else if(e.Key==Key.PageDown||e.Key==Key.Right)Page(true);
        else if(e.Key==Key.PageUp||e.Key==Key.Left)Page(false);
        else return;e.Handled=true;
    }
    void ApplyPalette(){
        Palette(lib.Pref.Paper);Background=C(Paper);
        if(book==null){Shelf();return;}
        SavePosition();
        bool left=toc.Visibility==Visibility.Visible,right=ai.Visibility==Visibility.Visible;
        string draft=input.Text,clip=selected,attachment=attached.Text;
        bool graphTask=extractRelations;int a=from,z=to,l=once,sc=selectionChapter,st=first,en=last;bool full=fullScan;
        Reader();
        toc.Visibility=left?Visibility.Visible:Visibility.Collapsed;
        ai.Visibility=right?Visibility.Visible:Visibility.Collapsed;
        input.Text=draft;selected=clip;attached.Text=attachment;
        extractRelations=graphTask;from=a;to=z;once=l;selectionChapter=sc;first=st;last=en;fullScan=full;UpdateScope();
    }
    void Settings(){
        if(busy)return;
        var p=lib.Pref;
        var fonts=Choices(Fonts.SystemFontFamilies.Select(x=>x.Source).OrderBy(x=>x),p.Font);
        var size=Field(p.Size.ToString());var space=Field(p.Spacing.ToString());var line=Field(p.Line.ToString());var margin=Field(p.Margin.ToString());
        var color=Field(p.Paper);var paging=Choices(new[]{"连续滚动","滚轮翻页"},p.Paged?"滚轮翻页":"连续滚动");
        var read=Stack(T("全局主题与排版",18,Ink,true),T("字体"),fonts,T("字号  13–42"),size,T("字间距  0–4"),space,T("行高  12–30（18 为 1.8 倍）"),line,T("左右边距  8–180"),margin,paging,T("全局背景色"),Row(Btn("雾白",()=>color.Text="#F3F6F8"),Btn("暖白",()=>color.Text="#FAF7EF"),Btn("护眼",()=>color.Text="#E5EFDF"),Btn("夜间",()=>color.Text="#202825")),color,T("F11 全屏    Ctrl+B 书签    Ctrl+F 搜索    ← → 翻页",13,Gray));
        var name=Field(p.Provider);var url=Field(p.Url);var model=Field(p.Model);
        var key=new PasswordBox{Password=lib.Secret,Padding=new Thickness(7),Margin=new Thickness(3)};
        var stream=new CheckBox{Content="流式回答",IsChecked=p.Stream,Margin=new Thickness(6)};
        var service=Stack(T("OpenAI 兼容接口",18,Ink,true),T("服务商"),name,T("Base URL"),url,T("模型名称"),model,T("API Key"),key,stream,T("调用时会向该地址发送问题、必要的上下文与原文片段。密钥仅保存在此 Windows 用户下。",13,Gray));
        url.TextChanged+=(s,e)=>key.Clear();
        Action saveApi=()=>{
            if(url.Text.Trim()!="")Client.Endpoint(url.Text.Trim());
            bool rekey=p.Url!=url.Text.Trim()||lib.Secret!=key.Password.Trim();p.Provider=name.Text.Trim();p.Url=url.Text.Trim();p.Model=model.Text.Trim();p.Stream=stream.IsChecked==true;if(rekey)lib.Key(key.Password.Trim());lib.SaveSettings();
        };
        var test=Btn("保存并测试连接",()=>{});service.Children.Add(test);
        test.Click+=async (s,e)=>{
            try{saveApi();test.IsEnabled=false;service.IsEnabled=false;test.Content="连接中…";
                await new Client(lib).Call("设置","测试","仅回复 OK","OK",CancellationToken.None);test.Content="连接成功";
            }catch(Exception ex){test.Content="重试连接";Alert(ex.Message);}finally{test.IsEnabled=true;service.IsEnabled=true;}
        };
        service.Children.Add(Btn("调用记录",Logs));
        var tabs=new TabControl();tabs.Items.Add(new TabItem{Header="  阅读  ",Content=read});tabs.Items.Add(new TabItem{Header="  AI 服务  ",Content=service});
        if(Edit("设置",tabs,()=>{
            int a=int.Parse(size.Text),b=int.Parse(space.Text),c=int.Parse(line.Text),d=int.Parse(margin.Text);
            if(a<13||a>42||b<0||b>4||c<12||c>30||d<8||d>180||!Regex.IsMatch(color.Text,@"^#[0-9a-fA-F]{6}$"))throw new Exception("请检查数值或六位颜色代码。");
            saveApi();p.Font=fonts.Text;p.Paged=paging.SelectedIndex==1;p.Size=a;p.Spacing=b;p.Line=c;p.Margin=d;p.Paper=color.Text;lib.SaveSettings();return true;
        },505,740)){ApplyPalette();}
    }
}
}
