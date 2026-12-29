using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Shiye {
partial class Desk:Window {
    static string home=AppDomain.CurrentDomain.BaseDirectory;
    const string Ink="#22372F", Green="#206347", Light="#E4F0E8", Gray="#64786F", Paper="#FCFDFB", PanelBg="#F1F5F1",Rule="#DDE6DF";
    Library lib; Book book; bool busy; CancellationTokenSource cancellation;
    TextBlock status; DockPanel screen; StackPanel toolbar; Border statusBar;
    public static TextBlock T(string s,double size=14,string color=Ink,bool bold=false){
        return new TextBlock{Text=s,FontSize=size,Foreground=C(color),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Margin=new Thickness(5,4,5,4)};
    }
    static StackPanel Stack(params UIElement[] children){var p=new StackPanel();foreach(var c in children)p.Children.Add(c);return p;}
    static StackPanel Row(params UIElement[] children){var p=Stack(children);p.Orientation=Orientation.Horizontal;return p;}
    static Border Box(UIElement child,string bg=Paper,int pad=10,int radius=0){
        return new Border{Child=child,Background=C(bg),Padding=new Thickness(pad),CornerRadius=new CornerRadius(radius)};}
    static ScrollViewer Scroll(UIElement element){return new ScrollViewer{Content=element,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};}
    static Button Btn(string label,Action click,bool primary=false,bool flat=false){
        var b=new Button{Content=label,Foreground=C(primary?OnAccent:Ink),Background=C(primary?Accent:flat?"Transparent":FieldBg),
            BorderBrush=C(primary?Green:flat?"Transparent":Rule),Padding=new Thickness(12,7,12,7),Margin=new Thickness(3),VerticalAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand};
        b.Click+=(s,e)=>click();return b;
    }
    static TextBox Field(string value="",int height=35){
        return new TextBox{Text=value,MinWidth=60,Height=height,FontSize=14,Padding=new Thickness(8,5,8,4),Margin=new Thickness(3),BorderBrush=C(Rule),Foreground=C(Ink),AcceptsReturn=height>44,TextWrapping=height>44?TextWrapping.Wrap:TextWrapping.NoWrap,VerticalScrollBarVisibility=height>44?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled,VerticalContentAlignment=height>44?VerticalAlignment.Top:VerticalAlignment.Center};
    }
    static ComboBox Choices(IEnumerable<string> items,string current){
        var c=new ComboBox{ItemsSource=items.ToList(),Margin=new Thickness(3),Padding=new Thickness(6),MinWidth=80,MinHeight=32,MaxDropDownHeight=360};
        c.SelectedItem=current;if(c.SelectedIndex<0)c.SelectedIndex=0;return c;
    }
    static void Add(DockPanel p,UIElement element,Dock dock=Dock.Top){DockPanel.SetDock(element,dock);p.Children.Add(element);}
    static DockPanel Bar(UIElement left,UIElement right){var p=new DockPanel();Add(p,right,Dock.Right);Add(p,left);return p;}
    static void Alert(string s){MessageBox.Show(s,"拾页",MessageBoxButton.OK,MessageBoxImage.Information);}
    static bool Yes(string s){return MessageBox.Show(s,"拾页",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes;}
    static string Short(string s,int len){return s.Length>len?s.Substring(0,len)+"…":s;}
    void Info(string s){status.Text=s;}
    Window Dialog(string name,int width,int height,UIElement content){
        var modal=new Window{Icon=Icon,Title=name+"  ·  拾页",Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=width,Height=height,MinWidth=Math.Min(380,width),MinHeight=Math.Min(260,height),MaxHeight=SystemParameters.WorkArea.Height-16,MaxWidth=SystemParameters.WorkArea.Width-12,FontFamily=FontFamily,FontSize=14,Content=Box(content,Paper,18),Background=C(Paper),ShowInTaskbar=false};modal.SourceInitialized+=(s,e)=>WindowTint(modal);return modal;
    }
    bool Edit(string title,UIElement fields,Func<bool> accept,int width=440,int height=330,string ok="保存"){
        var p=new DockPanel();var d=Dialog(title,width,height,p);
        var actions=Row(Btn("取消",()=>d.Close()),Btn(ok,()=>{try{if(accept())d.DialogResult=true;}catch(Exception ex){Alert(ex.Message);}},true));
        actions.HorizontalAlignment=HorizontalAlignment.Right;
        Add(p,actions,Dock.Bottom);Add(p,Scroll(fields));return d.ShowDialog()==true;
    }
    [STAThread] public static void Main(string[] args){
        if(args.Contains("--make-icon")){Art.SaveIcon(Path.Combine(home,"Shiye.ico"));return;}
        var a=new Application();
        if(args.Contains("--verify-fix")){
            try{Theme(a);VerifyFix();}
            catch(Exception err){Environment.ExitCode=1;File.WriteAllText(Path.Combine(home,"fix-checks.txt"),"FAIL "+err);}
            return;
        }
        Theme(a);
        if(args.Contains("--apply-fix")){ApplyUpdate();return;}
        if(args.Contains("--check")){CheckRun();return;}
        bool fresh;
        using(var mutex=new Mutex(true,"Local\\Shiye_"+home.ToUpperInvariant().GetHashCode(),out fresh)){
            if(!fresh){if(!args.Contains("--prepare"))Alert("此目录下的拾页已经打开。");Environment.ExitCode=2;return;}
            try{
                var folder=Path.Combine(home,"data");
                if(args.Contains("--prepare")){
                    var project=Directory.GetParent(home.TrimEnd('\\'));
                    if(project==null||!File.Exists(Path.Combine(project.FullName,"tools","reader.py")))throw new IOException("未找到旧项目。");
                    using(var l=new Library(folder)){
                        string errors=l.Migrate(project.FullName);
                        if(errors!="")throw new IOException(errors);
                    }
                    return;
                }
                var desk=new Desk(new Library(folder));
                a.DispatcherUnhandledException+=(s,e)=>{e.Handled=true;Alert(e.Exception.Message);};
                a.Run(desk);
            }catch(Exception ex){Environment.ExitCode=1;if(!args.Contains("--prepare"))Alert("启动失败。请将程序放在可写目录。\n"+ex.Message);}
        }
    }
    public Desk(Library l){
        lib=l;Palette(lib.Pref.Paper);Icon=Art.Logo(64);SourceInitialized+=(s,e)=>WindowTint(this);Title="拾页  ·  小说阅读助手";FontFamily=new FontFamily("Microsoft YaHei UI");FontSize=14;
        Width=Math.Min(1280,SystemParameters.WorkArea.Width);Height=Math.Min(858,SystemParameters.WorkArea.Height);
        MinWidth=900;MinHeight=610;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=C(Paper);
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        PreviewKeyDown+=Keys;
        Closing+=(s,e)=>{if(busy||Running){Stop();e.Cancel=true;Info("正在结束任务，请稍后再关闭。");return;}SavePosition();};
        var autosave=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(25)};
        autosave.Tick+=(s,e)=>{if(!busy&&book!=null&&IsActive)SavePosition();};
        Deactivated+=(s,e)=>{if(!busy&&book!=null)SavePosition();};
        Closed+=(s,e)=>{autosave.Stop();lib.Dispose();};autosave.Start();
        SizeChanged+=(s,e)=>{if(book!=null&&ai!=null&&toc!=null){ai.MaxWidth=Math.Max(365,ActualWidth-330);if(ActualWidth<1090&&ai.IsVisible)toc.Visibility=Visibility.Collapsed;}};
        Loaded+=async (s,e)=>{
            Shelf();
            if(lib.Books.Count==0){
                var root=Directory.GetParent(home.TrimEnd('\\'));
                if(root!=null&&File.Exists(Path.Combine(root.FullName,"tools","reader.py")))await Migrate(root.FullName);
            }
        };
    }
    void Frame(UIElement top){
        screen=new DockPanel{Background=C(Surface)};
        var line=Float(top,Paper,8,19);line.Margin=new Thickness(12,10,12,3);Add(screen,line);
        status=T("",12,Gray);statusBar=Box(status,Surface,2);statusBar.Margin=new Thickness(11,0,11,3);Add(screen,statusBar,Dock.Bottom);Content=screen;
    }
    void Shelf(){
        if(busy)return; SavePosition();book=null;reading=null;
        if(pending!=null)pending.Temporary=false;
        var brand=Row(new Image{Source=Art.Logo(96),Width=35,Height=35,Margin=new Thickness(8,0,4,0)},T("拾页",20,Ink,true));
        var search=Field();search.Width=195;search.ToolTip="搜索书名";
        var searchBar=Row(Glyph("\uE721",15,Gray),search);
        Frame(Bar(brand,Row(searchBar,Btn("＋  导入书籍",ImportFiles,true))));
        var panel=new DockPanel();var list=new WrapPanel();
        var sort=Choices(new[]{"最近阅读","按书名","按阅读进度"},"最近阅读");
        var category=Choices(new[]{"全部分类"}.Concat(lib.Books.Select(x=>x.Category).Distinct()),"全部分类");
        var count=T("",14,Gray);
        var side=new DockPanel();var body=Float(side,PanelBg,13,22);body.Width=194;body.Margin=new Thickness(12,9,4,4);Add(screen,body,Dock.Left);
        var header=Bar(Row(T("我的书架",23,Ink,true),count),sort);header.Margin=new Thickness(1,12,4,16);
        var featured=lib.Books.OrderByDescending(b=>b.Last).FirstOrDefault();
        var collection=Stack();
        if(featured!=null)collection.Children.Add(Spotlight(featured));
        collection.Children.Add(header);collection.Children.Add(list);Add(panel,Scroll(collection));
        var main=Box(panel,Surface,0);main.Margin=new Thickness(24,10,22,2);Add(screen,main);
        Action refresh=()=>{
            list.Children.Clear();var titles=lib.Books.Where(b=>b.Name.IndexOf(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0&&(category.SelectedIndex==0||b.Category==(string)category.SelectedItem));
            titles=sort.SelectedIndex==1?titles.OrderBy(b=>b.Name):sort.SelectedIndex==2?titles.OrderByDescending(b=>b.Safe/(double)Math.Max(1,b.Count)):titles.OrderByDescending(b=>b.Last);
            count.Text="  "+titles.Count()+" 本";
            if(featured!=null)collection.Children[0].Visibility=search.Text==""&&category.SelectedIndex==0?Visibility.Visible:Visibility.Collapsed;
            foreach(var b in titles)list.Children.Add(Card(b));
            if(!titles.Any())list.Children.Add(Stack(T(lib.Books.Count==0?"导入 EPUB 或 TXT，开始阅读。":"没有匹配的书籍",16,Gray),Btn("导入本地书籍",ImportFiles)));
        };
        Add(side,Stack(T("  书库",12,Gray),Nav("全部书籍","\uE8F1",()=>{category.SelectedIndex=0;search.Clear();refresh();},true),
            Nav("继续阅读","\uE768",()=>{if(featured!=null)Open(featured);else ImportFiles();}),
            new Border{Height=22},T("  分类",12,Gray),category));
        Add(side,Stack(Nav("调用记录","\uE81C",Logs),Nav("数据管理","\uE8B7",DataTools),Nav("设置","\uE713",Settings)),Dock.Bottom);
        side.Children.Add(new Border());
        search.TextChanged+=(s,e)=>refresh();sort.SelectionChanged+=(s,e)=>refresh();category.SelectionChanged+=(s,e)=>refresh();refresh();
        Info(Running?"AI 正在后台处理，结果将保存至原对话。":"");
    }
    UIElement Spotlight(Book b){
        var scene=new Grid{Height=192,Margin=new Thickness(3,0,9,6)};
        scene.Children.Add(Art.Hills(night));
        string label=b.Sections?"节":"章";
        var title=T(Short(b.Name,18),27,night?"#FFFFFF":"#173F3A",true);title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
        var body=Stack(T("继续阅读",13,night?"#D8EBE5":"#375F5D",true),title,T("第 "+b.Current+" "+label+"   /   共 "+b.Count+" "+label,14,night?"#E4F0E9":"#28534D"),new Border{Height=10},
            Row(Btn("  打开阅读  › ",()=>Open(b),true),Btn("AI 助手",()=>Open(b,true))));
        body.Margin=new Thickness(26,0,115,0);body.VerticalAlignment=VerticalAlignment.Center;scene.Children.Add(body);
        return scene;
    }
    UIElement Card(Book b){
        var thumb=Box(T(Short(b.Name,18),22,"#F8F8EF",true),"#315648",13,10);
        thumb.Height=198;thumb.Width=143;thumb.Cursor=Cursors.Hand;thumb.HorizontalAlignment=HorizontalAlignment.Left;
        thumb.Background=new LinearGradientBrush(RGB("#619D97"),RGB("#193946"),60);
        thumb.Effect=new System.Windows.Media.Effects.DropShadowEffect{Color=RGB("#0B252A"),BlurRadius=13,ShadowDepth=4,Opacity=.19};
        thumb.Margin=new Thickness(5,7,0,12);
        try{
            if(b.Extension==".epub"){
                byte[] source=Parser.ReadCover(lib.Source(b));
                if(source!=null)using(var ms=new MemoryStream(source)){
                    var im=new BitmapImage();im.BeginInit();im.CacheOption=BitmapCacheOption.OnLoad;im.StreamSource=ms;im.DecodePixelWidth=340;im.EndInit();thumb.Padding=new Thickness(0);thumb.Child=null;thumb.Background=new ImageBrush(im){Stretch=Stretch.UniformToFill};
                }
            }
        }catch{}
        thumb.MouseLeftButtonUp+=(s,e)=>Open(b);
        var line=T(b.Name,15,Ink,true);line.TextWrapping=TextWrapping.NoWrap;line.TextTrimming=TextTrimming.CharacterEllipsis;line.ToolTip=b.Name;
        var more=Btn("···",()=>BookOptions(b),false,true);more.Padding=new Thickness(5,2,5,2);
        var name=Bar(line,more);
        var percent=Math.Min(1,b.Safe/(double)Math.Max(1,b.Count));
        var track=Box(new Border{Width=143*percent,Background=C(Green),CornerRadius=new CornerRadius(3),HorizontalAlignment=HorizontalAlignment.Left},Rule,0,3);
        track.Height=4;track.Width=143;track.Margin=new Thickness(5,5,0,8);track.HorizontalAlignment=HorizontalAlignment.Left;
        var action=Btn("AI 助手",()=>Open(b,true),false,true);action.Padding=new Thickness(3);action.Foreground=C(Green);
        var cell=Stack(thumb,name,Bar(T("第 "+b.Current+(b.Sections?" 节":" 章"),12,Gray),action),track);
        cell.ToolTip=b.Category+"  "+b.Last;cell.Width=157;cell.Margin=new Thickness(0,0,26,18);return cell;
    }
    void BookOptions(Book b){
        var title=Field(b.Name);var cat=Field(b.Category);
        if(Edit("书籍信息",Stack(T("书名"),title,T("分类"),cat,T(b.Extension.Substring(1).ToUpper()+"    "+b.Count+" 章",13,Gray)),()=>{
            if(title.Text.Trim()=="")return false;b.Name=title.Text.Trim();b.Category=cat.Text.Trim()==""?"未分类":cat.Text.Trim();lib.Save(b);return true;
        }))Shelf();
    }
    async Task Work(string label,Func<Task> task){
        if(busy)return;busy=true;screen.IsEnabled=false;Info(label);try{await task();}
        catch(Exception ex){Alert(ex.Message);}finally{busy=false;screen.IsEnabled=true;}
    }
    async Task Migrate(string root){
        string msg="";await Work("正在复制本地书籍并建立章节索引…",async ()=>{msg=await Task.Run(()=>lib.Migrate(root));});Shelf();if(msg!="")Alert(msg);
    }
    async void ImportFiles(){
        var picker=new OpenFileDialog{Filter="小说|*.epub;*.txt",Multiselect=true};if(picker.ShowDialog()!=true)return;
        var errors=new List<string>();
        await Work("正在导入并建立索引…",async ()=>{foreach(var f in picker.FileNames)try{await Task.Run(()=>lib.Import(f));}catch(Exception ex){errors.Add(Path.GetFileName(f)+"  "+ex.Message);}});
        Shelf();if(errors.Count>0)Alert(string.Join("\n",errors));
    }
    async void Open(Book b,bool withAI=false){
        if(busy)return;
        await Work("正在打开 "+b.Name,async ()=>await Task.Run(()=>lib.Open(b)));
        if(b.Chapters==null)return;
        book=b;book.Last=DateTime.Now.ToString("yyyy-MM-dd HH:mm");lib.Save(b);Reader();if(withAI)Flip(ai);
    }
    void Logs(){
        var rows=lib.DB.Run("select value from records where id like 'log:%' order by id desc");
        var p=new DockPanel();Add(p,T("共 "+rows.Count+" 次调用",18,Ink,true));
        Add(p,new ListBox{ItemsSource=rows,Padding=new Thickness(6)});Dialog("调用记录",790,490,p).ShowDialog();
    }
    void DataTools(){
        if(Running){Alert("后台 AI 任务完成或停止后可管理书库。");return;}
        var p=Stack(T("拾页  1.2.0  ·  Windows x64",18,Ink,true),T(lib.Root,13,Gray));var d=Dialog("数据管理",505,390,p);
        p.Children.Add(Btn("迁移旧项目",async ()=>{using(var f=new System.Windows.Forms.FolderBrowserDialog()){if(f.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;d.Close();await Migrate(f.SelectedPath);}}));
        p.Children.Add(Btn("导出备份",()=>{
            var f=new SaveFileDialog{Filter="拾页备份|*.zip",FileName="拾页-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".zip"};
            if(f.ShowDialog()!=true)return;if(File.Exists(f.FileName)){Alert("请使用新文件名。");return;}
            if(f.FileName.StartsWith(lib.Files+"\\",StringComparison.OrdinalIgnoreCase)){Alert("请保存在书籍目录外。");return;}
            lib.Backup(f.FileName);Alert("备份已完成。");
        }));
        p.Children.Add(Btn("从备份恢复",()=>{
            var picker=new OpenFileDialog{Filter="拾页备份|*.zip"};if(picker.ShowDialog()!=true)return;
            if(!Yes("将切换到备份书库，现有书库保留在程序旁的旧数据目录。恢复后需重新输入密钥。"))return;
            string target=lib.Root,stage=target+"-restore-"+Guid.NewGuid().ToString("N"),old=target+"-old-"+DateTime.Now.ToString("yyyyMMddHHmmss");
            Library.Restore(picker.FileName,stage);
            lib.Dispose();try{
                Directory.Move(target,old);
                try{Directory.Move(stage,target);}catch{Directory.Move(old,target);throw;}
            }finally{lib=new Library(target);}
            d.Close();Shelf();Info("恢复完成，原数据保留在 "+old);
        }));
        p.Children.Add(Btn("打开数据目录",()=>System.Diagnostics.Process.Start("explorer.exe","\""+lib.Root+"\"")));
        p.Children.Add(T("备份含原文、笔记、对话及档案，不含 API 密钥。",13,Gray));d.ShowDialog();
    }
}
}
