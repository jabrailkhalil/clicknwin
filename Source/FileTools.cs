using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Clicknwin {
    internal partial class Shell {
        internal void FromMenu(string verb,string file){
            if(verb=="sizes")standaloneTool=true;
            EventHandler once=null;
            once=(s,e)=>{ContentRendered-=once;Dispatcher.BeginInvoke(new Action(()=>{
                if(verb=="sizes"){
                    if(String.IsNullOrEmpty(file)||!Directory.Exists(file)){SetStatus(L.T("Папка не найдена."));return;}
                    Go("space");if(spaceView!=null)spaceView.Start(file);return;
                }
                Go("menu");FileOperation(verb,file);
            }));};
            ContentRendered+=once;
        }
        int PickOne(string title,string hint,string[] options,string verb,int initial=0){
            if(options.Length==0)throw new IOException(L.T("Нет доступных вариантов."));
            var dialog=new Sheet(this,title,hint);int selected=-1;
            for(int i=0;i<options.Length;i++){
                int at=i;
                var radio=new RadioButton{GroupName="pick",Content=V.Text(options[i],14),Margin=new Thickness(1,6,6,6),VerticalContentAlignment=VerticalAlignment.Center};
                radio.SetResourceReference(Control.ForegroundProperty,"Ink");V.Name(radio,"pick-"+at,options[i]);
                radio.Checked+=(s,e)=>selected=at;dialog.Body.Children.Add(radio);radio.IsChecked=at==initial;
            }
            dialog.ActionButton(L.T("Отмена"),false,false).IsCancel=true;
            var yes=dialog.ActionButton(verb,true,true);V.Name(yes,"accept-pick",verb);
            if(initial<0){
                yes.IsEnabled=false;dialog.Body.AddHandler(RadioButton.CheckedEvent,new RoutedEventHandler((s,e)=>yes.IsEnabled=true));
            }
            if(dialog.ShowDialog()!=true)return -1;
            return selected;
        }
        string InputText(string title,string hint,string initial,string action){
            var dialog=new Sheet(this,title,hint);var field=new TextBox{Text=initial,Padding=new Thickness(9,8,9,8),MaxLength=4096,ToolTip=hint};
            V.Name(field,"text-input",title);dialog.Body.Children.Add(field);
            dialog.ActionButton(L.T("Отмена"),false,false).IsCancel=true;var ok=dialog.ActionButton(action,true,true);
            ok.IsEnabled=!String.IsNullOrWhiteSpace(initial);field.TextChanged+=(s,e)=>ok.IsEnabled=!String.IsNullOrWhiteSpace(field.Text);
            dialog.Loaded+=(s,e)=>{field.Focus();field.SelectAll();};ok.IsDefault=true;
            return dialog.ShowDialog()==true?field.Text.Trim():null;
        }
        // The modal keeps the owner responsive while the child tool runs without a console.
        T WithCancel<T>(string title,string hint,Func<CancellationToken,T> work,bool sta=false){
            using(var cancel=new CancellationTokenSource()){
                var dialog=new Sheet(this,title,hint);
                var progressBar=new ProgressBar{IsIndeterminate=true,Height=4};progressBar.SetResourceReference(Control.ForegroundProperty,"Accent");
                dialog.Body.Children.Add(progressBar);
                var stop=V.Btn(L.T("Отмена"),()=>dialog.Close());dialog.Actions.Children.Add(stop);
                bool done=false;T result=default(T);Exception error=null;
                dialog.Closing+=(s,e)=>{if(!done){e.Cancel=true;stop.IsEnabled=false;stop.Content=L.T("Отмена…");cancel.Cancel();}};
                dialog.Loaded+=async(s,e)=>{
                    try{result=await (sta?Sta(()=>work(cancel.Token)):Task.Run(()=>work(cancel.Token)));}catch(Exception failure){error=failure;}
                    finally{done=true;dialog.Close();}
                };
                dialog.ShowDialog();
                if(error!=null)throw error;
                return result;
            }
        }
        async Task<string> MediaTool(string name){
            string path=Media.Tool(name);if(path!=null)return path;
            if(!Sheet.Confirm(this,L.T("Установить ")+name+"?",L.T("Для этой команды требуется ")+name+L.T(". Установка через WinGet по условиям издателя. Потребуется интернет."),L.T("Установить")))throw new OperationCanceledException();
            await Task.Run(()=>Packages.Winget(name=="ffmpeg"?"ffmpeg":"yt-dlp"));
            path=Media.Tool(name);if(path==null)throw new IOException(L.T("Установка зарегистрирована, но исполняемый файл ")+name+L.T(" не найден в папке WinGet."));
            return path;
        }
        static readonly Dictionary<string,string> FileTitles=new Dictionary<string,string>{
            {"media","Обработка видео и звука"},{"picture","Обработка изображений"},{"youtube","Скачать видео с YouTube"},
            {"lens","Поиск по изображению"},{"dupes","Дубликаты в папке"},{"locked","Файл и использующие его программы"},
            {"pack","Сжатие файлов и папок"}
        };
        static bool FileOp(string id){return id.StartsWith("files-") && FileTitles.ContainsKey(id.Substring(6));}
        void FileOperation(string id,string input=null){
            if(!FileTitles.ContainsKey(id))return;string title=L.T(FileTitles[id]);
            RunAction(title,async()=>{
                string path=input;
                if(id=="dupes"||id=="pack"&&path==null){
                    if(path==null)path=Pick.Folder(title,new WindowInteropHelper(this).Handle);
                    if(String.IsNullOrEmpty(path))return null;
                    if(id=="dupes")return DuplicatesPage(path);
                }
                if(id=="pack")return CompactPath(path);
                if(id=="youtube"){
                    var value=InputText(title,"Вставьте ссылку на отдельное видео, которое вы вправе скачать. Понадобятся yt-dlp и FFmpeg.","","Далее");
                    if(value==null)return null;
                    string url=Media.WatchUrl(value);
                    if(path==null)path=Pick.Folder(L.T("Куда сохранить MP4"),new WindowInteropHelper(this).Handle);
                    if(String.IsNullOrEmpty(path))return null;
                    string dl=await MediaTool("yt-dlp"),mux=await MediaTool("ffmpeg");
                    var output=WithCancel(title,L.T("Загрузка и объединение видео и звука в MP4."),ct=>Media.Download(dl,mux,url,path,ct));
                    return new Outcome(output,L.T("Видео сохранено."),true);
                }
                if(path==null){
                    var types=id=="media"?Media.Movies.Concat(Media.Sounds).ToArray():id=="locked"?null:Media.Pictures;
                    path=FileChoice(title,types==null?L.T("Все файлы|*.*"):L.T("Поддерживаемые файлы|")+String.Join(";",types.Select(x=>"*"+x)));
                }
                if(String.IsNullOrEmpty(path))return null;
                if(!File.Exists(path))throw new FileNotFoundException(L.T("Файл больше не существует."),path);
                if(id=="lens"){
                    if(!Sheet.Confirm(this,title,"Открыть Google Картинки? Click’n’Win выделит файл в Проводнике. Перетащите его в окно поиска по картинке, чтобы передать изображение Google.","Открыть"))return null;
                    Platform.Open(Path.Combine(Platform.Win,"explorer.exe"),"/select,"+Platform.Quote(path));
                    Platform.Open("https://images.google.com/");
                    return new Outcome(L.T("Открыт поиск Google Картинки. Изображение остаётся на компьютере до загрузки пользователем."));
                }
                if(id=="locked")return LockedFile(path);
                var presets=Media.Formats(path);
                int index=PickOne(title,Path.GetFileName(path)+L.T("\r\nСохраняется новый файл рядом с исходным. У анимаций при конвертации в изображение берётся первый кадр."),
                    presets.Select(x=>x.Name).ToArray(),L.T("Преобразовать"));
                if(index<0)return null;
                var ff=await MediaTool("ffmpeg");
                var result=WithCancel(title,presets[index].Name,ct=>Media.ConvertFile(ff,path,index,ct));
                return new Outcome(result,L.T("Файл сохранён."),true);
            });
        }
    }
}
