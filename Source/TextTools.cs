using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace Clicknwin {
    internal static class TextTools {
        // Only plain text formats requested, and only on an explicit paste.
        internal static string PlainText(IDataObject data){
            if(data!=null){
                foreach(string format in new[]{DataFormats.UnicodeText,DataFormats.Text}){
                    if(!data.GetDataPresent(format,false))continue;
                    var value=data.GetData(format,false) as string;
                    if(!String.IsNullOrEmpty(value))return value;
                }
            }
            throw new IOException(L.T("В буфере нет текста. Текст со снимка можно распознать в Click'n'Translate."));
        }
        internal static void SaveText(string path,string value){
            Platform.AtomicWrite(path,new UTF8Encoding(false).GetBytes(value));
        }
        internal static readonly char[] Breaks={'\r','\n','\u2028','\u2029'};
        internal static string OneLine(string text){
            return Regex.Replace(text.Trim(),@"[ \t\r\n\u2028\u2029]+",
                m=>m.Value.IndexOfAny(Breaks)<0?m.Value:" ");
        }
    }

    internal partial class Shell {
        void TextDialog(){
            var w=new Sheet(this,Item("clipboard-text").Title,
                L.T("Вставьте текст через Ctrl + V. Объединение строк можно отменить через Ctrl + Z."),true);
            var text=new TextBox{Height=186,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                VerticalContentAlignment=VerticalAlignment.Top,Padding=new Thickness(10,8,10,8),Margin=V.M(5,9)};
            V.Name(text,"text-result",L.T("Текст для копирования"));w.Body.Children.Add(text);
            var state=V.Text("",13,"Muted");state.Margin=V.M(0,4);w.Body.Children.Add(state);
            Action<string,bool> notice=(msg,bad)=>{
                state.Text=msg;state.SetResourceReference(TextBlock.ForegroundProperty,bad?"Alert":"Muted");
            };
            Action insert=()=>{
                try{
                    string value=TextTools.PlainText(Clipboard.GetDataObject());
                    text.Focus();
                    int start=text.SelectionStart;
                    text.SelectedText=value;
                    text.Select(start+value.Length,0);
                    notice(L.T("Форматирование удалено."),false);
                }catch(Exception e){notice(e.Message,true);}
            };
            var paste=V.Btn(L.T("Вставить"),insert);
            paste.ToolTip=L.T("Вставить без форматирования")+"  ·  Ctrl + V";
            V.Name(paste,"text-paste",L.T("Вставить без форматирования"));
            var one=V.Btn(L.T("В одну строку"),()=>{
                string line=TextTools.OneLine(text.Text);
                using(text.DeclareChangeBlock()){
                    text.SelectAll();
                    text.SelectedText=line;
                    text.Select(line.Length,0);
                }
                text.Focus();
            });
            var save=V.Btn(L.T("Сохранить TXT…"),()=>{
                try{
                    var dlg=new SaveFileDialog{FileName="text.txt",Filter="TXT|*.txt",DefaultExt=".txt",AddExtension=true,OverwritePrompt=true};
                    if(dlg.ShowDialog(w)==true){
                        TextTools.SaveText(dlg.FileName,text.Text);
                        notice(L.T("Файл сохранён."),false);
                    }
                }catch(Exception e){notice(e.Message,true);}
            });
            var copy=V.Btn(L.T("Скопировать"),()=>{
                try{Clipboard.SetText(text.Text,TextDataFormat.UnicodeText);notice(L.T("Текст скопирован без форматирования."),false);}
                catch(Exception e){notice(e.Message,true);}
            },true);
            V.Name(one,"text-line",L.T("В одну строку"));V.Name(save,"text-save",L.T("Сохранить TXT…"));V.Name(copy,"text-copy",L.T("Скопировать"));
            foreach(var button in new[]{paste,one,save,copy}){button.Margin=new Thickness(7,3,0,3);w.Actions.Children.Add(button);}
            Action refresh=()=>{
                copy.IsEnabled=save.IsEnabled=!String.IsNullOrWhiteSpace(text.Text);
                one.IsEnabled=copy.IsEnabled&&text.Text.IndexOfAny(TextTools.Breaks)>=0;
                notice("",false);
            };
            text.TextChanged+=(s,e)=>refresh();
            w.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.V && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;insert();}
            };
            w.Loaded+=(s,e)=>text.Focus();
            refresh();
            w.ShowDialog();
        }
    }
}
