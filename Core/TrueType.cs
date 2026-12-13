using System;
using System.Collections.Generic;
using System.IO;

namespace ProbablyAccountant
{
    // Only the static, 1000-unit BMP TrueType subset shipped with the mod.
    // Use cmap format 4 for Unicode and hmtx for the actual PDF advances.
    internal static class TrueType
    {
        internal static SortedDictionary<int,char> Read(byte[] data,
            Dictionary<char,(int Code,int Width)> glyphs)
        {
            var invalid=new InvalidDataException("Invalid report font");
            int U16(int i)
            {
                if(i<0 || i>data.Length-2) throw invalid;
                return data[i]*256+data[i+1];
            }
            int U32(int i)
            {
                int hi=U16(i);
                if(hi>=32768) throw invalid;
                return hi*65536+U16(i+2);
            }
            if(data.Length>1024*1024 || U32(0)!=0x10000) throw invalid;
            int tables=U16(4);
            if(tables==0 || 12+tables*16>data.Length) throw invalid;
            (int Start,int Size) Table(string tag,int min)
            {
                for(int i=12;i<12+16*tables;i+=16)
                {
                    if(data[i]!=tag[0] || data[i+1]!=tag[1] || data[i+2]!=tag[2] || data[i+3]!=tag[3]) continue;
                    int p=U32(i+8), length=U32(i+12);
                    if(length<min || p>data.Length-length) throw invalid;
                    return (p,length);
                }
                throw invalid;
            }
            if(U16(Table("head",54).Start+18)!=1000) throw invalid;
            int names=U16(Table("maxp",6).Start+4);
            int full=U16(Table("hhea",36).Start+34);
            if(names==0 || full==0 || full>names) throw invalid;
            int metrics=Table("hmtx",4*full).Start;
            var cmap=Table("cmap",12);
            int count=U16(cmap.Start+2), offset=0;
            if(4+8*count>cmap.Size) throw invalid;
            for(int i=cmap.Start+4;i<cmap.Start+4+8*count;i+=8)
                if(U16(i)==3 && U16(i+2)==1) { offset=U32(i+4); break; }
            if(offset==0 || offset>cmap.Size-16) throw invalid;
            int format=cmap.Start+offset, bytes=U16(format+2), segments=U16(format+6)/2;
            if(U16(format)!=4 || bytes>cmap.Size-offset || bytes<16+segments*8) throw invalid;
            int endCodes=format+14,starts=endCodes+2*segments+2;
            var map=new SortedDictionary<int,char>();
            int previous=-1;
            for(int i=0;i<segments;i++)
            {
                int first=U16(starts+2*i), last=U16(endCodes+2*i);
                if(first>last || previous>=first) throw invalid;
                previous=last;
                int delta=U16(starts+2*segments+2*i), slot=starts+4*segments+2*i, range=U16(slot);
                for(int code=first;code<=last && code<65535;code++)
                {
                    int gid=code;
                    if(range!=0)
                    {
                        int address=slot+range+2*(code-first);
                        if(address>format+bytes-2) throw invalid;
                        gid=U16(address);
                        if(gid==0) continue;
                    }
                    gid=(gid+delta)&65535;
                    if(gid==0) continue;
                    if(gid>=names || map.ContainsKey(gid)) throw invalid;
                    // The last long metric also supplies widths for all
                    // following glyphs, e.g. the fixed-width CJK characters.
                    int width=U16(metrics+4*Math.Min(gid,full-1));
                    glyphs.Add((char)code,(gid,width));
                    map.Add(gid,(char)code);
                }
            }
            if(map.Count==0 || previous!=65535) throw invalid;
            return map;
        }
    }
}
