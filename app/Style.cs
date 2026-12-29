using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Interop;
using System.Runtime.InteropServices;
namespace Shiye {
partial class Desk {
    const string FieldBg="field",Surface="surface",Accent="accent",OnAccent="onAccent";
    static Dictionary<string,SolidColorBrush> palette=new Dictionary<string,SolidColorBrush>();
    static bool night;
    static Color RGB(string value){return (Color)ColorConverter.ConvertFromString(value);}
    static Brush C(string value){SolidColorBrush found;if(palette.TryGetValue(value,out found))return found;return (Brush)new BrushConverter().ConvertFromString(value);}
    static Color Blend(Color a,string b,double f){
        Color q=RGB(b);return Color.FromRgb((byte)(q.R*f+a.R*(1-f)),(byte)(q.G*f+a.G*(1-f)),(byte)(q.B*f+a.B*(1-f)));
    }
    static void Tint(string key,Color value){
        palette[key]=new SolidColorBrush(value);
    }
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int data,int size);
    static void WindowTint(Window win){
        try{
            var handle=new WindowInteropHelper(win).Handle;if(handle==IntPtr.Zero)return;
            int flag=night?1:0;DwmSetWindowAttribute(handle,20,ref flag,4);
            var c=palette[Paper].Color;int color=c.R+c.G*256+c.B*65536;
            DwmSetWindowAttribute(handle,35,ref color,4);
            int corner=2;DwmSetWindowAttribute(handle,33,ref corner,4);
        }catch(EntryPointNotFoundException){}
    }
    static void Palette(string hex){
        Color root=RGB(hex);
        night=(root.R*.299+root.G*.587+root.B*.114)<138;
        string contrast=night?"#F3F6F7":"#192732";
        string tone=night?"#75E7C5":"#126956";
        Tint(Ink,RGB(contrast));Tint(Gray,Blend(root,contrast,.70));Tint(Green,RGB(tone));
        Tint(Accent,RGB(night?"#75E7C5":"#146C5B"));Tint(OnAccent,RGB(night?"#102A28":"#FFFFFF"));
        Tint(Light,Blend(root,tone,night?.21:.135));Tint(Rule,Blend(root,contrast,.14));
        Tint(Paper,Blend(root,"#FFFFFF",night?.022:.19));
        Tint(PanelBg,Blend(root,night?"#FFFFFF":"#536975",night?.058:.072));
        Tint(FieldBg,Blend(root,"#FFFFFF",night?.1:.60));Tint(Surface,root);
        var res=Application.Current.Resources;
        foreach(var k in new[]{Ink,Gray,Green,Accent,Light,Rule,Paper,PanelBg,FieldBg,Surface})res["tone"+k]=palette[k];
        res["TextTone"]=C(Ink);res["StrokeTone"]=C(Rule);res["CardTone"]=C(FieldBg);res["SelectTone"]=C(Light);res["AccentTone"]=C(Green);res["SmallTone"]=C(Gray);res["BaseTone"]=C(Paper);
        res[SystemColors.WindowBrushKey]=C(FieldBg);res[SystemColors.WindowTextBrushKey]=C(Ink);
        res[SystemColors.ControlTextBrushKey]=C(Ink);res[SystemColors.ControlBrushKey]=C(PanelBg);
        res[SystemColors.HighlightBrushKey]=C(Accent);res[SystemColors.HighlightTextBrushKey]=C(OnAccent);
        res[SystemColors.MenuBrushKey]=C(Paper);res[SystemColors.MenuTextBrushKey]=C(Ink);
        foreach(Window w in Application.Current.Windows)WindowTint(w);
    }
    static void Theme(Application a){
        a.Resources=(ResourceDictionary)XamlReader.Parse(@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style TargetType='Button'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
<Border x:Name='s' SnapsToDevicePixels='True' CornerRadius='16' BorderThickness='1' BorderBrush='{TemplateBinding BorderBrush}' Padding='{TemplateBinding Padding}' Background='{TemplateBinding Background}'>
<ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Border>
<ControlTemplate.Triggers>
<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='s' Property='BorderBrush' Value='{DynamicResource AccentTone}'/></Trigger>
<Trigger Property='IsPressed' Value='True'><Setter TargetName='s' Property='Opacity' Value='0.7'/></Trigger>
<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='s' Property='BorderBrush' Value='{DynamicResource AccentTone}'/></Trigger>
<Trigger Property='IsEnabled' Value='False'><Setter TargetName='s' Property='Opacity' Value='0.4'/></Trigger>
</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='TextBox'>
<Setter Property='CaretBrush' Value='{DynamicResource TextTone}'/>
<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'><Border x:Name='s' CornerRadius='11' BorderBrush='{DynamicResource StrokeTone}' Background='{DynamicResource CardTone}' BorderThickness='1'><ScrollViewer x:Name='PART_ContentHost' Margin='2,0'/></Border>
<ControlTemplate.Triggers><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='s' Property='BorderBrush' Value='{DynamicResource AccentTone}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='PasswordBox'><Setter Property='Background' Value='{DynamicResource CardTone}'/><Setter Property='Foreground' Value='{DynamicResource TextTone}'/><Setter Property='BorderBrush' Value='{DynamicResource StrokeTone}'/></Style>
<Style TargetType='CheckBox'><Setter Property='Foreground' Value='{DynamicResource TextTone}'/></Style>
<Style TargetType='ComboBoxItem'><Setter Property='Foreground' Value='{DynamicResource TextTone}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'>
<Border x:Name='row' Padding='12,8' CornerRadius='8' Background='Transparent'><ContentPresenter/></Border>
<ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='row' Property='Background' Value='{DynamicResource SelectTone}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ComboBox'><Setter Property='Foreground' Value='{DynamicResource TextTone}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'>
<Grid><ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen,RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}'>
<ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border CornerRadius='11' Background='{DynamicResource CardTone}' BorderBrush='{DynamicResource StrokeTone}' BorderThickness='1'><Path Stroke='{DynamicResource SmallTone}' StrokeThickness='1.6' Data='M0 0 L4 4 L8 0' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,12,0'/></Border></ControlTemplate></ToggleButton.Template></ToggleButton>
<ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' Margin='12,6,30,6' VerticalAlignment='Center'/>
<Popup x:Name='PART_Popup' IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' AllowsTransparency='True' Focusable='False'><Border CornerRadius='12' Background='{DynamicResource CardTone}' Padding='5' BorderBrush='{DynamicResource StrokeTone}' BorderThickness='1' MinWidth='{Binding ActualWidth,RelativeSource={RelativeSource TemplatedParent}}'><ScrollViewer MaxHeight='315'><ItemsPresenter/></ScrollViewer></Border></Popup>
</Grid></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ListBox'>
<Setter Property='ScrollViewer.CanContentScroll' Value='True'/>
<Setter Property='VirtualizingPanel.IsVirtualizing' Value='True'/>
<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBox'>
<Border x:Name='ChapterSurface' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'>
<ScrollViewer x:Name='PART_ScrollViewer' Focusable='False' CanContentScroll='True' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled' Background='Transparent'>
<ItemsPresenter/></ScrollViewer></Border></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ListBoxItem'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'>
<Border x:Name='item' CornerRadius='10' Padding='11,9' Background='Transparent' Margin='1,2'><ContentPresenter/></Border>
<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='item' Property='Background' Value='{DynamicResource CardTone}'/></Trigger>
<Trigger Property='IsSelected' Value='True'><Setter TargetName='item' Property='Background' Value='{DynamicResource SelectTone}'/><Setter Property='Foreground' Value='{DynamicResource AccentTone}'/><Setter Property='FontWeight' Value='SemiBold'/></Trigger></ControlTemplate.Triggers>
</ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ScrollBar'><Setter Property='Width' Value='9'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
<Grid Background='Transparent'><Track Name='PART_Track' IsDirectionReversed='True'><Track.DecreaseRepeatButton><RepeatButton Opacity='0' Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Margin='2' CornerRadius='4' Background='{DynamicResource SmallTone}' Opacity='0.48'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Opacity='0' Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton></Track></Grid>
</ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='TabControl'><Setter Property='Background' Value='{DynamicResource BaseTone}'/><Setter Property='BorderThickness' Value='0'/></Style>
<Style TargetType='TabItem'><Setter Property='Foreground' Value='{DynamicResource TextTone}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TabItem'><Border x:Name='tab' CornerRadius='12' Padding='16,8' Background='Transparent'><ContentPresenter ContentSource='Header'/></Border><ControlTemplate.Triggers><Trigger Property='IsSelected' Value='True'><Setter TargetName='tab' Property='Background' Value='{DynamicResource SelectTone}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>");
        Palette("#F3F6F8");
    }
    static Border Float(UIElement ui,string fill,int pad,int radius){
        var b=Box(ui,fill,pad,radius);b.BorderThickness=new Thickness(1);b.BorderBrush=C(Rule);b.Margin=new Thickness(7);return b;
    }
    static TextBlock Glyph(string glyph,double size=16,string color=Green){
        var t=T(glyph,size,color);t.FontFamily=new FontFamily("Segoe MDL2 Assets");return t;
    }
    static Button Nav(string text,string glyph,Action action,bool active=false){
        var btn=Btn("",action,false,true);
        btn.Content=Row(Glyph(glyph),T(text,14,active?Green:Ink,active));btn.HorizontalContentAlignment=HorizontalAlignment.Left;btn.Padding=new Thickness(10,4,10,4);
        if(active)btn.Background=C(Light);return btn;
    }
}
}
