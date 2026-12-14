// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using Data=System.Windows.IDataObject;
using OleData=System.Runtime.InteropServices.ComTypes.IDataObject;

// A mail attachment may be offered as a descriptor plus one FileContents
// stream per index. Materialize only on Drop, while the OLE source is alive.
internal static class VirtualFiles {
    const string Wide="FileGroupDescriptorW", Ansi="FileGroupDescriptor", Body="FileContents";
    const int MaxCount=128, NameOffset=72, Chunk=65536;
    const long MaxBytes=256L*1024*1024;
    [DllImport("ole32.dll")] static extern void ReleaseStgMedium(ref STGMEDIUM medium);
    [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr handle);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr handle);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr handle);

    internal static bool LooksLike(Data data){
        try{return data!=null&&(data.GetDataPresent(Wide,false)||data.GetDataPresent(Ansi,false));}
        catch(Exception){return false;}
    }

    static IOException Invalid()=>new IOException("Invalid or unsupported virtual file drop.");
    static void CheckName(string name){
        if(String.IsNullOrWhiteSpace(name)||name.Length>255||name.EndsWith(".")||name.EndsWith(" ")
           ||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||Path.GetFileName(name)!=name)
            throw Invalid();
        string stem=name.Split('.')[0].TrimEnd();
        if(Regex.IsMatch(stem,@"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|CLOCK\$|COM[0-9¹²³]|LPT[0-9¹²³])$",
                         RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))throw Invalid();
        foreach(char c in name)
            if(Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)
                throw Invalid();
    }

    sealed class Entry {
        internal string Name;
        internal long Size=-1;
    }
    static Entry[] Parse(byte[] raw,bool wide){
        // FILEGROUPDESCRIPTOR is a DWORD count followed by fixed-width FILEDESCRIPTOR records.
        if(raw.Length<4)throw Invalid();
        int n=BitConverter.ToInt32(raw,0),unit=wide?2:1,stride=NameOffset+260*unit;
        if(n<1||n>MaxCount||raw.Length<4+n*stride)throw Invalid();
        Encoding encoding=wide?(Encoding)new UnicodeEncoding(false,false,true):
            Encoding.GetEncoding(0,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback);
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries=new Entry[n];
        long budget=MaxBytes;
        for(int i=0;i<n;i++){
            int at=4+i*stride,first=at+NameOffset,end=first;
            uint flags=BitConverter.ToUInt32(raw,at);
            if((flags&4)!=0&&(BitConverter.ToUInt32(raw,at+36)&0x410)!=0)throw Invalid();
            while(end<at+stride&&(raw[end]!=0||(wide&&raw[end+1]!=0)))end+=unit;
            if(end==at+stride)throw Invalid();
            string leaf=encoding.GetString(raw,first,end-first);
            CheckName(leaf);
            if(!names.Add(leaf))throw Invalid();
            var entry=entries[i]=new Entry{Name=leaf};
            if((flags&0x40)!=0){
                if(BitConverter.ToUInt32(raw,at+64)!=0)throw Invalid();
                entry.Size=BitConverter.ToUInt32(raw,at+68);
                if((budget-=entry.Size)<0)throw Invalid();
            }
        }
        return entries;
    }

    static void CopyMedium(STGMEDIUM m,Stream output,long max,long size){
        if(m.unionmember==IntPtr.Zero)throw Invalid();
        byte[] buffer=new byte[Chunk];
        if(m.tymed==TYMED.TYMED_HGLOBAL){
            ulong capacity=GlobalSize(m.unionmember).ToUInt64();
            // GlobalAlloc may round up the allocation. Never include trailing padding.
            if(size<0&&capacity>(ulong)max)throw Invalid();
            long count=size>=0?size:(long)capacity;
            if(count>max||(ulong)count>capacity)throw Invalid();
            if(count==0)return;
            IntPtr start=GlobalLock(m.unionmember);
            if(start==IntPtr.Zero)throw Invalid();
            try{
                for(int pos=0;pos<count;){
                    int len=(int)Math.Min(count-pos,buffer.Length);
                    Marshal.Copy(IntPtr.Add(start,pos),buffer,0,len);
                    output.Write(buffer,0,len);
                    pos+=len;
                }
            }finally{GlobalUnlock(m.unionmember);}
        }else if(m.tymed==TYMED.TYMED_ISTREAM){
            object rcw=Marshal.GetUniqueObjectForIUnknown(m.unionmember);
            IntPtr length=Marshal.AllocCoTaskMem(4);
            try{
                var input=(IStream)rcw;
                try{input.Seek(0,0,IntPtr.Zero);}catch(COMException){} // Some providers only support forward reads.
                for(;;){
                    Marshal.WriteInt32(length,0);
                    input.Read(buffer,buffer.Length,length);
                    int got=Marshal.ReadInt32(length);
                    if(got==0)break;
                    if(got<0||got>buffer.Length||output.Length+got>max)throw Invalid();
                    output.Write(buffer,0,got);
                }
            }finally{
                Marshal.FreeCoTaskMem(length);
                if(Marshal.IsComObject(rcw))Marshal.ReleaseComObject(rcw);
            }
        }else throw Invalid();
    }
    static bool TryOle(OleData data,string name,int index,TYMED kind,Stream output,long max,long size){
        var format=new FORMATETC{
            cfFormat=unchecked((short)System.Windows.DataFormats.GetDataFormat(name).Id),
            dwAspect=DVASPECT.DVASPECT_CONTENT,lindex=index,tymed=kind
        };
        STGMEDIUM medium;
        try{data.GetData(ref format,out medium);}
        catch(COMException){return false;}
        catch(NotSupportedException){return false;}
        catch(ArgumentException){return false;}
        try{CopyMedium(medium,output,max,size);}
        finally{ReleaseStgMedium(ref medium);}
        return true;
    }

    static void CopyPart(Data data,string name,int index,bool single,Stream output,long max,long size){
        if(size>max)throw Invalid();
        if(size>=0)max=size;
        if(data is OleData ole){
            if(index>=0&&TryOle(ole,name,index,TYMED.TYMED_ISTREAM,output,max,size))return;
            if(TryOle(ole,name,index,TYMED.TYMED_HGLOBAL,output,max,size))return;
            if(index>=0&&single&&TryOle(ole,name,-1,TYMED.TYMED_ISTREAM,output,max,size))return;
            if(index>=0&&single&&TryOle(ole,name,-1,TYMED.TYMED_HGLOBAL,output,max,size))return;
        }
        // GetData(string) cannot distinguish attachments in a group.
        if(!single)throw Invalid();
        object value=data.GetData(name,false);
        if(value is byte[] bytes){
            if(bytes.Length>max)throw Invalid();
            output.Write(bytes,0,bytes.Length);
            return;
        }
        if(!(value is Stream stream)||!stream.CanRead)throw Invalid();
        long old=stream.CanSeek?stream.Position:0;
        try{
            if(stream.CanSeek)stream.Position=0;
            byte[] buffer=new byte[Chunk];
            for(int n;(n=stream.Read(buffer,0,buffer.Length))!=0;){
                if(output.Length+n>max)throw Invalid();
                output.Write(buffer,0,n);
            }
        }finally{if(stream.CanSeek)stream.Position=old;}
    }

    internal static string[] CopyTo(Data data,string folder){
        var created=new List<string>();
        try{
            if(!LooksLike(data)||String.IsNullOrWhiteSpace(folder))throw Invalid();
            string root=Path.GetFullPath(folder);
            if(root.StartsWith(@"\\")||!Directory.Exists(root)||
               (File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0||
               Directory.GetFileSystemEntries(root).Length!=0)throw Invalid();
            bool wide=data.GetDataPresent(Wide,false);
            Entry[] entries;
            using(var descriptor=new MemoryStream()){
                CopyPart(data,wide?Wide:Ansi,-1,true,descriptor,4+MaxCount*592+32,-1);
                entries=Parse(descriptor.ToArray(),wide);
            }
            long remaining=MaxBytes;
            // Some managed DataObjects claim success for *every* lindex but
            // always return the same single stream. Fail closed rather than
            // silently sending one attachment under several different names.
            var bodies=new HashSet<string>(StringComparer.Ordinal);
            using(var digest=System.Security.Cryptography.SHA256.Create())
            for(int i=0;i<entries.Length;i++){
                var entry=entries[i];
                string path=Path.Combine(root,entry.Name);
                using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,Chunk)){
                    created.Add(path);
                    CopyPart(data,Body,i,entries.Length==1,file,remaining,entry.Size);
                    if(entry.Size>=0&&file.Length!=entry.Size)throw Invalid();
                    if(entries.Length>1){
                        file.Position=0;
                        if(!bodies.Add(Convert.ToBase64String(digest.ComputeHash(file))))throw Invalid();
                    }
                    remaining-=file.Length;
                }
            }
            return created.ToArray();
        }catch(Exception ex){
            foreach(string path in created)try{File.Delete(path);}catch{}
            throw new IOException("Could not import virtual file data.",ex);
        }
    }

    internal static void Test(string scratch){
        string dir=Path.Combine(scratch,"virtual-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            var data=new System.Windows.DataObject();
            byte[] meta=new byte[4+592],sample={1,0,7,255,12};
            meta[0]=1;meta[4]=0x40;meta[4+68]=(byte)sample.Length;
            Encoding.Unicode.GetBytes("附件.txt").CopyTo(meta,4+NameOffset);
            data.SetData(Wide,new MemoryStream(meta,false),false);
            data.SetData(Body,new MemoryStream(sample,false),false);
            string[] files=CopyTo(data,dir);
            if(files.Length!=1||Path.GetFileName(files[0])!="附件.txt"||
               !System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(files[0]),sample))throw Invalid();
            File.Delete(files[0]);
            foreach(string bad in new[]{@"..\bad.txt","CON.txt",@"C:\example.txt","file:stream","aux ","x/y","LPT1.csv"}){
                bool rejected=false;
                try{CheckName(bad);}catch(IOException){rejected=true;}
                if(!rejected)throw Invalid();
            }
            meta[4+68]=99;
            bool truncated=false;
            try{CopyTo(data,dir);}catch(IOException){truncated=true;}
            if(!truncated||Directory.GetFileSystemEntries(dir).Length!=0)throw Invalid();
            meta[4+68]=(byte)sample.Length;
            var pair=new byte[4+2*592];
            meta.CopyTo(pair,0);pair[0]=2;
            Array.Copy(meta,4,pair,4+592,592);
            Encoding.Unicode.GetBytes("文档.txt").CopyTo(pair,4+592+NameOffset);
            data.SetData(Wide,new MemoryStream(pair,false),false);
            bool unindexed=false;
            try{CopyTo(data,dir);}catch(IOException){unindexed=true;}
            if(!unindexed||Directory.GetFileSystemEntries(dir).Length!=0)throw Invalid();
        }finally{Directory.Delete(dir,false);}
    }
}
