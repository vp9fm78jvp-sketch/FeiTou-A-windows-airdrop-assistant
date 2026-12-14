// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using static Language;

internal sealed partial class Desktop {
    // A local original is never removed. The optional staged copy has its own
    // lifetime, so adding a batch leaves the prior attachments intact.
    sealed class QueuedFile {
        public string Source {get;set;}
        public string SendPath {get;set;}
        public string Stage {get;set;}
        public string Bytes {get;set;}
        public int Number {get;set;}
        public string Display=>Path.GetFileName(SendPath);
        public string RemoveLabel=>L("removeOne",Display);
    }
    readonly List<QueuedFile> queue=new List<QueuedFile>();
    static readonly StringComparer FileComparer=StringComparer.OrdinalIgnoreCase;

    string AliasCopy(string file,HashSet<string> names){
        // The AirDrop engine requires unique basenames even across folders.
        string stem=Path.GetFileNameWithoutExtension(file);
        string extension=Path.GetExtension(file);
        string dir=Path.Combine(DropParent,Guid.NewGuid().ToString("N"));
        int suffix=2;
        string leaf;
        do{
            string tail=" ("+(suffix++)+")"+extension;
            int limit=Math.Min(stem.Length,250-dir.Length-tail.Length);
            if(limit<1)throw new IOException();
            if(Char.IsHighSurrogate(stem[limit-1]))limit--;
            leaf=stem.Substring(0,limit)+tail;
        }while(!names.Add(leaf.Normalize()));
        Directory.CreateDirectory(dir);
        string path=Path.Combine(dir,leaf);
        bool created=false;
        try{
            using(var input=File.OpenRead(file))
            using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;input.CopyTo(output);
            }
            File.SetLastWriteTimeUtc(path,File.GetLastWriteTimeUtc(file));
            return path;
        }catch{
            RemoveStaged(dir,created?new[]{path}:null);
            throw;
        }
    }
    void ReleaseEntry(QueuedFile item){
        if(!FileComparer.Equals(item.Source,item.SendPath))
            RemoveStaged(Path.GetDirectoryName(item.SendPath),new[]{item.SendPath});
        if(item.Stage!=null)RemoveStaged(item.Stage,new[]{item.Source});
    }
    void ReleaseStaged(){
        foreach(var item in queue)ReleaseEntry(item);
        queue.Clear();
        selected=Array.Empty<string>();
    }
    void RenderFiles(){
        Set("Names",queue.Count==0?(Phrase)"":T("queueCount",queue.Count));
        var rows=Ui<ItemsControl>("FileRows");
        for(int i=0;i<queue.Count;i++)queue[i].Number=i+1;
        rows.ItemsSource=queue.ToArray();
        System.Windows.Automation.AutomationProperties.SetName(rows,L("queueCount",queue.Count));
    }
    void QueueChanged(){
        selected=queue.Select(f=>f.SendPath).ToArray();
        RenderFiles();Refresh();
    }
    void RemoveFile(string source){
        if(Busy)return;
        var item=queue.FirstOrDefault(x=>FileComparer.Equals(x.Source,source));
        if(item==null)return;
        queue.Remove(item);ReleaseEntry(item);QueueChanged();
        if(queue.Count==0)Result(T("tip"),T("network"));
        else Result(T("queueCount",queue.Count),T("addMore"));
    }
    bool Choose(string[] paths,string staged=null){
        if(Busy)return false;
        if(paths.Length==0){ReleaseStaged();QueueChanged();return true;}
        if(paths.Any(x=>!IsLocalFile(x))){Result(T("localOnly"),T("noFolders"));return false;}
        var seen=new HashSet<string>(queue.Select(x=>x.Source),FileComparer);
        var names=new HashSet<string>(queue.Select(x=>x.Display.Normalize()),FileComparer);
        var pending=new List<QueuedFile>();
        try{
            foreach(var path in paths){
                string full=Path.GetFullPath(path);
                if(!seen.Add(full))continue;
                var item=new QueuedFile{Source=full,Stage=staged,SendPath=full,Bytes=Size(new FileInfo(full).Length)};
                if(!names.Add(item.Display.Normalize()))item.SendPath=AliasCopy(full,names);
                pending.Add(item);
            }
        }catch(Exception){
            foreach(var item in pending)ReleaseEntry(item);
            Result(T("dropVirtualFail"),T("dropAlternative"));return false;
        }
        if(pending.Count>0){queue.AddRange(pending);QueueChanged();}
        return true;
    }
    bool DropFromExplorer(string[] paths){
        var names=new System.Collections.Specialized.StringCollection();names.AddRange(paths);
        var obj=new System.Windows.DataObject();
        obj.SetFileDropList(names);
        var target=selected.Length==0?(System.Windows.UIElement)Editor:Ui<ItemsControl>("FileRows");
        return RouteTestDrop(target,obj,System.Windows.DragDrop.PreviewDropEvent,System.Windows.DragDropEffects.Copy)==System.Windows.DragDropEffects.Copy;
    }
    void TestManyFiles(string path,Action<bool,string> check){
        string[] items=Enumerable.Range(1,17).Select(n=>Path.Combine(testDropRoot,"文件 "+n.ToString("00")+".txt")).ToArray();
        string other=Path.Combine(testDropRoot,"other");
        string same=Path.Combine(other,Path.GetFileName(items[0]));
        Directory.CreateDirectory(other);
        try{
            foreach(string item in items)File.WriteAllText(item,"sample "+Path.GetFileName(item));
            File.WriteAllText(same,"different");
            check(DropFromExplorer(items.Take(12).ToArray())&&selected.SequenceEqual(items.Take(12)),"one drop of 12");
            check(DropFromExplorer(items.Skip(11).ToArray())&&selected.SequenceEqual(items),"overlapping drops");
            var list=Ui<ItemsControl>("FileRows");
            check(list.Items.Count==17&&Ui<TextBlock>("Names").Text==L("queueCount",17),"missing queue rows");
            Snapshot(Path.Combine(path,"queue.png"));
            var row=list.ItemContainerGenerator.ContainerFromIndex(1);
            var remove=FirstButton(row);
            check(remove!=null&&remove.Tag as string==items[1],"wrong remove button");
            remove.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            check(selected.Length==16&&!selected.Contains(items[1])&&File.Exists(items[1]),"remove one only");
            check(DropFromExplorer(new[]{same})&&selected.Length==17&&selected.Distinct(FileComparer).Count()==17,"same basename");
            string alias=selected.Last();
            check(Path.GetFileName(alias)=="文件 01 (2).txt"&&File.ReadAllText(alias)=="different","duplicate names lost");
            Btn("Clear").RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            check(selected.Length==0&&!File.Exists(alias)&&File.Exists(same)&&items.All(File.Exists),"clear removed an original");
            foreach(string item in items.Take(10))check(DropFromExplorer(new[]{item}),"individual addition");
            check(selected.SequenceEqual(items.Take(10)),"ten successive drops");
            Choose(new string[0]);
            var mixed=new System.Windows.DataObject();
            mixed.SetData("FileNameW",new[]{items[0]},false);
            mixed.SetData("text/uri-list",String.Join("\r\n",items.Select(x=>new Uri(x).AbsoluteUri)),false);
            check(ImportDrop(mixed)&&selected.SequenceEqual(items),"legacy first file overrode complete file list");
            File.WriteAllText(Path.Combine(path,"batch-ok.txt"),"PASS 12 files in one drop, 17 across overlapping drops, 10 individual drops, 12 virtual files, list and removal, same names, safe clear");
        }finally{
            Choose(new string[0]);
            File.Delete(same);Directory.Delete(other,false);
            foreach(string item in items)File.Delete(item);
        }
    }
    static Button FirstButton(System.Windows.DependencyObject item){
        if(item==null||item is Button)return item as Button;
        for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(item);i++){
            var b=FirstButton(System.Windows.Media.VisualTreeHelper.GetChild(item,i));
            if(b!=null)return b;
        }
        return null;
    }
    // Supply the real loopback transfer with the files that survived a single
    // WPF drop, an explicit receiver choice and the actual Send click handler.
    internal static string[] DroppedBatchForLoopback(string[] paths){
        var ui=new Desktop(true);
        ui.Change(Phase.Checking);
        ui.State(Wire.Parse(@"{""feiTouReady"":true,""radio"":""off"",""mode"":""off""}"));
        ui.State(Wire.Parse(@"{""feiTouReady"":true,""card"":""Intel AX210 / AX211 / AX411"",""radio"":""on"",""mode"":""ondemand"",""channel"":6}"));
        ui.Event(Wire.Parse(@"{""event"":""receiving"",""on"":true}"));
        ui.Event(Wire.Parse(@"{""event"":""peer"",""id"":""test"",""name"":""iPhone""}"));
        ui.Devices.SelectedIndex=0;
        if(!ui.DropFromExplorer(paths)||!ui.CanSend)throw new InvalidDataException("drop not sendable");
        ui.Btn("Send").RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
        var action=Wire.Parse(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(ui.testCommand));
        var outgoing=action.List("files").Cast<string>().ToArray();
        if(action.Get("do")!="send"||action.Get("peer")!="test"||!paths.SequenceEqual(outgoing))
            throw new InvalidDataException("the send command did not include the full drop");
        return outgoing;
    }
}
