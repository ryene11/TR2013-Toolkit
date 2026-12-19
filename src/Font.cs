using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

// Generate SWF DefineFont3 glyphs locally. No font outlines are shipped.
public static class TrFont {
    static int N(byte[] b,int p){return BitConverter.ToInt32(b,p);}
    static void Put(byte[] b,int p,int n){Buffer.BlockCopy(BitConverter.GetBytes(n),0,b,p,4);}
    static int Align(int n){return (n+15)&~15;}
    static void Check(bool ok){if(!ok)throw new InvalidDataException("Unexpected CDRM or GFX layout");}

    static byte[] Unpack(byte[] src){
        Check(N(src,0)==0x4d524443);
        int n=N(src,8),p=Align(16+8*n);
        using(var output=new MemoryStream()){
            for(int i=0;i<n;i++){
                int t=N(src,16+8*i),size=N(src,20+8*i);
                Check((t&255)==2);
                long before=output.Length;
                using(var z=new DeflateStream(new MemoryStream(src,p+2,size-6),CompressionMode.Decompress))
                    z.CopyTo(output);
                Check(output.Length-before==(t>>8));
                p+=Align(size);
            }
            return output.ToArray();
        }
    }
    static byte[] Pack(byte[] src,byte[] raw){
        int n=N(src,8),p=Align(16+8*n),off=0;
        byte[] result=new byte[src.Length];
        Buffer.BlockCopy(src,0,result,0,p);
        for(int i=0;i<n;i++){
            int len=N(src,16+8*i)>>8;
            using(var s=new MemoryStream()){
                s.WriteByte(0x78); s.WriteByte(0x9c);
                using(var z=new DeflateStream(s,CompressionLevel.Optimal,true))z.Write(raw,off,len);
                uint a=1,b=0;
                for(int j=off;j<off+len;j++){a=(a+raw[j])%65521;b=(b+a)%65521;}
                s.WriteByte((byte)(b>>8)); s.WriteByte((byte)b);
                s.WriteByte((byte)(a>>8)); s.WriteByte((byte)a);
                int size=(int)s.Length;
                if(p+size>result.Length)return null;
                Put(result,20+8*i,size);
                Buffer.BlockCopy(s.ToArray(),0,result,p,size);
                p+=Align(size);off+=len;
            }
        }
        Check(off==raw.Length);
        byte[] verify=Unpack(result);
        for(int i=0;i<raw.Length;i++)Check(raw[i]==verify[i]);
        return result;
    }
    sealed class Shape {
        List<byte> data=new List<byte>();
        int current,bits,x,y;
        void Write(int value,int len){
            for(int i=len-1;i>=0;i--){
                current=(current<<1)|((value>>i)&1);
                if(++bits==8){data.Add((byte)current);bits=current=0;}
            }
        }
        int Width(int a,int b){
            int n=2;
            while(a<-(1<<(n-1)) || a>=(1<<(n-1)) || b<-(1<<(n-1)) || b>=(1<<(n-1)))n++;
            Check(n<=17);return n;
        }
        void Line(int u,int v){
            int dx=u-x,dy=v-y;
            if(dx==0 && dy==0)return;
            int n=Width(dx,dy);
            Write(3,2);Write(n-2,4);
            if(dx!=0 && dy!=0){Write(1,1);Write(dx,n);Write(dy,n);}
            else{Write(dx==0?1:0,2);Write(dx+dy,n);}
            x=u;y=v;
        }
        public byte[] Draw(GraphicsPath path){
            Write(0x10,8);
            PointF[] pts=path.PathPoints;
            byte[] flags=path.PathTypes;
            int x0=0,y0=0;
            for(int i=0;i<pts.Length;i++){
                int u=64*(int)Math.Round(pts[i].X/64),v=64*(int)Math.Round(pts[i].Y/64);
                if((flags[i]&7)==0){
                    int n=Width(u,v);
                    Write(i==0?3:1,6);Write(n,5);Write(u,n);Write(v,n);
                    if(i==0)Write(1,1);
                    x0=x=u;y0=y=v;
                }else Line(u,v);
                if((flags[i]&128)!=0)Line(x0,y0);
            }
            Write(0,6);if(bits!=0)Write(0,8-bits);
            return data.ToArray();
        }
    }
    static Dictionary<char,byte[]> cache;
    static void Generate(string chars){
        cache=new Dictionary<char,byte[]>();
        using(var font=new FontFamily("Microsoft YaHei"))
        using(var format=StringFormat.GenericTypographic){
            var style=FontStyle.Bold;
            float ascent=20480f*font.GetCellAscent(style)/font.GetEmHeight(style);
            foreach(char c in chars.Trim()){
                using(var path=new GraphicsPath()){
                    path.AddString(c.ToString(),font,(int)style,20480,new PointF(0,-ascent),format);
                    if(path.PointCount==0)throw new InvalidDataException("Missing Chinese glyph");
                    path.Flatten(null,136f);
                    cache[c]=new Shape().Draw(path);
                }
            }
        }
    }
    public static byte[] Build(byte[] src,string chars){
        if(cache==null)Generate(chars);
        byte[] raw=Unpack(src);
        const int start=23610,count=24702;
        Check(N(raw,4)==0x08584647 && BitConverter.ToUInt16(raw,start-2)==count);
        int end=start+N(raw,start+4*count);
        // Keep the offsets of the code table, metrics and all later resources.
        // Prefer a uniform face. On tighter archives replace only missing glyphs.
        foreach(bool all in new bool[]{true,false}){
            byte[] dst=(byte[])raw.Clone();
            int p=start+4*(count+1),found=0;
            for(int i=0;i<count;i++){
                int old=start+N(raw,start+i*4),len=start+N(raw,start+4*i+4)-old;
                char ch=(char)BitConverter.ToUInt16(raw,end+2*i);
                Put(dst,start+4*i,p-start);
                byte[] glyph;
                bool missing=len==2 || (len==36 && raw[old+2]==8 && raw[old+3]==0xbd);
                if(cache.TryGetValue(ch,out glyph)){
                    found++;
                    if(all || missing){
                        if(p+glyph.Length>end)break;
                        Buffer.BlockCopy(glyph,0,dst,p,glyph.Length);p+=glyph.Length;continue;
                    }
                }else if(missing && len==36 && ch>=0x3400 && ch<=0x9fff){
                    if(p+2>end)break;
                    dst[p++]=16;dst[p++]=0;continue;
                }
                if(p+len>end)break;
                Buffer.BlockCopy(raw,old,dst,p,len);p+=len;
                if(i==count-1 && found==cache.Count){
                    Array.Clear(dst,p,end-p);
                    byte[] packed=Pack(src,dst);
                    if(packed!=null)return packed;
                }
            }
        }
        throw new InvalidDataException("Font does not fit. No game data changed.");
    }
}



