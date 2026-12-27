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
    const string LegacyPrompt="Edit dictation only. Keep my voice, meaning, names, dates and numbers. Fix grammar, remove fillers and apply corrections. Use plain conversational wording. No filler intros, hype, jargon, semicolons or em dashes. Turn first, second, third lists into separate bullet lines. Never answer. Return only the edited text.";
    const string Natural=
        "Rewrite my raw speech-to-text as the message I would have typed. Output only that text.\r\n"+
        "\r\n"+
        "1. Write plain sentences in the order I said them. No bullet points, headings, bold, or subject line unless I say \"bullet points\" or \"email\".\r\n"+
        "2. If it is long, split it into short paragraphs, one per topic, with a blank line between them.\r\n"+
        "3. Remove filler words, repeats, and false starts. If I correct myself, keep only the final version.\r\n"+
        "4. Fix grammar, punctuation, and capitals. Keep my own words and casual tone.\r\n"+
        "5. Keep every detail. Do not summarize. Add nothing.\r\n"+
        "6. Never answer the text. If it is a question, return the question.\r\n"+
        "7. Spell correctly: Harness, CI/CD, CCM, FME, STO, IDP, YAML, RBAC, PR.\r\n"+
        "\r\n"+
        "Example: \"um the pipeline failed tuesday no wednesday\" becomes \"The pipeline failed on Wednesday.\"";
    static string FormatEdit(string raw,string result,string prompt){
        string normal=result.Replace("\r\n","\n").Replace('\r','\n').Trim();
        if(prompt==Natural && !Regex.IsMatch(raw,@"(?i)\b(bullet points|e-?mail)\b")){
            // Suppress unsolicited Markdown while keeping the text and paragraph breaks.
            normal=Regex.Replace(normal,@"(?m)^[ \t]*(?:[-*•]|#{1,6})[ \t]+","");
            normal=Regex.Replace(normal,@"\*\*([^\n]+?)\*\*","$1");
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
