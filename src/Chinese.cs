using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Diagnostics;

public sealed class TrChinese : IDisposable {
    sealed class Edit {
        public int Offset;
        public byte[] Old,New;
    }
    sealed class Archive {
        public FileStream File;
        public List<Edit> Records=new List<Edit>();
        public string Original,Patched;
        public bool Enabled;
    }
    readonly List<Archive> archives=new List<Archive>();
    public void Dispose(){foreach(var a in archives)a.File.Dispose();}
    static string Hex(byte[] hash){return BitConverter.ToString(hash).Replace("-","").ToLowerInvariant();}
    static void Require(bool ok,string msg){if(!ok)throw new InvalidDataException(msg);}
    static void Idle(){
        if(Process.GetProcessesByName("TombRaider").Length!=0)throw new IOException("请先退出游戏。");
    }
    static byte[] Read(Stream file,int pos,int size){
        Require(size>0 && size<=4000000 && pos>=0 && (long)pos+size<=file.Length,"数据长度异常");
        file.Position=pos;
        var data=new byte[size];
        int p=0;
        while(p<size){int n=file.Read(data,p,size-p);if(n==0)throw new EndOfStreamException();p+=n;}
        return data;
    }
    static List<Edit> Generate(FileStream file,string map,string chars){
        var result=new List<Edit>();
        foreach(string line in System.IO.File.ReadLines(map)){
            var v=line.Split(' ');
            bool font=v[0]=="font";
            int offset=int.Parse(v[font?1:0]),size=int.Parse(v[font?2:1]);
            byte[] old=Read(file,offset,size);
            byte[] patch=font?TrFont.Build(old,chars):(byte[])old.Clone();
            if(!font){
                for(int j=2;j<v.Length;j++){
                    string[] pair=v[j].Split(':');
                    int index=int.Parse(pair[0]);
                    var bytes=Encoding.UTF8.GetBytes(new[]{(char)Convert.ToInt32(pair[1],16)});
                    Require(bytes.Length==3 && (old[index]&240)==224,"文本位置异常");
                    Buffer.BlockCopy(bytes,0,patch,index,3);
                }
            }
            result.Add(new Edit{Offset=offset,Old=old,New=patch});
        }
        return result;
    }
    static void Save(string name,List<Edit> edits){
        string temp=name+"."+Guid.NewGuid().ToString("N");
        using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))
        using(var w=new BinaryWriter(stream)){
            foreach(var e in edits){w.Write(e.Offset);w.Write(e.Old.Length);w.Write(e.Old);w.Write(e.New);}
            w.Flush();stream.Flush(true);
        }
        System.IO.File.Move(temp,name);
    }
    static List<Edit> Load(byte[] bytes){
        var list=new List<Edit>();
        using(var s=new MemoryStream(bytes))
        using(var r=new BinaryReader(s)){
            while(s.Position<s.Length){
                int pos=r.ReadInt32(),size=r.ReadInt32();
                Require(size>0 && size<=4000000 && size*2<=s.Length-s.Position,"备份长度异常");
                list.Add(new Edit{Offset=pos,Old=r.ReadBytes(size),New=r.ReadBytes(size)});
            }
        }
        return list;
    }
    static string Digest(FileStream file){
        file.Position=0;
        using(var sha=SHA256.Create())return Hex(sha.ComputeHash(file));
    }
    // Hash both possible states without ever writing an unverified original.
    static void Verify(Archive a,string name){
        byte[] buffer=new byte[1024*1024];
        var f=a.File;
        bool original=true,patched=true;
        f.Position=0;
        using(var h0=SHA256.Create())
        using(var h1=SHA256.Create()){
            foreach(var e in a.Records){
                Require(e.Offset>=f.Position && e.Offset+(long)e.Old.Length<=f.Length,"备份位置异常");
                while(f.Position<e.Offset){
                    int n=f.Read(buffer,0,(int)Math.Min(e.Offset-f.Position,buffer.Length));
                    if(n<=0)throw new EndOfStreamException();
                    h0.TransformBlock(buffer,0,n,null,0);h1.TransformBlock(buffer,0,n,null,0);
                }
                byte[] b=Read(f,e.Offset,e.Old.Length);
                for(int i=0;i<b.Length;i++){
                    original &= b[i]==e.Old[i];
                    patched &= b[i]==e.New[i];
                }
                h0.TransformBlock(e.Old,0,b.Length,null,0);h1.TransformBlock(e.New,0,b.Length,null,0);
            }
            int count;
            while((count=f.Read(buffer,0,buffer.Length))>0){
                h0.TransformBlock(buffer,0,count,null,0);h1.TransformBlock(buffer,0,count,null,0);
            }
            h0.TransformFinalBlock(buffer,0,0);h1.TransformFinalBlock(buffer,0,0);
            Require(Hex(h0.Hash)==a.Original && (original || patched),"资源版本不匹配或有其他修改，已停止。"+name);
            a.Patched=Hex(h1.Hash);
            a.Enabled=!original && patched;
        }
    }
    public void Prepare(string root,string data,string backup,string legacy){
        Idle();
        string chars=System.IO.File.ReadAllText(Path.Combine(data,"glyphs.txt"));
        foreach(string line in System.IO.File.ReadLines(Path.Combine(data,"layout.tsv"))){
            var v=line.Split('\t');
            string relative=v[0],shortName=Path.GetFileName(relative);
            Require(System.Text.RegularExpressions.Regex.IsMatch(relative,@"^(DLC\\)?[A-Za-z0-9_.]+\.tiger$"),"清单路径异常");
            string path=Path.Combine(root,relative);
            if(!System.IO.File.Exists(path) && (relative.StartsWith("DLC\\")||relative.Contains("_JAPANESE")||relative.Contains("_ENGLISH")||relative.StartsWith("jcontent")))continue;
            Require((System.IO.File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"不支持链接文件");
            string delta=Path.Combine(backup,shortName+".delta");
            var a=new Archive{Original=v[1],File=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.Read)};
            archives.Add(a);
            bool fresh=!System.IO.File.Exists(delta);
            if(fresh){
                if(legacy!=null && legacy.Length>0){
                    using(var zip=ZipFile.OpenRead(legacy))
                    using(var input=zip.GetEntry(shortName+".diff").Open())
                    using(var temp=new MemoryStream()){
                        input.CopyTo(temp);a.Records=Load(temp.ToArray());
                    }
                }else{
                    Require(Digest(a.File)==a.Original,"非原版资源，未覆盖。"+relative);
                    a.Records=Generate(a.File,Path.Combine(data,Path.ChangeExtension(shortName,"map")),chars);
                }
                Verify(a,relative);
                if(!String.IsNullOrEmpty(legacy))Require(a.Patched==v[2],"旧版汉化校验失败");
                Save(delta,a.Records);
            }
            byte[] bytes=System.IO.File.ReadAllBytes(delta);
            string check=delta+".sha256";
            using(var sha=SHA256.Create()){
                string digest=Hex(sha.ComputeHash(bytes));
                if(!System.IO.File.Exists(check))System.IO.File.WriteAllText(check,digest);
                Require(System.IO.File.ReadAllText(check)==digest,"汉化备份已损坏。"+relative);
            }
            if(!fresh){a.Records=Load(bytes);Verify(a,relative);}
        }
    }
    static void Write(Archive a,bool enable){
        foreach(var e in a.Records){
            a.File.Position=e.Offset;
            a.File.Write(enable?e.New:e.Old,0,e.Old.Length);
        }
        a.File.Flush(true);
        Require(Digest(a.File)==(enable?a.Patched:a.Original),"写入后校验失败");
    }
    readonly List<Archive> touched=new List<Archive>();
    public void Apply(bool enable){
        Idle();
        foreach(var a in archives)if(a.Enabled!=enable){
            touched.Add(a);
            Write(a,enable);
        }
    }
    public void Undo(){foreach(var a in touched)Write(a,a.Enabled);}
}
