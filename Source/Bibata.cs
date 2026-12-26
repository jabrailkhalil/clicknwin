using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Clicknwin {
    internal static partial class CursorTheme {
        internal static readonly string[] Bibata={"Classic","Ice","Amber"};
        static readonly string[] Hashes={
            "B98ECA4077D6E7796FF7E710E4D220CA13439F1118160D1E7B3DB9E91FDEC2BE",
            "0045E40324DA5B540B3BEE260F53D0792DF62BE9CDEF91655A024AE9F151BD04",
            "5151E0F8648D00FB734FEA501DEF12B5CC1FBC65BA12A6E28DB2E1295EBF8961"};
        static readonly string[] CursorRoles={"Pointer.cur","Help.cur","Work.ani","Busy.ani","Cross.cur","Text.cur","Handwriting.cur","Unavailable.cur","Vert.cur","Horz.cur","Dgn1.cur","Dgn2.cur","Move.cur","Alternate.cur","Link.cur","Person.cur","Pin.cur"};
        internal static void AddBibata(int which,string size,string archive){
            if(which<0||which>=Bibata.Length||!(new[]{"Regular","Large","Extra-Large"}).Contains(size))throw new ArgumentException();
            string stem="Bibata-Modern-"+Bibata[which];
            string name="Bibata "+Bibata[which]+(size=="Regular"?"":size=="Large"?" L":" XL");
            string dest=Path.Combine(LocalSets,name);
            Platform.EnsureNormal(dest);
            Directory.CreateDirectory(LocalSets);
            if(Directory.Exists(dest)||Directory.EnumerateDirectories(LocalSets).Take(24).Count()==24)
                throw new IOException(L.S("Набор уже добавлен или достигнут лимит в 24 набора.","Set already imported or limit of 24 reached.","已导入该方案或已达到 24 个方案上限。"));
            string stage=Path.Combine(Path.GetDirectoryName(LocalSets),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            string zip=Path.Combine(stage,"download.zip");
            try{
                if(archive==null){
                    DirectInstall.Download("https://github.com/ful1e5/Bibata_Cursor/releases/download/v2.0.7/"+stem+"-Windows.zip",zip);
                    archive=zip;
                }
                using(var stream=File.OpenRead(archive))using(var sha=SHA256.Create()){
                    if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")!=Hashes[which])throw new InvalidDataException("Bibata · SHA-256");
                    stream.Position=0;
                    using(var pack=new ZipArchive(stream)){
                        for(int i=0;i<Files.Length;i++){
                            // Never unpack installers, scripts or paths supplied by the archive.
                            var entry=pack.GetEntry(stem+"-"+size+"-Windows/"+CursorRoles[i]);
                            if(entry==null||entry.Length<16||entry.Length>4194304)throw new InvalidDataException(CursorRoles[i]);
                            string file=Path.Combine(stage,Files[i]);
                            using(var input=entry.Open())using(var output=File.Open(file,FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);
                            Validate(file);
                        }
                    }
                }
                if(archive==zip)File.Delete(zip);
                Directory.Move(stage,dest);
            }finally{
                if(Directory.Exists(stage)){
                    foreach(string part in Files.Concat(new[]{"download.zip"}))File.Delete(Path.Combine(stage,part));
                    Directory.Delete(stage);
                }
            }
        }
    }
    internal partial class Shell {
        Button MoreCursors(){
            Button button=null;
            button=V.Btn("+ Bibata  ⌄",()=>{
                var menu=SpaceView.Menu(button);
                var existing=CursorTheme.Additional();
                string[] sizes={L.S("Обычный","Regular","普通"),L.S("Крупный","Large","大号"),L.S("Очень крупный","Extra large","特大号")};
                for(int i=0;i<3;i++)for(int j=0;j<3;j++){
                    int which=i;
                    string size=new[]{"Regular","Large","Extra-Large"}[j];
                    string name="Bibata "+CursorTheme.Bibata[i]+new[]{""," L"," XL"}[j];
                    if(existing.Any(set=>set.Name==name))continue;
                    string label=CursorTheme.Bibata[i]+"   ·   "+sizes[j];
                    SpaceView.Command(menu,"bibata-"+i+"-"+j,label,()=>{
                        if(!Sheet.Confirm(this,name,"GitHub · ful1e5/Bibata_Cursor · 2.0.7 · 10–12 MB\n\n"+
                            L.S("Скачаем только набор. Вы сможете применить его позже.","Download the set without applying it.","仅下载，稍后可应用。"),L.S("Скачать","Download","下载")))return;
                        RunAction(name,async()=>{
                            await Task.Run(()=>CursorTheme.AddBibata(which,size,null));
                            return new Outcome(name+" · "+L.S("Набор добавлен. Выберите его для применения.","Cursor set added. Select it to apply.","已添加，选择即可应用。"));
                        });
                    });
                }
                if(menu.Items.Count>0)menu.IsOpen=true;
                else SetStatus(L.S("Все наборы Bibata уже добавлены.","All Bibata sets are installed.","已添加全部 Bibata 方案。"));
            });
            button.ToolTip=L.S("Скачать курсоры Bibata","Download Bibata cursors","下载 Bibata 指针");
            button.Margin=new Thickness(3,0,6,0);V.Name(button,"cursor-bibata",button.ToolTip.ToString());return button;
        }
    }
}
