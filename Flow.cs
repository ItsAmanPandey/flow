using System.Drawing.Drawing2D;
using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

partial class Flow : Form {
    [DllImport("user32")] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
    [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32")] static extern short GetAsyncKeyState(int v);
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern uint SendInput(uint n, Input[] keys,int size);
    [StructLayout(LayoutKind.Explicit,Size=40)] struct Input {
        [FieldOffset(0)] public int type;
        [FieldOffset(10)] public ushort code;
        [FieldOffset(12)] public int flags;
    }
    [StructLayout(LayoutKind.Sequential,Pack=2)] struct Format {
        public ushort tag,channels;
        public int rate,bytes;
        public ushort align,bits,extra;
    }
    [StructLayout(LayoutKind.Sequential)] struct Header {
        public IntPtr data;
        public int length, recorded;
        public IntPtr user;
        public int flags,loops;
        public IntPtr next,reserved;
    }
    [DllImport("winmm")] static extern int waveInOpen(out IntPtr h,int dev,ref Format fmt,IntPtr cb,IntPtr inst,int flags);
    [DllImport("winmm")] static extern int waveInPrepareHeader(IntPtr h,IntPtr p,int size);
    [DllImport("winmm")] static extern int waveInAddBuffer(IntPtr h,IntPtr p,int size);
    [DllImport("winmm")] static extern int waveInStart(IntPtr h);
    [DllImport("winmm")] static extern int waveInReset(IntPtr h);
    [DllImport("winmm")] static extern int waveInUnprepareHeader(IntPtr h,IntPtr p,int size);
    [DllImport("winmm")] static extern int waveInClose(IntPtr h);
    [DllImport("kernel32.dll")] static extern IntPtr LocalAlloc(uint flags,UIntPtr bytes);
    const int capacity=32000*45;
    int size=Marshal.SizeOf(typeof(Header));
    IntPtr mic,header,data,target;
    bool busy,prepared,cancelled;
    Process pending;
    Editor warming;
    bool triedWarm;
    const int warmDelay=1100;
    [StructLayout(LayoutKind.Sequential)] struct MemoryStatus {
        public uint size,load;
        public ulong total,available,pageTotal,pageAvailable,virtualTotal,virtualAvailable,extended;
    }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryStatus m);
    static bool CanOverlap(){
        var m=new MemoryStatus();
        m.size=(uint)Marshal.SizeOf(typeof(MemoryStatus));
        return GlobalMemoryStatusEx(ref m) && m.available>=1800UL*1024*1024;
    }
    void CancelPreload(){
        if(warming!=null){warming.Dispose();warming=null;}
        var p=pending;
        pending=null;
        if(p==null)return;
        try{p.StandardInput.Close();}catch(IOException){}
        finally{p.Dispose();}
    }
    string last="";
    NotifyIcon tray=new NotifyIcon();
    Timer tick=new Timer{Interval=35};
    Stopwatch time=new Stopwatch();

    // Keep the global hotkey on a stable handle. Give each dictation its own
    // overlay on the current desktop, independent of the sign-in window.
    sealed class DictationBar : Form {
        public DictationBar(){
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
            StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x080800A0;return p;}}
    }
    DictationBar bar;
    long nextPosition;
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int w,int h,uint flags);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr window);
    void CloseBar(){
        if(bar!=null){bar.Dispose();bar=null;}
    }
    static readonly string startup=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"Flow.lnk");
    static void Startup(bool enable){
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link=shell.CreateShortcut(startup);
        if(File.Exists(startup) && !String.Equals((string)link.TargetPath,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))
            throw new IOException("A different Flow shortcut exists in Startup.");
        if(!enable){File.Delete(startup);return;}
        link.TargetPath=Application.ExecutablePath;
        link.WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory;
        link.Description="Flow local dictation";
        link.Arguments="--login";
        link.Save();
    }
    Flow(){
        FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual; AutoScaleMode=AutoScaleMode.None;

        tray.Text="Flow  |  Hold Ctrl + Space to dictate";
        tray.Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        tray.MouseClick+=(o,e)=>OpenPanel(true);
        tick.Tick+=(o,a)=>{
            if(mic!=IntPtr.Zero && !triedWarm && time.ElapsedMilliseconds>=warmDelay){
                triedWarm=true;
                PrepareEditor(false);
            }
            if(mic!=IntPtr.Zero && !evaluatedUpgrade && time.ElapsedMilliseconds>=5000){
                evaluatedUpgrade=true;
                if(prefs.Mode==Quality.Optimized)PrepareEditor(false);
            }
            if(bar!=null && time.ElapsedMilliseconds>=nextFrame)PaintBar();
            if(GetForegroundWindow()!=target) cancelled=true;
            if(GetAsyncKeyState(27)<0){cancelled=true; Stop(true);}
            else if(mic!=IntPtr.Zero && (GetAsyncKeyState(32)>=0 || GetAsyncKeyState(17)>=0 || time.ElapsedMilliseconds>=45000)) Stop(false);
        };
    }
    void OpenPanel(bool toggle){
        if(busy)return;
        if(panel==null || panel.IsDisposed)panel=new TrayPanel(this);
        if(panel.Visible && !toggle){panel.Activate();return;}
        panel.Open();
    }
    void Tip(string s){tray.ShowBalloonTip(3000,"Flow",s,ToolTipIcon.Info);}
    enum Phase { Recording, Transcribing, Polishing }
    Phase phase;
    long nextFrame;
    float level;
    float scale=1;
    readonly short[] samples=new short[640];
    [StructLayout(LayoutKind.Sequential)] struct ClockInfo { public int kind,pos,padding; }
    [DllImport("winmm")] static extern int waveInGetPosition(IntPtr device,ref ClockInfo pos,int size);
    [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32")] static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dc,ref Point dest,ref Size dims,IntPtr src,ref Point origin,int key,ref int blend,int flags);
    static GraphicsPath Round(float x,float y,float w,float h,float r){
        var path=new GraphicsPath();
        float d=r*2;
        path.AddArc(x,y,d,d,180,90);path.AddArc(x+w-d,y,d,d,270,90);
        path.AddArc(x+w-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    void Meter(){
        // Read a short slice behind the capture cursor, never open a second input.
        var pos=new ClockInfo{kind=4};
        if(mic==IntPtr.Zero || waveInGetPosition(mic,ref pos,12)!=0 || pos.kind!=4)return;
        int stop=Math.Min(capacity,pos.pos&~1)-1280;
        if(stop<samples.Length*2)return;
        Marshal.Copy(IntPtr.Add(data,stop-samples.Length*2),samples,0,samples.Length);
        double sq=0;
        foreach(short v in samples)sq+=(double)v*v;
        float value=(float)Math.Min(1,Math.Sqrt(Math.Sqrt(sq/samples.Length)/2300));
        level=Math.Max(level*.68f,value);
    }
    bool PaintBar(){
        if(bar==null || bar.IsDisposed)return false;
        bool position=time.ElapsedMilliseconds>=nextPosition || !bar.Visible || !IsWindowVisible(bar.Handle);
        if(position){
            var area=Screen.FromHandle(target).WorkingArea;
            scale=Math.Max(1f,GetDpiForWindow(target)/96f);
            int w=(int)Math.Round(240*scale),h=(int)Math.Round(76*scale);
            if(bar.WindowState!=FormWindowState.Normal)bar.WindowState=FormWindowState.Normal;
            bar.Bounds=new Rectangle(area.Left+(area.Width-w)/2,area.Bottom-h-(int)(9*scale),w,h);
        }
        if(phase==Phase.Recording)Meter();
        nextFrame=time.ElapsedMilliseconds+60;
        using(var bmp=Frame(phase,time.Elapsed.TotalSeconds,level,scale)){
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero),image=bmp.GetHbitmap(Color.FromArgb(0)),before=SelectObject(dc,image);
            try{
                var start=Point.Empty;var dims=bmp.Size;var dest=bar.Location;
                int blend=0x01ff0000;
                if(!UpdateLayeredWindow(bar.Handle,IntPtr.Zero,ref dest,ref dims,dc,ref start,0,ref blend,2))return false;
                if(position){
                    if(!bar.Visible)bar.Show();
                    // HWND_TOPMOST, no move/resize, no focus change, show even after hidden startup.
                    if(!SetWindowPos(bar.Handle,new IntPtr(-1),0,0,0,0,0x0053))return false;
                    nextPosition=time.ElapsedMilliseconds+500;
                }
                return true;
            }finally{SelectObject(dc,before);DeleteObject(image);DeleteDC(dc);}
        }
    }
    void Badge(Phase state){
        phase=state;
        if(state==Phase.Recording){
            CloseBar();
            level=.55f;
            bar=new DictationBar();
        }
        nextPosition=0;
        if(!PaintBar())throw new Exception("Could not show the dictation bar.");
    }
    void Check(int rc){if(rc!=0)throw new Exception("Microphone error "+rc+". Check the default input and Windows microphone permissions.");}
    protected override void WndProc(ref Message m){
        if(m.Msg==0x312 && !busy){
            if(panel!=null && panel.Visible){panel.Hide();return;}
            busy=true; cancelled=false; target=GetForegroundWindow();
            try{
                var f=new Format{tag=1,channels=1,rate=16000,bytes=32000,align=2,bits=16};
                Check(waveInOpen(out mic,-1,ref f,IntPtr.Zero,IntPtr.Zero,0));
                data=LocalAlloc(0x40,(UIntPtr)capacity);
                if(data==IntPtr.Zero)throw new OutOfMemoryException();
                header=Marshal.AllocHGlobal(size);
                Marshal.StructureToPtr(new Header{data=data,length=capacity},header,false);
                Check(waveInPrepareHeader(mic,header,size));prepared=true;
                Check(waveInAddBuffer(mic,header,size)); Check(waveInStart(mic));
                chosen=null;evaluatedUpgrade=false;BeginSample();triedWarm=false;time.Restart();Badge(Phase.Recording);tick.Start();pending=Preload();
            } catch(Exception ex){tick.Stop();CancelPreload();Release();CloseBar();busy=false;Tip(ex.Message);}
        }
        base.WndProc(ref m);
    }
    void Release(){
        if(mic!=IntPtr.Zero){
            waveInReset(mic);
            if(prepared)waveInUnprepareHeader(mic,header,size);
            waveInClose(mic);
        }
        Marshal.FreeHGlobal(header);Marshal.FreeHGlobal(data);
        data=header=mic=IntPtr.Zero;prepared=false;
    }
    async void Stop(bool discard){
        if(mic==IntPtr.Zero)return;
        try{
            Check(waveInReset(mic));
            int n=((Header)Marshal.PtrToStructure(header,typeof(Header))).recorded;
            if(discard || n<6000)return;
            byte[] audio=new byte[n]; Marshal.Copy(data,audio,0,n);Release();
            Badge(Phase.Transcribing);
            var active=pending;pending=null;
            string result;
            var speech=Task.Run(()=>Recognize(audio,active));
            bool smart=!File.Exists(disabled);
            try{
                if(smart)PrepareEditor(true);
                result=await speech;
                if(result==""){Tip("No speech detected.");return;}
                original=result;if(!smart)Status("Cleanup off");
                if(smart){
                    Badge(Phase.Polishing);
                    if(warming==null)warming=new Editor(chosen);
                    var editor=warming;
                    string raw=result;
                    result=await Task.Run(()=>editor.Apply(raw));
                    Status(editor.Description+"  /  "+(editor.Reason??"OK"));
                    if(editor.UsedOriginal)Tip(editor.Reason+". Using the original transcript.");
                }
            }finally{CancelPreload();}
            if(RepeatedMarks(result)){
                last="";
                Tip("Repetition detected in the original transcript. Review it with Copy original transcript.");
                return;
            }
            last=result;
            for(int i=0;i<40 && GetAsyncKeyState(17)<0;i++)await Task.Delay(25);
            if(cancelled || !ActiveTarget(target) || !await TypeText(result,target,()=>cancelled))
                Tip("Typing stopped. Copy last dictation has the full text.");
        }catch(Exception ex){Tip(ex.Message);}
        finally{tick.Stop(); CancelPreload(); Release(); CloseBar();busy=false;}
    }
    string original="";
    static readonly string disabled=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"cleanup.off");
    // Start the one-turn chat worker before the transcript exists. Only its
    // fixed system message is on the command line. Dictation travels via stdin.
    // Character length alone can be satisfied by punctuation after a lost paragraph.
    static bool RepeatedMarks(string text){
        return Regex.IsMatch(text,@"(?:[.\u2026\u3002,!?;:\uFF0C\uFF01\uFF1F]\s*){10,}|([^\s\p{N}])\1{11,}");
    }
    static string CheckedEdit(string raw,string edited){
        if(String.IsNullOrWhiteSpace(edited) || RepeatedMarks(edited))return raw;
        const string word=@"[\p{L}\p{N}]+";
        var before=Regex.Matches(raw,word);
        var after=Regex.Matches(edited,word);
        if(before.Count>0 && after.Count==0)return raw;
        if(before.Count>=20 && after.Count*5<before.Count*3)return raw;
        if(after.Count>before.Count*2+8)return raw;
        if(Regex.IsMatch(edited,@"(?i)\b([\p{L}\p{N}]+)(?:[\s,.;!?]+\1\b){5,}"))return raw;
        // Detect sustained loops of two to eight words (language-model degeneration).
        for(int span=2;span<=8;span++){
            int run=0;
            for(int i=span;i<after.Count;i++){
                if(String.Equals(after[i].Value,after[i-span].Value,StringComparison.OrdinalIgnoreCase)){
                    if(++run>=span*3)return raw;
                }else run=0;
            }
        }
        return edited;
    }
    sealed class Editor : IDisposable {
        Process proc;
        Task<string> output,errors;
        Exception startupError;
        public string Description;
        readonly string instructions;
        public Editor(Choice choice=null){
            if(choice==null)choice=Pick(prefs,FreeMiB(),100,Environment.ProcessorCount);
            Description=choice.Label;instructions=choice.Prompt;
            int threads=choice.Threads;
            try{
                var info=new ProcessStartInfo(@"cleanup\llama-completion.exe",
                    "-m "+QuoteArg(choice.Path)+" -t "+threads+" -tb "+threads+
                    " -ngl 0 -c 1536 -b 128 -ub 128 -n 512 --temp 0 --offline --no-repack --no-warmup --no-escape -cnv -st --reasoning off --no-display-prompt --no-context-shift --simple-io -sys "+QuoteArg(choice.Prompt)+(choice.Path==advancedPath?" --jinja --chat-template-file cleanup/flow-qwen.jinja":"")){
                    CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,
                    RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8};
                if(SizeMiB(choice.Path)+460>FreeMiB())throw new Exception("Insufficient free memory.");
                proc=Process.Start(info);
                proc.PriorityClass=ProcessPriorityClass.BelowNormal;
                output=proc.StandardOutput.ReadToEndAsync();
                errors=proc.StandardError.ReadToEndAsync();
            } catch(Exception ex){startupError=ex;}
        }
        public string Reason;
        public bool UsedOriginal {get;private set;}
        public string Apply(string text){
            try{
                var candidate=Generate(text);
                var result=CheckedEdit(text,candidate);
                UsedOriginal=!String.Equals(candidate,result,StringComparison.Ordinal);
                if(UsedOriginal){
                    Reason=RepeatedMarks(candidate)?"Repeated punctuation":Regex.Matches(candidate,@"[\p{L}\p{N}]+").Count*5<Regex.Matches(text,@"[\p{L}\p{N}]+").Count*3?"Too many words removed":"Repetitive or unexpected edit";
                    return text;
                }
                return FormatEdit(text,result,instructions);
            }catch(Exception ex){
                Reason=ex is InvalidDataException?ex.Message:
                    proc!=null && proc.HasExited && proc.ExitCode!=0?"Model process exited ("+proc.ExitCode+")":"Cleanup worker error";
                UsedOriginal=true;
                return text;
            }
        }
        string Generate(string text){
            if(startupError!=null)throw new InvalidDataException(startupError.Message=="Insufficient free memory."?"Low available RAM":"Model could not start");
            text=text.Replace("<|","<\u200B|").Replace("</transcript>","<\u200B/transcript>").Replace("\r"," ").Replace("\n"," ");
            // The interactive reader joins continued lines before tokenizing.
            byte[] buf=Encoding.UTF8.GetBytes("<transcript>\\\n"+text+"\\\n</transcript>\n");
            if(!Task.Run(()=>{proc.StandardInput.BaseStream.Write(buf,0,buf.Length);proc.StandardInput.Close();}).Wait(10000))
                throw new InvalidDataException("Model input timed out");
            if(!proc.WaitForExit(60000))throw new InvalidDataException("Cleanup exceeded 60 seconds");
            string s=output.Result.Trim();
            const string end="[end of text]";
            if(proc.ExitCode!=0)throw new InvalidDataException("Model process exited ("+proc.ExitCode+")");
            if(!s.StartsWith("> ") || !s.EndsWith(end))throw new InvalidDataException("Incomplete model output");
            s=s.Substring(2,s.Length-end.Length-2).Trim();
            if(s.Length==0 || s.Length>2*text.Length+50 || s.Length*4<text.Length ||
                Regex.IsMatch(s,@"<\||</?(think|transcript)>|[\x00-\x08\x0b\x0c\x0e-\x1f]"))
                throw new InvalidDataException(s.Length*4<text.Length?"Edit too short":"Unexpected model output");
            return s;
        }
        public void Dispose(){
            if(proc==null)return;
            try{if(!proc.HasExited){proc.Kill();proc.WaitForExit();}}
            catch(InvalidOperationException){}
            finally{proc.Dispose();}
        }
    }
    static string Clean(string text){using(var editor=new Editor())return editor.Apply(text);}

    static bool ActiveTarget(IntPtr window){
        if(window==IntPtr.Zero || GetForegroundWindow()!=window)return false;
        foreach(int key in new[]{16,17,18,27,91,92})
            if(GetAsyncKeyState(key)<0)return false;
        return true;
    }
    // Modern Windows Notepad can coalesce or repeat VK_PACKET bursts.
    // Deliver one undoable replacement to its focused native editor instead.
    [StructLayout(LayoutKind.Sequential)]
    struct GuiThread {
        public int size,flags;
        public IntPtr active,focus,capture,menu,move,caret;
        public int left,top,right,bottom;
    }
    [DllImport("user32.dll")]static extern bool GetGUIThreadInfo(uint id,ref GuiThread info);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint process);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,StringBuilder name,int count);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageTimeoutW",ExactSpelling=true)]
    static extern IntPtr EditMessage(IntPtr hwnd,uint msg,IntPtr param,string value,uint flags,uint timeout,out UIntPtr response);
    static bool? InsertInNotepad(IntPtr window,string text){
        uint pid;
        GetWindowThreadProcessId(window,out pid);
        try{
            using(var p=Process.GetProcessById((int)pid))
                if(!p.ProcessName.Equals("notepad",StringComparison.OrdinalIgnoreCase))return null;
        }catch{return null;}
        var gui=new GuiThread{size=Marshal.SizeOf(typeof(GuiThread))};
        if(!GetGUIThreadInfo(0,ref gui)||gui.active!=window||gui.focus==IntPtr.Zero)return false;
        var cls=new StringBuilder(128);
        GetClassName(gui.focus,cls,cls.Capacity);
        uint child;GetWindowThreadProcessId(gui.focus,out child);
        if(child!=pid || !(cls.ToString().StartsWith("RichEdit",StringComparison.OrdinalIgnoreCase) ||
            cls.ToString().Equals("Edit",StringComparison.OrdinalIgnoreCase)))return false;
        UIntPtr before,after,unused;
        if(EditMessage(gui.focus,0xB0,IntPtr.Zero,null,2,500,out before)==IntPtr.Zero)return false;
        if(!ActiveTarget(window))return false;
        if(EditMessage(gui.focus,0xC2,new IntPtr(1),text,2,2500,out unused)==IntPtr.Zero)return false;
        if(EditMessage(gui.focus,0xB0,IntPtr.Zero,null,2,500,out after)==IntPtr.Zero)return false;
        return before.ToUInt64()>=0xffffffffUL || after.ToUInt64()>=0xffffffffUL ||
            (after.ToUInt64()&65535UL)!=(before.ToUInt64()&65535UL);
    }
    // Pace VK_PACKET events so UI frameworks can consume the previous batch.
    // Yield to the UI thread and check focus between batches.
    static async Task<bool> TypeText(string s,IntPtr window,Func<bool> stop){
        if(stop()||!ActiveTarget(window))return false;
        bool? inserted=InsertInNotepad(window,s);
        if(inserted.HasValue)return inserted.Value;
        // Keep pasted lines distinct without sending the Enter key to a chat.
        s=s.Replace("\r\n","\n").Replace('\n','\u2028');
        for(int offset=0;offset<s.Length;){
            if(stop() || !ActiveTarget(window))return false;
            int count=Math.Min(10,s.Length-offset);
            if(offset+count<s.Length && char.IsHighSurrogate(s[offset+count-1]))count--;
            var keys=new Input[count*2];
            for(int i=0;i<keys.Length;i++)keys[i]=new Input{type=1,code=s[offset+i/2],flags=4+2*(i%2)};
            if(SendInput((uint)keys.Length,keys,40)!=keys.Length)return false;
            offset+=count;
            if(offset<s.Length)await Task.Delay(8);
        }
        return true;
    }
    static int TestTyping(string path){
        string expected=File.ReadAllText(path).Trim();
        int code=1;
        using(var form=new Form{Text="Flow insertion check",Width=600,Height=200,TopMost=true,StartPosition=FormStartPosition.CenterScreen})
        using(var field=new TextBox{Multiline=true,Dock=DockStyle.Fill}){
            form.Controls.Add(field);
            form.Shown+=async(o,e)=>{
                form.Activate();field.Focus();
                await Task.Delay(180);
                var timer=Stopwatch.StartNew();
                bool sent=await TypeText(expected,form.Handle,()=>!field.Focused);
                await Task.Delay(120);
                code=!sent?2:field.Text==expected?0:3;
                File.WriteAllText(path+".typed",String.Format("{0} characters, exact match = {1}, elapsed {2} ms",field.Text.Length,code==0,timer.ElapsedMilliseconds));
                form.Close();
            };
            Application.Run(form);
        }
        return code;
    }
    static Process Preload(){
        var info=new ProcessStartInfo(File.Exists(@"runtime\python.exe")?@"runtime\python.exe":@"runtime\Scripts\python.exe","-I -B worker.py"){
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8};
        return Process.Start(info);
    }
    static string Recognize(byte[] audio,Process preparedWorker=null){
        using(var p=preparedWorker??Preload()){
            var err=p.StandardError.ReadToEndAsync();var output=p.StandardOutput.ReadToEndAsync();
            p.StandardInput.BaseStream.Write(audio,0,audio.Length);p.StandardInput.Close();
            if(!p.WaitForExit(90000)){p.Kill();throw new Exception("Transcription timed out.");}
            if(p.ExitCode!=0)throw new Exception("Phonon failed. "+err.Result.Trim().Split('\n')[err.Result.Trim().Split('\n').Length-1]);
            return output.Result.Trim();
        }
    }
    [STAThread] static void Main(string[] args){
        Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
        prefs=Preferences.Load();lastEngine=LastStatus();
        if(args.Length==1 && args[0]=="--desktop"){Shortcut(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));return;}
#if TEST
        if(args.Length==1 && args[0]=="--verify-qwen"){Environment.ExitCode=ValidQwen(advancedPath)?0:1;return;}
        if(args.Length==3 && args[0]=="--model-test"){
            try{
                var c=prefs.Copy();
                c.Mode=(Quality)Enum.Parse(typeof(Quality),args[1]);
                var pick=Pick(c,FreeMiB(),0,Environment.ProcessorCount);
                using(var model=new Editor(pick)){
                    System.Threading.Thread.Sleep(2000);
                    var sw=Stopwatch.StartNew();
                    string value=model.Apply(File.ReadAllText(args[2]).Trim());
                    File.WriteAllLines(args[2]+".result",new[]{pick.Label,sw.ElapsedMilliseconds.ToString(),value});
                    if(model.UsedOriginal){File.WriteAllText(args[2]+".reason",model.Reason);Environment.ExitCode=2;}
                }
            }catch(Exception ex){File.WriteAllText(args[2]+".result",ex.ToString());Environment.ExitCode=1;}
            return;
        }
        if(args.Length==1 && args[0]=="--import-test"){
            var src=Path.GetFullPath(lightPath);
            var temp=Path.Combine(Path.GetTempPath(),"Flow-"+Guid.NewGuid().ToString("N"));
            var cwd=Environment.CurrentDirectory;
            Directory.CreateDirectory(temp);
            string imported=Path.Combine(temp,"models","edit.gguf");
            try{
                Directory.SetCurrentDirectory(temp);
                var c=new Preferences();c.Advanced=SettingsWindow.Install(src);c.Mode=Quality.Advanced;c.Save();
                c=Preferences.Load();
                var p=Pick(c,5000,10,12);
                if(Path.GetFullPath(p.Path)!=imported || !p.Advanced)Environment.ExitCode=1;
                Directory.SetCurrentDirectory(cwd);
                p.Path=imported;p.Prompt=LightPrompt;
                using(var editor=new Editor(p)){
                    string text=editor.Apply("Order 15, no, 50 units.");
                    if(editor.UsedOriginal || !text.Contains("50"))Environment.ExitCode=2;
                }
            }finally{
                Directory.SetCurrentDirectory(cwd);
                File.Delete(imported);File.Delete(Path.Combine(temp,prefPath));
                Directory.Delete(Path.Combine(temp,"models"));Directory.Delete(temp);
            }
            return;
        }
        if(args.Length==1 && args[0]=="--route-test"){
            if(ShouldAdvance(1900,10,16,1222)||ShouldAdvance(8000,85,16,1222)||ShouldAdvance(8000,10,4,1222)||
              !ShouldAdvance(5000,25,16,1222))Environment.ExitCode=1;
            return;
        }
        if(args.Length==3 && args[0]=="--check-edit"){
            string source=File.ReadAllText(args[1]).Trim();
            var candidate=File.ReadAllText(args[2]).Trim();
            File.WriteAllText(args[2]+".checked",CheckedEdit(source,candidate));
            return;
        }
        if(args.Length==2 && args[0]=="--preload-test"){
            try{
                var audio=File.ReadAllBytes(args[1]);
                using(var p=Preload()){
                    int duration=audio.Length/32;
                    System.Threading.Thread.Sleep(Math.Min(duration,warmDelay));
                    bool early=duration>=warmDelay && CanOverlap();
                    var watch=Stopwatch.StartNew();
                    using(var editor=early?new Editor():null){
                        if(duration>warmDelay)System.Threading.Thread.Sleep(Math.Max(0,duration-warmDelay-(int)watch.ElapsedMilliseconds));
                        watch.Restart();
                        var transcription=Task.Run(()=>Recognize(audio,p));
                        using(var late=!early && CanOverlap()?new Editor():null){
                            var raw=transcription.GetAwaiter().GetResult();
                            var speech=watch.ElapsedMilliseconds;
                            var ed=editor??late;
                            var result=raw.Length==0?"":ed==null?Clean(raw):ed.Apply(raw);
                            File.WriteAllLines(args[1]+".timed",new string[]{speech.ToString(),watch.ElapsedMilliseconds.ToString(),raw,result});
                        }
                    }
                }
            }catch(Exception ex){File.WriteAllText(args[1]+".timed",ex.ToString());Environment.ExitCode=1;}
            return;
        }
        if(args.Length==2 && (args[0]=="--clean-test" || args[0]=="--pipeline-test")){
            try{
                string input=args[0]=="--pipeline-test"?Recognize(File.ReadAllBytes(args[1])):File.ReadAllText(args[1]).Trim();
                using(var editor=new Editor()){
                    var output=input.Length==0?"":editor.Apply(input);
                    File.WriteAllText(args[1]+".out",output);
                    if(editor.UsedOriginal)Environment.ExitCode=2;
                }
            } catch(Exception ex){File.WriteAllText(args[1]+".out",ex.ToString());Environment.ExitCode=1;}
            return;
        }
        if(args.Length==2 && args[0]=="--test"){
            File.WriteAllText(args[1]+".txt",Recognize(File.ReadAllBytes(args[1])));return;
        }
#endif
        if(args.Length==1 && args[0]=="--enable-startup"){Startup(true);return;}
        if(args.Length==1 && args[0]=="--probe"){
            bool ok=RegisterHotKey(IntPtr.Zero,1,0x4002,32);
            if(ok) UnregisterHotKey(IntPtr.Zero,1);
            Environment.ExitCode=ok?0:1;
            return;
        }
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        if(args.Length==1 && args[0]=="--icon"){ExportIcon();return;}
#if TEST
        if(args.Length==2 && args[0]=="--insert-test"){
            Environment.ExitCode=TestTyping(args[1]);return;
        }
        if(args.Length==2 && args[0]=="--preview"){Preview(args[1]);return;}
        if(args.Length==1 && args[0]=="--query"){
            IntPtr h;var f=new Format{tag=1,channels=1,rate=16000,bytes=32000,align=2,bits=16};
            Environment.ExitCode=waveInOpen(out h,-1,ref f,IntPtr.Zero,IntPtr.Zero,1);return;
        }
#endif
        using(var app=new Flow()){
#if TEST
            if(args.Length==2 && args[0]=="--optimized-test"){
                var audio=File.ReadAllBytes(args[1]);
                prefs.Mode=Quality.Optimized;
                app.BeginSample();app.time.Restart();
                using(var p=Preload()){
                    int length=audio.Length/32;
                    System.Threading.Thread.Sleep(Math.Min(length,warmDelay));
                    if(length>=warmDelay)app.PrepareEditor(false);
                    if(length>=5000){
                        System.Threading.Thread.Sleep(Math.Max(0,5000-(int)app.time.ElapsedMilliseconds));
                        app.PrepareEditor(false);
                    }
                    System.Threading.Thread.Sleep(Math.Max(0,length-(int)app.time.ElapsedMilliseconds));
                    var sw=Stopwatch.StartNew();
                    var task=Task.Run(()=>Recognize(audio,p));
                    app.PrepareEditor(true);
                    string raw=task.GetAwaiter().GetResult();
                    if(app.warming==null)app.warming=new Editor(app.chosen);
                    var clean=app.warming.Apply(raw);
                    File.WriteAllLines(args[1]+".optimized",new[]{app.warming.Description,sw.ElapsedMilliseconds.ToString(),raw,clean});
                    if(app.warming.UsedOriginal)Environment.ExitCode=2;
                    app.CancelPreload();
                }
                app.tray.Dispose();return;
            }
            if(args.Length==1 && args[0]=="--settings-test"){
                using(var w=new SettingsWindow(1.25f)){
                    w.Show();Application.DoEvents();
                    using(var b=new Bitmap(w.Width,w.Height)){w.DrawToBitmap(b,w.ClientRectangle);b.Save("../work/settings.png");}
                    w.Hide();
                }
                app.tray.Dispose();return;
            }
            if(args.Length==1 && args[0]=="--panel-test"){
                using(var test=new TrayPanel(app)){
                    test.Open(); Application.DoEvents();
                    if(!test.Visible)Environment.ExitCode=1;
                    using(var b=new Bitmap(test.Width,test.Height)){test.DrawToBitmap(b,test.ClientRectangle);b.Save("../work/panel.png");}
                    test.Hide();
                }
                app.tray.Dispose();return;
            }
            if(args.Length==1 && args[0]=="--bar-test"){
                var controller=app.Handle;
                app.target=GetForegroundWindow();
                for(int run=0;run<2;run++){
                    app.time.Restart();
                    for(int i=0;i<3;i++){
                        app.Badge((Phase)i);
                        long initialFrame=app.nextFrame;
                        if(run==1){
                            app.bar.Hide();
                            app.bar.Location=new Point(-20000,-20000);
                        }
                        app.tick.Start();
                        for(int j=0;j<15;j++){
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(25);
                        }
                        if(app.nextFrame<=initialFrame || !app.bar.Visible || !IsWindowVisible(app.bar.Handle)
                            || !Screen.FromHandle(app.target).WorkingArea.Contains(app.bar.Bounds)
                            || app.Handle!=controller || GetForegroundWindow()!=app.target)Environment.ExitCode=1;
                    }
                    app.tick.Stop();app.CloseBar();
                }
                app.tray.Dispose();return;
            }
#endif
            bool first;
            using(var show=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,@"Local\Flow.Dictation.64f4974c",out first)){
            if(!first){
                if(args.Length==0)show.Set();
                if(args.Length==1 && args[0]=="--settings"){
                    try{using(var ev=System.Threading.EventWaitHandle.OpenExisting(@"Local\Flow.Settings.64f4974c"))ev.Set();}
                    catch(System.Threading.WaitHandleCannotBeOpenedException){show.Set();}
                }
                return;
            }
            if(!RegisterHotKey(app.Handle,1,0x4002,32)){MessageBox.Show("Ctrl + Space is already in use. Check whether Flow is running.");return;}
            app.tray.Visible=true;
            using(var config=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,@"Local\Flow.Settings.64f4974c")){
            var configureRequest=System.Threading.ThreadPool.RegisterWaitForSingleObject(config,(o,t)=>{
                try{app.BeginInvoke((Action)(()=>OpenSettings(app)));}catch(InvalidOperationException){}
            },null,-1,false);
            if(args.Length==1 && args[0]=="--settings")app.BeginInvoke((Action)(()=>OpenSettings(app)));
            var request=System.Threading.ThreadPool.RegisterWaitForSingleObject(show,(o,t)=>{
                try{app.BeginInvoke((Action)(()=>app.OpenPanel(false)));}catch(InvalidOperationException){}
            },null,-1,false);
            if(args.Length==0)app.BeginInvoke((Action)(()=>app.OpenPanel(false)));
            Application.Run();
            request.Unregister(null);configureRequest.Unregister(null);
            }
            }
            app.tick.Stop();app.CancelPreload();app.Release();app.CloseBar();UnregisterHotKey(app.Handle,1);if(app.panel!=null)app.panel.Dispose();app.tray.Dispose();
        }
    }
}







