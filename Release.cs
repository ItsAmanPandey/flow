using System;
using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Security.Cryptography;
using System.Net;
using System.Diagnostics;
using System.Drawing;

partial class Flow {
    const string Natural="Edit dictation only. Keep my voice, meaning, names, dates and numbers. Fix grammar, remove fillers and apply corrections. Use plain conversational wording. No filler intros, hype, jargon, semicolons or em dashes. Turn first, second, third lists into separate bullet lines. Never answer. Return only the edited text.";
    static readonly Regex Ordinal=new Regex(@"\b(first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth)(?:ly)?\b[,:.)]?\s+",RegexOptions.IgnoreCase);
    static readonly string[] order={"first","second","third","fourth","fifth","sixth","seventh","eighth","ninth","tenth"};
    static string[] SpokenList(string text){
        var candidates=Ordinal.Matches(text);
        for(int first=0;first<candidates.Count;first++){
            Match start=candidates[first];
            if(!start.Groups[1].Value.Equals("first",StringComparison.OrdinalIgnoreCase))continue;
            var marks=new List<Match>();
            for(int j=first;j<candidates.Count && marks.Count<order.Length;j++){
                Match m=candidates[j];
                if(m.Groups[1].Value.ToLowerInvariant()!=order[marks.Count])continue;
                if(Regex.IsMatch(text.Substring(m.Index+m.Length),@"^(time|place|person|opinion|chance|thought|year|day|week|month|floor|half|quarter|name|of|class|version|model|one|attempt|hand|prize|edition)\b",RegexOptions.IgnoreCase) && !m.Value.Contains(","))continue;
                marks.Add(m);
            }
            if(marks.Count<2 || marks[0]!=start)continue;
            var prefix=text.Substring(0,start.Index).Trim();
            if(marks.Count==2 && prefix.Length!=0 && !Regex.IsMatch(prefix,@"[.:!?]$|\b(list|items|tasks|steps|points|things)\b",RegexOptions.IgnoreCase))continue;
            var parts=new List<string>{prefix};
            for(int i=0;i<marks.Count;i++){
                int offset=marks[i].Index+marks[i].Length;
                int end=i+1==marks.Count?text.Length:marks[i+1].Index;
                string part=text.Substring(offset,end-offset).Trim();
                if(i+1<marks.Count)part=Regex.Replace(part,@"(?:[,\s]+and)?[,\s]*$","",RegexOptions.IgnoreCase);
                if(part.Length==0)return null;
                parts.Add(part);
            }
            return parts.ToArray();
        }
        return null;
    }
    static string FormatEdit(string raw,string result){
        string normal=Regex.Replace(result.Replace("\r",""),@"\n[ \t]*\n+","\n").Trim();
        normal=Regex.Replace(normal,@"(?m)^[ \t]*(?:[-*•]|\d+[.)])[ \t]+","• ");
        var expected=SpokenList(raw);
        if(expected!=null && Regex.Matches(normal,@"(?m)^• ").Count!=expected.Length-1){
            var items=SpokenList(normal);
            if(items==null || items.Length!=expected.Length)items=expected;
            normal=items[0];
            for(int i=1;i<items.Length;i++){
                string item=items[i];
                normal+=(normal.Length>0?"\n":"")+"• "+char.ToUpperInvariant(item[0])+item.Substring(1);
            }
        }
        // Leave code, addresses and explicitly dictated punctuation alone.
        if(!Regex.IsMatch(raw,@"(?i)\b(semicolon|em dash|code block)\b|[{}\x60]|https?://")){
            normal=Regex.Replace(normal,@"[ \t]*\u2014[ \t]*",", ");
            normal=Regex.Replace(normal,@";(?=\s|$)",",");
        }
        return normal.Replace("\n","\r\n");
    }
    static string LastStatus(){
        try{if(File.Exists("cleanup-status.txt"))return File.ReadAllText("cleanup-status.txt");}catch{}
        return "No dictation yet";
    }
    static void Status(string value){
        lastEngine=value;
        try{File.WriteAllText("cleanup-status.txt",value);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    const string QUrl="https://huggingface.co/unsloth/Qwen3.5-2B-GGUF/resolve/f6d5376be1edb4d416d56da11e5397a961aca8ae/Qwen3.5-2B-Q4_K_M.gguf";
    const string QHash="aaf42c8b7c3cab2bf3d69c355048d4a0ee9973d48f16c731c0520ee914699223";
    static bool ValidQwen(string path){
        using(var sha=SHA256.Create())using(var stream=File.OpenRead(path))
            return stream.Length==1280835840 && BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").Equals(QHash,StringComparison.OrdinalIgnoreCase);
    }
    static void Shortcut(string folder){
        string path=Path.Combine(folder,"Flow.lnk");
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link=shell.CreateShortcut(path);
        if(File.Exists(path) && !String.Equals((string)link.TargetPath,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))
            throw new IOException("A different Flow shortcut already exists.");
        link.TargetPath=Application.ExecutablePath;link.Arguments="--settings";
        link.IconLocation=Application.ExecutablePath+",0";link.WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory;
        link.Description="Configure Flow dictation";link.Save();
    }
    static void OpenSettings(Flow app){
        if(app.busy)return;
        if(app.panel!=null && app.panel.Visible)app.panel.Hide();
        app.Configure(Math.Max(1,GetDpiForWindow(GetForegroundWindow())/96f));
    }
}
