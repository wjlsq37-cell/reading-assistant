using System;
using System.IO;
using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;

namespace Shiye {
partial class Desk {
    static void ApplyUpdate(){
        string staged=null;
        try{
            string source=Path.Combine(home,"Shiye.exe");
            var picker=new OpenFileDialog{Title="选择旧版拾页的 Shiye.exe（取消可保留独立新版）",Filter="拾页 |Shiye.exe",CheckFileExists=true,Multiselect=false};
            var folder=Directory.GetParent(home.TrimEnd('\\'));
            if(folder!=null&&folder.Parent!=null)picker.InitialDirectory=folder.Parent.FullName;
            if(picker.ShowDialog()!=true){
                Alert("未替换旧版。独立新版已生成在\n"+source+"\n使用原书架时，请在关闭旧版后仅替换原目录的 Shiye.exe。");return;
            }
            string target=Path.GetFullPath(picker.FileName);
            if(string.Equals(source,target,StringComparison.OrdinalIgnoreCase)||
               !string.Equals(Path.GetFileName(target),"Shiye.exe",StringComparison.OrdinalIgnoreCase))
                throw new IOException("请选择旧版目录内的 Shiye.exe。");
            string root=Path.GetDirectoryName(target);
            if(!File.Exists(Path.Combine(root,"data","reader.db")))throw new IOException("此目录没有旧版书架 data\\reader.db。请选取原来打开小说的程序。");
            if(!Yes("请先关闭旧版拾页。将备份并替换以下程序，保留原 data 文件夹。\n\n"+target+"\n\n继续更新到 1.2.0 吗？"))return;
            string backup=target+"."+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".bak";
            staged=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            bool fresh;
            string instance="Local\\Shiye_"+(root.TrimEnd('\\')+"\\").ToUpperInvariant().GetHashCode();
            using(var gate=new System.Threading.Mutex(true,instance,out fresh)){
                if(!fresh)throw new IOException("请先退出正在运行的拾页，再更新。");
                File.Copy(source,staged,false);
                File.Replace(staged,target,backup);
            }
            staged=null;
            if(Yes("已更新到 1.2.0。旧程序已备份到\n"+backup+"\n\n现在打开拾页吗？")){
                try{Process.Start(new ProcessStartInfo(target){WorkingDirectory=root,UseShellExecute=false});}
                catch(Exception err){Alert("更新成功，请手动打开原目录下的 Shiye.exe。\n"+err.Message);}
            }
        }catch(Exception err){
            Alert("未能完成更新，请关闭旧版并检查文件路径与写入权限。\n"+err.Message);
            Environment.ExitCode=1;
        }finally{if(staged!=null)try{File.Delete(staged);}catch(IOException){}}
    }
}
}
