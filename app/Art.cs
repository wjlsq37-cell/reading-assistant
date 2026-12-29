using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Collections.Generic;
using System.Windows.Controls;
namespace Shiye {
static class Art {
    static SolidColorBrush B(string hex){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));}
    static LinearGradientBrush G(string a,string b,double angle){return new LinearGradientBrush(B(a).Color,B(b).Color,angle);}
    static void Shape(DrawingContext c,Brush b,string path){c.DrawGeometry(b,null,Geometry.Parse(path));}
    public static BitmapSource Logo(int size){
        var v=new DrawingVisual();using(var dc=v.RenderOpen()){
            dc.PushTransform(new ScaleTransform(size/256d,size/256d));
            var tile=new Rect(6,6,244,244);
            dc.DrawRoundedRectangle(G("#39C7B2","#103854",66),new Pen(B("#806CEED5"),2),tile,57,57);
            dc.PushClip(new RectangleGeometry(tile,57,57));
            Shape(dc,G("#22B89D","#05516D",85),"M-20 155 Q70 52 145 100 Q224 137 265 48 L270 270 H-25 Z");
            Shape(dc,G("#6299E4D1","#04175B6B",45),"M0 212 Q185 117 256 150 V256 H0 Z");
            dc.DrawRoundedRectangle(null,new Pen(B("#50FFFFFF"),3),new Rect(9,9,238,238),54,54);
            Shape(dc,B("#5512303A"),"M28 88 L119 108 L204 68 L226 87 V190 Q167 181 128 214 Q96 193 28 193 Z");
            Shape(dc,G("#F4FFF3","#8DDBCE",60),"M31 84 Q80 80 124 111 V202 Q78 176 31 182 Z");
            Shape(dc,G("#9BDFD0","#FFFFFF",120),"M132 109 Q170 81 225 84 V182 Q173 178 132 202 Z");
            Shape(dc,G("#FFFFFF","#D0F2E7",35),"M43 60 Q87 58 124 94 L124 186 Q87 153 43 156 Z");
            Shape(dc,G("#FDFDF0","#BCF6DF",120),"M132 94 Q160 66 211 59 V156 Q159 160 132 186 Z");
            Shape(dc,G("#FFD984","#FFA854",75),"M171 72 Q183 66 195 64 V131 L183 122 L171 139 Z");
            dc.Pop();dc.Pop();
        }
        var bmp=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);bmp.Render(v);bmp.Freeze();return bmp;
    }
    public static void SaveIcon(string file){
        var entries=new List<byte[]>();int[] sizes={16,20,24,32,40,48,64,128,256};
        foreach(var n in sizes){
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(Logo(n)));
            using(var ms=new MemoryStream()){enc.Save(ms);entries.Add(ms.ToArray());}
        }
        using(var bw=new BinaryWriter(File.Create(file))){
            bw.Write((short)0);bw.Write((short)1);bw.Write((short)sizes.Length);
            int o=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++){
                bw.Write((byte)sizes[i]);bw.Write((byte)sizes[i]);bw.Write((short)0);bw.Write((short)1);bw.Write((short)32);bw.Write(entries[i].Length);bw.Write(o);o+=entries[i].Length;
            }
            foreach(var bytes in entries)bw.Write(bytes);
        }
    }
    public static Image Hills(bool night){
        var v=new DrawingVisual();using(var dc=v.RenderOpen()){
            dc.PushClip(new RectangleGeometry(new Rect(0,0,1100,218),25,25));
            dc.DrawRectangle(night?G("#182C38","#435358",20):G("#DCEFE9","#F9E6C9",16),null,new Rect(0,0,1100,218));
            dc.DrawEllipse(B(night?"#F6DFB4":"#FFF6D9"),null,new Point(838,73),40,40);
            var rnd=new Random(72);
            for(int i=0;i<5;i++){
                double level=96+32*i;var geo=new StreamGeometry();using(var ctx=geo.Open()){
                    ctx.BeginFigure(new Point(0,260),true,true);
                    double h=0;for(int x=0;x<=1104;x+=3){
                        h=h*.83+(rnd.NextDouble()-.5)*4;
                        double y=level+Math.Sin(x/68.0+i*1.3)*25+Math.Sin(x/29.0+i)*9+Math.Sin(x/12.0)*2+h-(x-800)*.048;
                        ctx.LineTo(new Point(x,y),true,false);
                    }ctx.LineTo(new Point(1104,260),true,false);
                }
                dc.DrawGeometry(B((night?new[]{"#45585B","#395359","#304950","#203E46","#153038"}:new[]{"#C7D8CA","#AACABB","#83B0A7","#54968F","#327772"})[i]),null,geo);
            }
            for(int i=0;i<4;i++){
                double x=688+i*31,y=48+Math.Cos(i*1.5)*12;
                dc.PushTransform(new TranslateTransform(x,y));Shape(dc,B(night?"#BCCDD0":"#486D68"),"M0 0 Q4 0 8 4 Q12 -1 19 -2 Q11 1 8 6 Q4 2 0 0");dc.Pop();
            }
            dc.DrawRectangle(G(night?"#F220343B":"#F2E2F2EE",night?"#0020343B":"#00E2F2EE",0),null,new Rect(0,0,900,218));
            dc.Pop();
        }
        var bmp=new RenderTargetBitmap(1100,218,96,96,PixelFormats.Pbgra32);bmp.Render(v);return new Image{Source=bmp,Stretch=Stretch.Fill};
    }
}
}
