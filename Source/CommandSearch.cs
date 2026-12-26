using System;
using System.Collections.Generic;
using System.Linq;

namespace Clicknwin {
    internal sealed class SearchResults {
        internal readonly List<Feature> Features=new List<Feature>();
        internal readonly HashSet<string> Apps=new HashSet<string>();
        internal bool Music;
        internal string Correction;
        internal int Count {get{return Features.Count+Apps.Count+(Music?1:0);}}
    }

    // One multilingual index per window. Program discovery is independent of filtering.
    internal sealed class CommandSearch {
        readonly Dictionary<Feature,string> features=Catalog.All.Where(f=>!DirectInstall.Browser(f.Id))
            .ToDictionary(f=>f,f=>Normalize(f.SearchText+" "+Catalog.Sections.First(s=>s.Id==f.Section).SearchText));
        readonly Dictionary<string,string> apps=TrayApp.All.Concat(DirectInstall.Browsers)
            .ToDictionary(a=>a.Id,a=>Normalize(a.SearchText));
        static readonly string music=Normalize(Shell.MusicKeywords);
        static readonly string[] trayQueries={"托盘","启动","startup","tray","автозапуск","трей"};
        static string Normalize(string value){
            return value.ToLowerInvariant().Replace('ё','е').Replace("’","").Replace("'","").Replace('-',' ');
        }
        static bool ContainsAll(string text,string[] terms,bool prefixes){
            foreach(string term in terms){
                int pos=text.IndexOf(term,StringComparison.Ordinal);
                // Prefer word starts so "text" does not match "context". Chinese
                // has no required word separators. Keep partial-name search as a fallback.
                if(prefixes && (term[0]>='a'&&term[0]<='z'||term[0]>='а'&&term[0]<='я')){
                    while(pos>0 && Char.IsLetterOrDigit(text[pos-1]))
                        pos=text.IndexOf(term,pos+1,StringComparison.Ordinal);
                }
                if(pos<0)return false;
            }
            return true;
        }
        SearchResults Match(string input,bool prefixes=true){
            var results=new SearchResults();
            string query=Normalize(input);
            var terms=query.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            if(terms.Length==0)return results;
            bool tray=trayQueries.Contains(query);
            foreach(var pair in apps){
                if((tray&&!DirectInstall.Browser(pair.Key))||ContainsAll(pair.Value,terms,prefixes))results.Apps.Add(pair.Key);
            }
            foreach(var pair in features)
                if(ContainsAll(pair.Value,terms,prefixes))results.Features.Add(pair.Key);
            results.Music=ContainsAll(music,terms,prefixes);
            if(results.Count==0&&prefixes)return Match(input,false);
            return results;
        }
        internal SearchResults Find(string input){
            var original=Match(input);
            if(original.Count>0||input.Length<3||input.Length>128)return original;
            // Only retry a missed query. Never modify the text, keyboard layout or selected actions.
            const string latin="qwertyuiop[]asdfghjkl;'zxcvbnm,.";
            const string russian="йцукенгшщзхъфывапролджэячсмитьбю";
            char[] chars=input.ToLowerInvariant().ToCharArray();
            int direction=0;
            for(int i=0;i<chars.Length;i++){
                int en=latin.IndexOf(chars[i]),ru=russian.IndexOf(chars[i]);
                if(en<0&&ru<0)continue;
                int next=en>=0?1:-1;
                if(direction!=0&&direction!=next)return original;
                direction=next;
                chars[i]=en>=0?russian[en]:latin[ru];
            }
            if(direction==0)return original;
            string corrected=new string(chars);
            var retry=Match(corrected);
            if(retry.Count==0)return original;
            retry.Correction=corrected;
            return retry;
        }
    }
}
