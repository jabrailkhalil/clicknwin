using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Diagnostics;
using AsmResolver;
using AsmResolver.PE;
using AsmResolver.PE.File;
using AsmResolver.PE.File.Headers;
using AsmResolver.PE.Win32Resources;
using AsmResolver.PE.Win32Resources.Builder;

namespace Clicknwin {
    // WinClean 5.2, ColorFolder / ApplyColor. Keep the current Windows build and
    // transplant only folder artwork from the author's BlueIcon image resource.
    internal static class BlueResources {
        internal static readonly string FileName=Path.Combine(Platform.Win,@"SystemResources\imageres.dll.mun");
        const int Image=3,Group=14;
        const int FirstFrame=55000;
        static readonly int[] Ids={
            3,4,5,6,18,73,74,77,115,123,129,143,162,166,174,175,178,181,
            185,186,1001,1014,1020,1023,1025,5325,5326,5327,5339,5353,5355,5382
        };
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
        [DllImport("kernel32.dll")]static extern bool FreeLibrary(IntPtr module);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr FindResource(IntPtr module,IntPtr name,IntPtr type);
        [DllImport("kernel32.dll",SetLastError=true)]static extern int SizeofResource(IntPtr module,IntPtr resource);
        [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr LoadResource(IntPtr module,IntPtr resource);
        [DllImport("kernel32.dll")]static extern IntPtr LockResource(IntPtr resource);
        delegate bool LanguageCallback(IntPtr file,IntPtr type,IntPtr name,ushort language,IntPtr param);
        delegate bool NameCallback(IntPtr file,IntPtr type,IntPtr name,IntPtr param);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool EnumResourceNames(IntPtr module,IntPtr type,NameCallback callback,IntPtr param);
        // Explorer and archive associations use zero-based indexes, not resource IDs.
        // Do not install on a build that reordered the entries used by these shortcuts.
        internal static void CheckOrder(IEnumerable<long> entries){
            var order=entries.ToArray();
            if(order.Length<=265 || order[3]!=3 || order[4]!=4 || order[165]!=174 || order[265]!=5325)
                throw new InvalidDataException(L.T("Порядок значков в этой версии Windows отличается. Системная тема не применена."));
        }
        static void ValidateOrder(IntPtr module){
            var order=new List<long>();
            if(!EnumResourceNames(module,(IntPtr)Group,(m,type,name,param)=>{order.Add(name.ToInt64());return true;},IntPtr.Zero))
                throw new Win32Exception();
            CheckOrder(order);
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool EnumResourceLanguages(IntPtr module,IntPtr type,IntPtr name,LanguageCallback cb,IntPtr param);

        static IntPtr Open(string path){
            var module=LoadLibraryEx(path,IntPtr.Zero,0x22);
            if(module==IntPtr.Zero)throw new Win32Exception();
            return module;
        }
        static byte[] Read(IntPtr module,int type,int id){
            IntPtr entry=FindResource(module,(IntPtr)id,(IntPtr)type);
            if(entry==IntPtr.Zero)throw new IOException(L.T("Отсутствует графический ресурс ")+id+".");
            IntPtr bytes=LockResource(LoadResource(module,entry));
            int size=SizeofResource(module,entry);
            if(bytes==IntPtr.Zero || size<1 || size>4000000)throw new InvalidDataException(L.T("Недоступен ресурс ")+id+".");
            var data=new byte[size];Marshal.Copy(bytes,data,0,size);return data;
        }
        internal static bool IsBlue(string path){
            if(!File.Exists(path))return false;
            var module=Open(path);
            try{
                foreach(int id in new[]{3,4,5,6,174,5325}){
                    var group=Read(module,Group,id);
                    if(group.Length<20 || BitConverter.ToUInt16(group,18)<FirstFrame)return false;
                }
                return true;
            }finally{FreeLibrary(module);}
        }
        internal static byte[] Entry(ZipArchive zip,string name){
            var entry=zip.GetEntry(name);
            if(entry==null || entry.Length<6 || entry.Length>3000000)throw new InvalidDataException(L.T("Неверный элемент BlueIcon ")+name);
            using(var src=entry.Open())using(var dst=new MemoryStream()){src.CopyTo(dst);return dst.ToArray();}
        }
        sealed class Part {
            public int Type,Id;
            public ushort Language;
            public byte[] Bytes;
        }
        static List<Part> Artwork(string source,string tone){
            var changes=new List<Part>();
            int next=FirstFrame;
            IntPtr module=Open(source);
            try{
                ValidateOrder(module);
                using(var stream=new MemoryStream(Platform.Resource("BlueIcon.zip")))
                using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
                    foreach(int id in Ids){
                        var languages=new List<ushort>();
                        EnumResourceLanguages(module,(IntPtr)Group,(IntPtr)id,
                            (m,t,k,lang,p)=>{languages.Add(lang);return true;},IntPtr.Zero);
                        if(languages.Count==0){
                            if(id<=6 || id==174 || id==5325)throw new IOException(L.T("Версия Windows несовместима с BlueIcon. Нет группы ")+id+".");
                            continue;
                        }
                    if(id==5 || id==6){
                        // Keep the OS frame layout, including the leading 256px canvas.
                        var cover=id==6?IconPalette.FilledFolder(Entry(zip,"6.ico"),tone):null;
                        byte[] layer=Read(module,Group,id);
                        int frames=BitConverter.ToUInt16(layer,4);
                        if(frames<1 || frames>32 || layer.Length!=6+frames*14 || layer[6]!=0 || layer[7]!=0)
                            throw new InvalidDataException(L.T("Эта версия Windows использует другой размер слоёв папки."));
                        for(int i=0;i<frames;i++){
                            int row=6+14*i;
                            int size=layer[row]==0?256:layer[row];
                            int sourceId=BitConverter.ToUInt16(layer,row+12);
                            if(layer[row]!=layer[row+1] || next>=65536 || FindResource(module,(IntPtr)next,(IntPtr)Image)!=IntPtr.Zero)
                                throw new InvalidDataException(L.T("Несовместимый слой папки Windows."));
                            byte[] pixels=IconPalette.FolderLayer(Read(module,Image,sourceId),size,tone,cover);
                            Array.Copy(BitConverter.GetBytes(pixels.Length),0,layer,row+8,4);
                            Array.Copy(BitConverter.GetBytes((ushort)next),0,layer,row+12,2);
                            foreach(ushort lang in languages)changes.Add(new Part{Type=Image,Id=next,Language=lang,Bytes=pixels});
                            next++;
                        }
                        foreach(ushort lang in languages)changes.Add(new Part{Type=Group,Id=id,Language=lang,Bytes=layer});
                        continue;
                    }
                    var icon=IconPalette.Recolor(Entry(zip,id+".ico"),tone);
                        int count=BitConverter.ToUInt16(icon,4);
                        if(count<1 || count>32 || icon.Length<6+16*count)throw new InvalidDataException(L.T("Неверный ICO ")+id+".");
                        var group=new byte[6+14*count];
                        Array.Copy(icon,group,6);
                        for(int i=0;i<count;i++){
                            int src=6+16*i,dst=6+14*i;
                            int length=BitConverter.ToInt32(icon,src+8),offset=BitConverter.ToInt32(icon,src+12);
                            if(length<=0 || offset<6 || length>icon.Length-offset || next>=65536 ||
                                FindResource(module,(IntPtr)next,(IntPtr)Image)!=IntPtr.Zero)
                                throw new InvalidDataException(L.T("Несовместимый ресурс значка ")+id+".");
                            var pixels=new byte[length];Array.Copy(icon,offset,pixels,0,length);
                            Array.Copy(icon,src,group,dst,12);
                            Array.Copy(BitConverter.GetBytes((ushort)next),0,group,dst+12,2);
                            foreach(ushort lang in languages)changes.Add(new Part{Type=Image,Id=next,Language=lang,Bytes=pixels});
                            next++;
                        }
                        foreach(ushort lang in languages)changes.Add(new Part{Type=Group,Id=id,Language=lang,Bytes=group});
                    }
                }
            }finally{FreeLibrary(module);}
            return changes;
        }
        // UpdateResource cannot edit a language-neutral MUN. Rebuild only the resource
        // directory of an icon-only Windows image, preserving the existing group order.
        static void WriteIcons(string source,string target,List<Part> changes){
            var file=PEFile.FromBytes(File.ReadAllBytes(source));
            var header=file.OptionalHeader;
            if(header.SizeOfCode!=0 || header.AddressOfEntryPoint!=0 || file.Sections.Count!=2 ||
                file.Sections[0].Name!=".rdata" || file.Sections[1].Name!=".rsrc" ||
                header.DataDirectories[(int)DataDirectoryIndex.CertificateDirectory].Size!=0)
                throw new InvalidDataException(L.T("Состав системного файла отличается от поддерживаемого набора значков."));
            var root=PEImage.FromFile(file).Resources;
            foreach(var part in changes){
                var type=root.GetDirectory((uint)part.Type);
                IResourceDirectory item;
                if(!type.TryGetDirectory((uint)part.Id,out item)){
                    item=new ResourceDirectory((uint)part.Id);
                    type.AddOrReplaceEntry(item);
                }
                item.AddOrReplaceEntry(new ResourceData(part.Language,new DataSegment(part.Bytes)));
            }
            var buffer=new ResourceDirectoryBuffer();buffer.AddDirectory(root);
            var section=file.Sections[1];
            section.Contents=buffer;
            file.UpdateHeaders();
            header.SizeOfInitializedData=file.Sections[0].GetPhysicalSize()+section.GetPhysicalSize();
            header.DataDirectories[(int)DataDirectoryIndex.ResourceDirectory]=new DataDirectory(section.Rva,buffer.GetVirtualSize());
            header.CheckSum=0;
            using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                file.Write(output);output.Flush(true);
            }
        }
        internal static int Prepare(string source,string target){
            return PrepareColor(source,target,false);
        }
        internal static int PrepareColor(string source,string target,bool gray){return PrepareTone(source,target,gray?"gray":"blue");}
        internal static int PrepareTone(string source,string target,string tone){
            var info=FileVersionInfo.GetVersionInfo(source);
            if(info.FileMajorPart!=10 || info.FileBuildPart<22000 || !String.Equals(info.OriginalFilename,"imageres.dll",StringComparison.OrdinalIgnoreCase))
                throw new IOException(L.T("Для этого набора нужен системный файл значков Windows 11."));
            var changes=Artwork(source,tone);
            WriteIcons(source,target,changes);
            if(FileVersionInfo.GetVersionInfo(target).FileVersion!=info.FileVersion)throw new InvalidDataException(L.T("Версия ресурса изменилась."));
            IntPtr verify=Open(target);
            try{
                ValidateOrder(verify);
                foreach(var part in changes){
                    if(!Read(verify,part.Type,part.Id).SequenceEqual(part.Bytes))throw new InvalidDataException(L.T("Ошибка проверки ресурса ")+part.Id+".");
                }
            }finally{FreeLibrary(verify);}
            return changes.Count(x=>x.Type==Group);
        }
    }
}
