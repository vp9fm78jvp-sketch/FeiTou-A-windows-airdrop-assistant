// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using static Language;

internal sealed partial class Desktop {
    string dragCaption;
    string DropParent=>testing?testDropRoot:Path.Combine(data,"drop-staging");
    string testDropRoot;
    static readonly string[] LocalFormats={DataFormats.FileDrop,"FileNameW","FileName"};
    static readonly string[] LinkFormats={"UniformResourceLocatorW","UniformResourceLocator","text/uri-list","text/x-moz-url"};
    static readonly string[] TextFormats={DataFormats.UnicodeText,DataFormats.Text,"text/plain","text/plain;charset=utf-8"};

    void AttachDropHandlers(){
        // A TextBox also handles OLE drops. Intercept tunnelling events across
        // the entire surface before it inserts a path or moves highlighted text.
        w.AddHandler(DragDrop.PreviewDragEnterEvent,new DragEventHandler(DragHover),true);
        w.AddHandler(DragDrop.PreviewDragOverEvent,new DragEventHandler(DragHover),true);
        w.AddHandler(DragDrop.PreviewDragLeaveEvent,new DragEventHandler((s,e)=>DropBanner(null)),true);
        w.AddHandler(DragDrop.PreviewDropEvent,new DragEventHandler(DragReleased),true);
        w.Deactivated+=(s,e)=>DropBanner(null);
    }
    void DropBanner(string key){
        if(key==dragCaption)return;
        dragCaption=key;
        if(key!=null)Set("DropTip",T(key));
        Visible("DropBanner",key!=null);
    }
    static bool Offers(IDataObject source,string name){
        try{return source!=null&&source.GetDataPresent(name,false);}catch(Exception){return false;}
    }
    static bool KnownFormat(IDataObject source){
        return LocalFormats.Any(f=>Offers(source,f))||LinkFormats.Any(f=>Offers(source,f))
             ||VirtualFiles.LooksLike(source)||Offers(source,DataFormats.Bitmap)||TextFormats.Any(f=>Offers(source,f));
    }
    static DragDropEffects SafeEffect(DragDropEffects allowed){
        // Never report Move. A source may delete the original on that response.
        if((allowed&DragDropEffects.Copy)!=0)return DragDropEffects.Copy;
        if((allowed&DragDropEffects.Link)!=0)return DragDropEffects.Link;
        return DragDropEffects.None;
    }
    void DragHover(object sender,DragEventArgs e){
        e.Handled=true;
        e.Effects=Busy||!KnownFormat(e.Data)?DragDropEffects.None:SafeEffect(e.AllowedEffects);
        DropBanner(Busy?"dropBusy":e.Effects==DragDropEffects.None?"dropUnsupported":"dropHint");
    }
    void DragReleased(object sender,DragEventArgs e){
        e.Handled=true;
        e.Effects=DragDropEffects.None;
        DropBanner(null);
        var effect=SafeEffect(e.AllowedEffects);
        if(Busy||effect==DragDropEffects.None)return;
        try{
            if(ImportDrop(e.Data))e.Effects=effect;
        }catch(Exception){Result(T("dropUnsupported"),T("dropAlternative"));}
    }
    static bool IsLocalFile(string path){
        if(String.IsNullOrWhiteSpace(path)||path.Length<4||!Char.IsLetter(path[0])||
           path[1]!=':'||(path[2]!='\\'&&path[2]!='/')||path.IndexOf(':',2)>=0)return false;
        return File.Exists(path);
    }
    static string DropString(object raw,string format){
        if(raw is string text)return text.TrimEnd('\0');
        if(raw is string[] a)return a.Length==1?a[0]:null;
        byte[] bytes=raw as byte[];
        if(raw is Stream input){
            long saved=input.CanSeek?input.Position:0;
            try{
                if(input.CanSeek)input.Position=0;
                using(var buffer=new MemoryStream()){
                    var chunk=new byte[8192];
                    for(int n;(n=input.Read(chunk,0,chunk.Length))>0;){
                        if(buffer.Length+n>1024*1024)return null;
                        buffer.Write(chunk,0,n);
                    }
                    bytes=buffer.ToArray();
                }
            }finally{if(input.CanSeek)input.Position=saved;}
        }
        if(bytes==null||bytes.Length>1024*1024)return null;
        bool wide=format.EndsWith("W",StringComparison.Ordinal)||format=="text/x-moz-url"||format==DataFormats.UnicodeText;
        Encoding enc=wide?Encoding.Unicode:format.StartsWith("text/")?Encoding.UTF8:Encoding.Default;
        return enc.GetString(bytes).TrimStart('\uFEFF').TrimEnd('\0');
    }
    static string[] ReadFiles(IDataObject source,params string[] formats){
        foreach(string fmt in formats){
            if(!Offers(source,fmt))continue;
            object raw=source.GetData(fmt,false);
            if(raw is IEnumerable<string> files){
                var all=files.ToArray();
                if(all.Length!=0)return all;
            }
            if(raw is System.Collections.Specialized.StringCollection group&&group.Count>0)return group.Cast<string>().ToArray();
            string path=DropString(raw,fmt);
            if(!String.IsNullOrWhiteSpace(path))return path.Split(new[]{'\0','\r','\n'},StringSplitOptions.RemoveEmptyEntries)
                    .Select(p=>p.Trim().Trim('"')).ToArray();
        }
        return null;
    }
    static bool WebLink(string value){
        return Uri.TryCreate(value,UriKind.Absolute,out Uri uri)&&(uri.Scheme=="https"||uri.Scheme=="http")&&!value.Any(Char.IsWhiteSpace);
    }
    bool TakeFiles(string[] files,string staging=null){
        int before=selected.Length;
        if(files.Length==0||!Choose(files,staging))return false;
        int added=selected.Length-before;
        Result(added>0?T("dropReady",added):T("duplicateDrop"),T("addMore"));
        return true;
    }
    bool TakeText(string value){
        if(String.IsNullOrWhiteSpace(value))return false;
        if(value.Length>Editor.MaxLength){Result(T("dropTextLong"),T("dropAlternative"));return false;}
        if(Busy||!Choose(new string[0]))return false;
        Editor.Text=value;Editor.CaretIndex=Editor.Text.Length;
        Result(T(WebLink(value.Trim())?"dropLinkReady":"dropTextReady"),HasRecipient?T("sendHow"):T(phase==Phase.Idle?"network":"phoneSetup"));
        return true;
    }
    bool ImportDrop(IDataObject source){
        if(Busy)return false;
        // Prefer complete offers to legacy FileNameW/FileName, which can
        // contain only the first member of a multi-file drag.
        string[] files=ReadFiles(source,DataFormats.FileDrop);
        if(files!=null&&files.Length>1)return TakeFiles(files);
        if(Offers(source,"text/uri-list")){
            var list=DropString(source.GetData("text/uri-list",false),"text/uri-list");
            var paths=(list??"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)
                .Select(x=>x.Trim()).Where(x=>x.Length!=0&&!x.StartsWith("#")).ToArray();
            if(paths.Length>1&&paths.All(x=>Uri.TryCreate(x,UriKind.Absolute,out Uri u)&&u.IsFile&&!u.IsUnc))
                return TakeFiles(paths.Select(x=>new Uri(x).LocalPath).ToArray());
        }
        if(files!=null)return TakeFiles(files);
        bool attachment=VirtualFiles.LooksLike(source);
        if(!attachment){
            files=ReadFiles(source,"FileNameW","FileName");
            if(files!=null)return TakeFiles(files);
        }
        // A browser can also advertise a virtual .url shortcut. Prefer its
        // explicit web URL. Reading a link never fetches the resource.
        foreach(string fmt in LinkFormats){
            if(!Offers(source,fmt))continue;
            string text=DropString(source.GetData(fmt,false),fmt);
            if(String.IsNullOrWhiteSpace(text))continue;
            string[] links=text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)
                  .Select(x=>x.Trim()).Where(x=>x.Length!=0&&!x.StartsWith("#")).ToArray();
            if(links.Length==0)continue;
            if(fmt!="text/uri-list")links=links.Take(1).ToArray();
            if(links.All(WebLink))return TakeText(String.Join(Environment.NewLine,links));
            if(links.All(x=>Uri.TryCreate(x,UriKind.Absolute,out Uri u)&&u.IsFile&&!u.IsUnc))
                return TakeFiles(links.Select(x=>new Uri(x).LocalPath).ToArray());
        }
        if(attachment||Offers(source,DataFormats.Bitmap)){
            string dir=Path.Combine(DropParent,Guid.NewGuid().ToString("N"));
            string[] copies=null;
            try{
                Directory.CreateDirectory(dir);
                if(attachment)copies=VirtualFiles.CopyTo(source,dir);
                else{
                    var bitmap=source.GetData(DataFormats.Bitmap,true) as BitmapSource;
                    if(bitmap==null||(long)bitmap.PixelWidth*bitmap.PixelHeight>64000000)throw new IOException();
                    var png=new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    string target=Path.Combine(dir,"Image-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".png");
                    using(var stream=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        copies=new[]{target};png.Save(stream);
                    }
                }
                if(TakeFiles(copies,dir))return true;
            }catch(Exception){Result(T("dropVirtualFail"),T("dropAlternative"));}
            finally{if(!queue.Any(item=>item.Stage==dir))RemoveStaged(dir,copies);}
            return false;
        }
        foreach(string fmt in TextFormats){
            if(!Offers(source,fmt))continue;
            string text=DropString(source.GetData(fmt,false),fmt);
            if(!String.IsNullOrWhiteSpace(text))return TakeText(text);
        }
        Result(T("dropUnsupported"),T("dropAlternative"));return false;
    }
    void RemoveStaged(string directory,string[] files){
        // Delete only the exact virtual copies we created. Never recurse into
        // the staging tree or remove files supplied by an ordinary FileDrop.
        try{
            if(Path.GetDirectoryName(directory)!=DropParent||!Guid.TryParseExact(Path.GetFileName(directory),"N",out _)
                ||!Directory.Exists(directory)||(File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)return;
            if(files!=null)foreach(string file in files){
                if(Path.GetDirectoryName(file)==directory)File.Delete(file);
            }
            if(!Directory.EnumerateFileSystemEntries(directory).Any())Directory.Delete(directory,false);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    DragDropEffects RouteTestDrop(UIElement target,IDataObject obj,RoutedEvent evt,DragDropEffects allowed){
        if(!testing||!target.AllowDrop)throw new InvalidOperationException("target does not accept drops");
        var ctor=typeof(DragEventArgs).GetConstructor(BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public,null,
            new[]{typeof(IDataObject),typeof(DragDropKeyStates),typeof(DragDropEffects),typeof(DependencyObject),typeof(Point)},null);
        var args=(DragEventArgs)ctor.Invoke(new object[]{obj,DragDropKeyStates.LeftMouseButton,allowed,target,new Point(4,4)});
        args.RoutedEvent=evt;target.RaiseEvent(args);
        if(!args.Handled)throw new InvalidOperationException("unhandled file drop");
        return args.Effects;
    }
    void TestDrop(string path,Action<bool,string> check){
        if(!testing)throw new InvalidOperationException();
        // Route synthetic data through the WPF preview handlers with the actual
        // hit target. No OS clipboard, user's files, UI automation or live radio.
        testDropRoot=Path.Combine(path,"drops-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDropRoot);
        Func<UIElement,IDataObject,RoutedEvent,DragDropEffects,DragDropEffects> route=RouteTestDrop;
        string file1=Path.Combine(testDropRoot,"测试文档.docx"),file2=Path.Combine(testDropRoot,"example 2.txt");
        File.WriteAllText(file1,"test");File.WriteAllText(file2,"two");
        try{
            var obj=new DataObject();
            obj.SetData(DataFormats.FileDrop,new[]{file1,file2},false);
            var copy=DragDropEffects.Copy;
            check(route(Editor,obj,DragDrop.PreviewDragEnterEvent,copy|DragDropEffects.Move)==copy,"drag enter did not offer copy");
            check(route(Editor,obj,DragDrop.PreviewDragOverEvent,copy)==copy&&dragCaption=="dropHint","drag over text");
            Snapshot(Path.Combine(path,"drag.png"));
            check(route(Editor,obj,DragDrop.PreviewDropEvent,copy)==copy&&selected.SequenceEqual(new[]{file1,file2})&&dragCaption==null,"Explorer files");
            var single=new DataObject();single.SetData("FileNameW",new[]{file2},false);
            check(route(Ui<TextBlock>("Names"),single,DragDrop.PreviewDropEvent,copy)==copy&&selected.SequenceEqual(new[]{file1,file2}),"duplicate changed selection");
            RemoveFile(file1);
            check(route(Ui<Border>("Outgoing"),obj,DragDrop.PreviewDropEvent,DragDropEffects.Move)==DragDropEffects.None&&selected.Length==1,"must never signal Move");
            var bad=new DataObject();bad.SetData(DataFormats.FileDrop,new[]{testDropRoot},false);
            check(route(Ui<Border>("Outgoing"),bad,DragDrop.PreviewDropEvent,copy)==DragDropEffects.None&&selected.Length==1,"invalid file replaced selection");
            var link=new DataObject();
            const string url="https://example.invalid/report";
            link.SetData("UniformResourceLocatorW",new MemoryStream(Encoding.Unicode.GetBytes(url+"\0")),false);
            check(route(Ui<Grid>("DropZone"),link,DragDrop.PreviewDropEvent,DragDropEffects.Link)==DragDropEffects.Link&&Editor.Text==url&&selected.Length==0,"browser URL");
            var plain=new DataObject(DataFormats.UnicodeText,"文字 · Test");
            check(route(Editor,plain,DragDrop.PreviewDropEvent,copy)==copy&&Editor.Text=="文字 · Test","chat text");
            var uri=new DataObject();uri.SetData("text/uri-list",new Uri(file2).AbsoluteUri,false);
            check(route(Editor,uri,DragDrop.PreviewDropEvent,copy)==copy&&selected.SequenceEqual(new[]{file2}),"local file URI");
            sending="test";check(route(Ui<Grid>("DropZone"),obj,DragDrop.PreviewDropEvent,copy)==DragDropEffects.None&&selected.Length==1,"drop while busy");sending=null;
            VirtualFiles.Test(testDropRoot);
            var attachment=new DataObject();byte[] group=new byte[596];group[0]=1;group[4]=64;group[72]=3;
            Encoding.Unicode.GetBytes("Sample.txt").CopyTo(group,76);
            attachment.SetData("FileGroupDescriptorW",new MemoryStream(group),false);
            attachment.SetData("FileContents",new MemoryStream(new byte[]{4,2,1}),false);
            check(route(Ui<Border>("Outgoing"),attachment,DragDrop.PreviewDropEvent,copy)==copy&&selected.Length==2&&queue[1].Stage!=null,"virtual attachment");
            string tmp=selected[1];check(File.ReadAllBytes(tmp).SequenceEqual(new byte[]{4,2,1}),"virtual payload");
            var image=new DataObject();
            image.SetImage(BitmapSource.Create(2,2,96,96,System.Windows.Media.PixelFormats.Bgra32,null,new byte[16],8));
            check(route(Ui<Border>("Outgoing"),image,DragDrop.PreviewDropEvent,copy)==copy&&selected.Length==3&&
                  File.ReadAllBytes(selected[2]).Take(4).SequenceEqual(new byte[]{137,80,78,71})&&File.Exists(tmp),"image and attachment coexist");
            RemoveFile(tmp);
            check(!File.Exists(tmp)&&selected.Length==2&&File.Exists(selected[1]),"staged removal isolated");
            tmp=selected[1];
            Choose(new string[0]);
            check(!File.Exists(tmp)&&File.Exists(file1)&&File.Exists(file2)&&queue.Count==0,"staging cleanup");
            TestManyFiles(path,check);
            Editor.Clear();Result(T("tip"),T("network"));
            File.WriteAllText(Path.Combine(path,"drop-ok.txt"),"PASS WPF drag enter, over, drop, Editor, selected file, blank area, FileDrop, FileNameW, text, URI, virtual attachment, bitmap, busy lock, reject Move, cleanup");
        }finally{
            ReleaseStaged();
            File.Delete(file1);File.Delete(file2);
            Directory.Delete(testDropRoot,false);
        }
    }
}
