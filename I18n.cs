using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Markup;

namespace Lumen
{
    // One embedded dictionary per locale. The stored preference does not depend on
    // the display order, the current Windows language or appearance settings.
    internal static class I18n
    {
        internal static readonly string[] Codes={"auto","en","ru","es","pt-BR","fr","de","zh-CN","ja"};
        internal static readonly string[] Names={"","English","Русский","Español","Português (Brasil)","Français","Deutsch","简体中文","日本語"};
        internal static string FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Lumen","language.txt");
        static readonly Dictionary<string,string> English=Read("en");
        static Dictionary<string,string> current=English;
        internal static string Selection {get; private set;}
        internal static string Code {get; private set;}
        internal static CultureInfo Culture {get; private set;}

        internal static Dictionary<string,string> Read(string locale)
        {
            var result=new Dictionary<string,string>(StringComparer.Ordinal);
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Lang."+locale+".txt"))
            using(var reader=new StreamReader(stream,new UTF8Encoding(false,true))){
                string line;
                while((line=reader.ReadLine())!=null) {
                    if(String.IsNullOrWhiteSpace(line) || line.StartsWith("#"))continue;
                    int at=line.IndexOf('=');
                    if(at<1 || String.IsNullOrWhiteSpace(line.Substring(at+1)))
                        throw new InvalidDataException("Invalid language entry in "+locale);
                    result.Add(line.Substring(0,at),line.Substring(at+1));
                }
            }
            return result;
        }
        internal static string Resolve(string preference,CultureInfo system)
        {
            if(Array.IndexOf(Codes,preference)>0)return preference;
            string language=system.TwoLetterISOLanguageName;
            if(language=="zh")return "zh-CN";
            if(language=="pt")return "pt-BR";
            return Array.IndexOf(Codes,language)>0?language:"en";
        }
        internal static string Load()
        {
            try {
                var value=File.ReadAllText(FileName).Trim();
                if(Array.IndexOf(Codes,value)>=0)return value;
            } catch(IOException){} catch(UnauthorizedAccessException){} catch(System.Security.SecurityException){}
            return "auto";
        }
        internal static void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            string temp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                File.WriteAllText(temp,Selection);
                if(File.Exists(FileName))File.Replace(temp,FileName,null);
                else File.Move(temp,FileName);
            } finally { if(File.Exists(temp))File.Delete(temp); }
        }
        internal static string Get(string key)
        {
            string value;
            return current.TryGetValue(key,out value)?value:English[key];
        }
        internal static string Format(string key,object arg)
        {
            return String.Format(Culture,Get(key),arg);
        }
        internal static string Hotkey(int key)
        {
            return (key==0?"Alt":key==1?"Ctrl + Alt":"Ctrl + Shift")+" + "+Get("Space");
        }
        internal static void Apply(Window window,string preference)
        {
            Selection=Array.IndexOf(Codes,preference)>=0?preference:"auto";
            Code=Resolve(Selection,CultureInfo.CurrentUICulture);
            Culture=CultureInfo.CreateSpecificCulture(Code);
            current=Code=="en"?English:Read(Code);
            window.Language=XmlLanguage.GetLanguage(Culture.IetfLanguageTag);
            foreach(string key in English.Keys)window.Resources["Lang."+key]=Get(key);
            window.Resources["Lang.BackTip"]=Get("Back")+"  ·  Esc";
            window.Resources["Lang.SettingsTip"]=Get("Settings")+"  ·  Ctrl + ,";
            window.Resources["Lang.AltSpace"]=Hotkey(0);
            window.Resources["Lang.CtrlAltSpace"]=Hotkey(1);
            window.Resources["Lang.CtrlShiftSpace"]=Hotkey(2);
        }
    }
}
