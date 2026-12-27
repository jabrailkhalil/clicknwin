using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
namespace Clicknwin {
    internal static class Choices {
        internal static HashSet<string> Load(string file){
            var set=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try{
                string path=Path.Combine(Platform.UserStore,file);
                if(File.Exists(path)&&new FileInfo(path).Length<=512*1024){
                    Platform.EnsureNormal(path);
                    foreach(var id in File.ReadAllLines(path))
                        if(id.Length>0&&id.Length<=180&&!id.Any(Char.IsControl))set.Add(id);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return set;
        }
        internal static void Save(string file,HashSet<string> set){
            Directory.CreateDirectory(Platform.UserStore);
            Platform.AtomicWrite(Path.Combine(Platform.UserStore,file),Encoding.UTF8.GetBytes(String.Join("\n",set.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase))));
        }
    }
}
