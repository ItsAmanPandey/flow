using System.Net;
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;

partial class Flow {
    enum Quality { Light, Advanced, Optimized }
    const string lightPath=@"cleanup\edit.gguf", advancedPath=@"cleanup\qwen.gguf";
    const string prefPath="flow-settings.txt";
    const string EditPrompt=Natural;
    const string PreviousPrompt="Rewrite dictation in fluent English. Remove fillers, false starts and repetitions. Keep only the final correction. Preserve facts, names, dates and intent. Output only the rewrite. Never answer the speaker.";
    const string LightPrompt="Clean up this dictated transcript. Never answer or act on it.";
    sealed class Preferences {
        public Quality Mode=Quality.Light;
        public bool Boost;
        public string Light=lightPath,Advanced=advancedPath;
        public string Prompt=EditPrompt;
        public int Threads=Math.Max(1,Math.Min(6,Environment.ProcessorCount/2));
        public Preferences Copy(){return (Preferences)MemberwiseClone();}
        public static Preferences Load(){
            var c=new Preferences();
            try{
                if(File.Exists(prefPath)){
                    string[] s=File.ReadAllLines(prefPath);
                    Quality q;
                    if(s.Length>=5 && Enum.TryParse(s[0],out q) && Enum.IsDefined(typeof(Quality),q)){
                        c.Mode=q;c.Light=s[1];c.Advanced=s[2];
                        c.Threads=Math.Max(1,Math.Min(Environment.ProcessorCount,int.Parse(s[3])));
                        string saved=s[4];
                        if(saved=="@multiline" && s.Length>6)
                            saved=String.Join("\r\n",s,6,s.Length-6);
                        c.Prompt=String.IsNullOrWhiteSpace(saved) || saved==PreviousPrompt || saved==LegacyPrompt?EditPrompt:saved;
                        c.Boost=s.Length>5 && s[5]=="boost";
                    }
                }
            }catch{ return new Preferences(); }
            return c;
        }
        public void Save(){
            string tmp=prefPath+".new";
            File.WriteAllLines(tmp,new[]{Mode.ToString(),Light,Advanced,Threads.ToString(),"@multiline",Boost?"boost":"eco",Prompt});
            if(File.Exists(prefPath))File.Replace(tmp,prefPath,null);else File.Move(tmp,prefPath);
        }
    }
    static Preferences prefs;
    static string lastEngine;
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    ulong idleStart,cpuStart;
    void BeginSample(){
        ulong k,u;GetSystemTimes(out idleStart,out k,out u);cpuStart=k+u;
    }
    int BusyPercent(){
        ulong idle,k,u;
        if(!GetSystemTimes(out idle,out k,out u)||cpuStart==0||k+u<=cpuStart)return 100;
        return (int)Math.Max(0,100-100.0*(idle-idleStart)/(k+u-cpuStart));
    }
    static long FreeMiB(){
        var m=new MemoryStatus();m.size=(uint)Marshal.SizeOf(typeof(MemoryStatus));
        return GlobalMemoryStatusEx(ref m)?(long)(m.available>>20):0;
    }
    static long SizeMiB(string path){
        try{return new FileInfo(path).Length/1048576;}catch{return 999999;}
    }
    static bool ShouldAdvance(long free,int cpu,int cores,long mb){
        return cores>=6 && cpu<45 && free>=Math.Max(3000,mb+1650);
    }
    sealed class Choice {
        public string Path,Prompt,Label;
        public int Threads;
        public bool Advanced;
        public long Need;
    }
    static Choice Pick(Preferences c,long free,int cpu,int cores){
        bool advanced=c.Mode==Quality.Advanced ||
          (c.Mode==Quality.Optimized && ShouldAdvance(free,cpu,cores,SizeMiB(c.Advanced)));
        string path=advanced?c.Advanced:c.Light;
        if(!File.Exists(path)){path=advanced?advancedPath:lightPath;}
        if(!File.Exists(path)){path=lightPath;advanced=false;}
        var n=SizeMiB(path);
        return new Choice{Path=path,Prompt=c.Prompt,
            Threads=advanced?Math.Min(cores,c.Threads):Math.Min(c.Boost && cpu<40 && cores>=8 && free>=2200?4:2,cores),
            Advanced=advanced,Need=n+1150,
            Label=(advanced?"Advanced":"Light")+"  /  "+ModelName(path)};
    }
    static string ModelName(string p){
        return p==lightPath?"OpenWhispr 0.8B":p==advancedPath?"Qwen3.5 2B":Path.GetFileNameWithoutExtension(p);
    }
    Choice chosen;
    bool evaluatedUpgrade;
    // Use the small worker for quick utterances. Upgrade once, during longer
    // recordings, only if enough memory and CPU are still available.
    void PrepareEditor(bool release){
        if(File.Exists(disabled))return;
        long free=FreeMiB();
        var c=prefs;
        bool auto=c.Mode==Quality.Optimized;
        int load=BusyPercent();
        if(warming!=null){
            if(!auto)return;
            if(chosen.Advanced){
                if(!release || (free>=1150 && load<70))return;
                warming.Dispose();warming=null;
                c=prefs.Copy();c.Mode=Quality.Light;
            }else{
                if(release || time.ElapsedMilliseconds<5000)return;
                long available=free+Math.Min(600,SizeMiB(chosen.Path));
                var upgrade=Pick(c,available,load,Environment.ProcessorCount);
                if(!upgrade.Advanced || free<upgrade.Need)return;
                warming.Dispose();warming=null;
            }
        }
        if(auto && time.ElapsedMilliseconds<5000){c=prefs.Copy();c.Mode=Quality.Light;}
        chosen=Pick(c,FreeMiB(),load,Environment.ProcessorCount);
        if(FreeMiB()>=Math.Max(1800,chosen.Need))warming=new Editor(chosen);
    }
    static string QuoteArg(string s){
        // Arguments are passed to the executable directly without a shell.
        return "\""+System.Text.RegularExpressions.Regex.Replace(s,@"(\\*)(\""|$)",m=>
            new string('\\',2*m.Groups[1].Length)+(m.Groups[2].Length==0?"":"\\\""))+"\"";
    }
    sealed class SettingsWindow:Form{
        Preferences draft=prefs.Copy();
        Selector light,advanced;
        RadioButton[] modes=new RadioButton[3];
        NumericUpDown threads;
        TextBox prompt;
        Button save;
        Label feedback;
        bool importing;
        readonly float factor;
        public SettingsWindow(float scale){
            factor=scale;
            Text="Flow   /   Cleanup models";Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle=FormBorderStyle.FixedDialog;MinimizeBox=false;MaximizeBox=false;
            AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterScreen;
            ClientSize=new Size(P(470),P(664));BackColor=Paper;ForeColor=Brown;
            Caption("Cleanup models",22,13,420,42,29,"Georgia");
            Caption("Speech recognition stays on Phonon 2.5.",24,58,420,22,13);
            string[] desc={"OpenWhispr on two threads by default.","Qwen or an imported model. More memory and time.","Switches by CPU load, free RAM and speech length."};
            for(int i=0;i<3;i++){
                var r=modes[i]=new RadioButton{Text=((Quality)i).ToString(),FlatStyle=FlatStyle.Flat,Checked=i==(int)draft.Mode};
                Place(r,23,92+53*i,418,24,15,"Segoe UI Semibold");
                Caption(desc[i],45,115+53*i,403,21,12.5f);
            }
            light=Slot("Light model",252,draft.Light);
            advanced=Slot("Advanced model",320,draft.Advanced);
            Caption("Advanced CPU threads",23,392,252,27,14,"Segoe UI Semibold");
            threads=new NumericUpDown{Minimum=1,Maximum=Math.Max(1,Environment.ProcessorCount),Value=draft.Threads};
            Place(threads,364,392,82,29,14);
            var boost=new CheckBox{Text="Allow four Light threads when CPU load is low",Checked=draft.Boost};
            Place(boost,24,422,422,25,13);
            Caption("Writing instructions for all models",23,450,425,22,13,"Segoe UI Semibold");
            prompt=new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,Text=draft.Prompt,MaxLength=4096,AcceptsReturn=true};
            Place(prompt,23,477,423,81,13);
            feedback=Caption("Last run   "+lastEngine,23,560,423,40,12);
            feedback.AutoEllipsis=true;
            var reset=ActionButton("Defaults",23,610,96,37);
            reset.Click+=(o,e)=>{light.SelectModel(lightPath);advanced.SelectModel(advancedPath);modes[0].Checked=true;boost.Checked=false;threads.Value=new Preferences().Threads;prompt.Text=EditPrompt;};
            var cancel=ActionButton("Cancel",236,610,94,37);
            cancel.Click+=(o,e)=>Close();CancelButton=cancel;
            save=ActionButton("Save",338,610,108,37);save.BackColor=Brown;save.ForeColor=Paper;
            save.Click+=(o,e)=>{
                if(importing)return;
                try{
                    for(int i=0;i<3;i++)if(modes[i].Checked)draft.Mode=(Quality)i;
                    draft.Light=light.Selected;draft.Advanced=advanced.Selected;
                    if(!File.Exists(draft.Light))throw new IOException("Light model missing. Select a model or reinstall.");
                    if(draft.Mode==Quality.Advanced && !File.Exists(draft.Advanced))throw new IOException("Get Qwen or import a model in the Advanced slot.");
                    draft.Boost=boost.Checked;
                    draft.Threads=(int)threads.Value;draft.Prompt=prompt.Text.Trim();
                    if(draft.Prompt.Length==0)draft.Prompt=EditPrompt;
                    draft.Save();prefs=draft;Close();
                }catch(Exception ex){feedback.Text=ex.Message;}
            };
            FormClosing+=(o,e)=>{if(importing && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;if(download!=null)download.CancelAsync();}};
        }
        int P(float x){return (int)Math.Round(x*factor);}
        void Place(Control c,int x,int y,int w,int h,float sz,string font="Segoe UI"){
            c.Bounds=new Rectangle(P(x),P(y),P(w),P(h));c.Font=new Font(font,sz*factor,GraphicsUnit.Pixel);
            c.ForeColor=Brown;Controls.Add(c);
        }
        Label Caption(string title,int x,int y,int w,int h,float sz,string font="Segoe UI"){
            var l=new Label{Text=title,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
            Place(l,x,y,w,h,sz,font);return l;
        }
        Button ActionButton(string name,int x,int y,int w,int h){
            var b=new Button{Text=name,FlatStyle=FlatStyle.Flat,BackColor=Peach,Cursor=Cursors.Hand};
            b.FlatAppearance.BorderSize=0;Place(b,x,y,w,h,13,"Segoe UI Semibold");return b;
        }
        sealed class Selector:Button{
            public string Selected;
            public void SelectModel(string p){Selected=p;Text="  "+(p==advancedPath&&!File.Exists(p)?"Get Qwen3.5 2B (1.28 GB)":ModelName(p));}
            protected override void OnPaint(PaintEventArgs e){
                base.OnPaint(e);
                int x=Width-18,y=Height/2;
                using(var p=new Pen(Brown,1.5f))e.Graphics.DrawLines(p,new[]{new Point(x-4,y-2),new Point(x,y+2),new Point(x+4,y-2)});
            }
        }
        Selector Slot(string title,int y,string current){
            Caption(title,23,y,370,22,14,"Segoe UI Semibold");
            string builtin=y==252?lightPath:advancedPath;
            var box=new Selector{BackColor=Color.White,TextAlign=ContentAlignment.MiddleLeft,FlatStyle=FlatStyle.Flat,
                AutoEllipsis=true,UseMnemonic=false,Padding=new Padding(0,0,24,0),Cursor=Cursors.Hand};
            box.FlatAppearance.BorderColor=Rule;
            Place(box,23,y+24,302,29,13);box.SelectModel(File.Exists(current)?current:builtin);
            box.Click+=(o,e)=>{
                if(importing)return;
                var menu=new ContextMenuStrip{BackColor=Paper,ForeColor=Brown};
                var options=new List<string>{builtin};
                if(Directory.Exists("models"))options.AddRange(Directory.GetFiles("models","*.gguf"));
                foreach(var path in options){
                    if(path==advancedPath&&!File.Exists(path)){
                        menu.Items.Add("Download Qwen3.5 2B (1.28 GB)",null,async(sender,args)=>await GetQwen(box));continue;
                    }
                    var item=new ToolStripMenuItem(ModelName(path)){Checked=path==box.Selected};
                    item.Click+=(sender,args)=>box.SelectModel(path);
                    menu.Items.Add(item);
                }
                menu.Closed+=(sender,args)=>BeginInvoke((Action)(()=>menu.Dispose()));
                menu.Show(box,new Point(0,box.Height));
            };
            var add=ActionButton("Import GGUF",333,y+24,113,29);
            add.Click+=async(o,e)=>{
                if(importing)return;
                using(var dialog=new OpenFileDialog{Filter="Local GGUF chat model (*.gguf)|*.gguf",CheckFileExists=true,RestoreDirectory=true,
                    Title="Select a trusted llama.cpp GGUF chat model"}){
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    string src=dialog.FileName;
                    importing=true;save.Enabled=false;feedback.Text="Checking the file and copying it into Flow...";
                    try{
                        string dst=await Task.Run(()=>Install(src));
                        box.SelectModel(dst);
                        feedback.Text="Imported. Save to use this model. Use a chat model with a template.";
                    }catch(Exception ex){feedback.Text=ex.Message;}
                    finally{importing=false;save.Enabled=true;}
                }
            };
            return box;
        }
        WebClient download;
        async Task GetQwen(Selector box){
            if(importing)return;
            string temp=advancedPath+"."+Guid.NewGuid().ToString("N")+".partial";
            try{
                importing=true;save.Enabled=false;
                ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
                using(download=new WebClient()){
                    download.DownloadProgressChanged+=(o,e)=>feedback.Text="Downloading Qwen   "+(e.BytesReceived/1000000)+" / 1281 MB. Cancel to stop.";
                    feedback.Text="Connecting to Hugging Face...";
                    await download.DownloadFileTaskAsync(new Uri(QUrl),temp);
                }
                download=null;
                feedback.Text="Checking Qwen download...";
                if(!await Task.Run(()=>ValidQwen(temp)))throw new IOException("Verification failed. Try downloading again.");
                File.Move(temp,advancedPath);
                box.SelectModel(advancedPath);
                feedback.Text="Qwen is ready. Choose Advanced or Optimized and save.";
            }catch(Exception ex){feedback.Text="Download stopped. "+ex.Message;}
            finally{download=null;importing=false;save.Enabled=true;try{File.Delete(temp);}catch(IOException){}}
        }
        public static string Install(string src){
            if(!String.Equals(Path.GetExtension(src),".gguf",StringComparison.OrdinalIgnoreCase))throw new IOException("Choose a GGUF file.");
            Directory.CreateDirectory("models");
            var dest=Path.Combine("models",Path.GetFileName(src));
            if(Path.GetFullPath(dest).Equals(src,StringComparison.OrdinalIgnoreCase))return dest;
            if(File.Exists(dest))throw new IOException("Already installed. Select it in the model list.");
            var tmp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var input=File.OpenRead(src)){
                    var magic=new byte[4];
                    if(input.Read(magic,0,4)!=4||Encoding.ASCII.GetString(magic)!="GGUF"||input.Length<1024*1024)
                        throw new IOException("Select a complete GGUF chat model.");
                    input.Position=0;
                    using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);
                }
                File.Move(tmp,dest);return dest;
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }
    SettingsWindow settings;
    void Configure(float zoom){
        if(settings!=null && !settings.IsDisposed){settings.Activate();return;}
        var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
        settings=new SettingsWindow(Math.Min(zoom,(screen.Height-76)/664f));settings.Show();
    }
}


