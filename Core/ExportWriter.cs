using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ProbablyAccountant
{
    // A directory without its verified index is not a completed export.
    // The caller supplies the game's per-mod I/O functions.
    internal static class ExportWriter
    {
        internal static int Save(string folder,IEnumerable<KeyValuePair<string,byte[]>> files,
            Action<string,byte[]> write,Func<string,byte[]> read)
        {
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            const string index="00-index.csv";
            if(read(folder+"/"+index)!=null) throw new IOException("Existing snapshot");
            byte[] contents=null;
            void SaveFile(string file,byte[] bytes)
            {
                string path=folder+"/"+file;
                if(bytes==null || bytes.Length==0 || read(path)!=null) throw new IOException(file);
                write(path,bytes);
                var check=read(path);
                if(check==null || !check.SequenceEqual(bytes)) throw new IOException("CSV readback: "+file);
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
