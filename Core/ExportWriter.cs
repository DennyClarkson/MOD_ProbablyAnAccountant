using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ProbablyAccountant
{
    // Only announce a new export after its full contents have been read back.
    // The caller supplies the game's per-mod I/O functions.
    internal static class ExportWriter
    {
        internal static void SaveOne(string path,byte[] data,Action<string,byte[]> write,Func<string,byte[]> read)
        {
            if(string.IsNullOrEmpty(path) || data==null || data.Length==0 || read(path)!=null)
                throw new IOException("Empty data or existing export");
            write(path,data);
            var saved=read(path);
            if(saved==null || !saved.SequenceEqual(data)) throw new IOException("Export readback");
        }

        internal static int Save(string folder,IEnumerable<KeyValuePair<string,byte[]>> files,
            Action<string,byte[]> write,Func<string,byte[]> read)
        {
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            const string index="00-index.csv";
            if(read(folder+"/"+index)!=null) throw new IOException("Existing snapshot");
            byte[] contents=null;
            void SaveFile(string file,byte[] bytes)
            {
                SaveOne(folder+"/"+file,bytes,write,read);
            }
            foreach(var pair in files)
            {
                string file=pair.Key;
                if(string.IsNullOrEmpty(file) || !file.EndsWith(".csv",StringComparison.Ordinal) ||
                    file.IndexOfAny(new[]{'/','\\',':'})>=0 || !names.Add(file) || contents!=null)
                    throw new InvalidDataException("Unexpected CSV entry");
                if(file==index) contents=pair.Value;
                else SaveFile(file,pair.Value);
            }
            if(contents==null || names.Count<2) throw new InvalidDataException("Missing export index");
            SaveFile(index,contents);
            return names.Count;
        }
    }
}
