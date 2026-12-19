// TTS-Rust Studio — Windows native UI for the unmodified VieNeu engine.
// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("TTS-Rust Studio")]
[assembly: System.Reflection.AssemblyProduct("TTS-Rust Studio")]
[assembly: System.Reflection.AssemblyCompany("TTS-Rust")]
[assembly: System.Reflection.AssemblyVersion("0.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.1.0.0")]

internal static class Program {
    [STAThread] static int Main(string[] args) {
        if (args.Contains("--self-test")) return Checks.Run();
        if (args.Contains("--model-smoke")) return Checks.ModelSmoke();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using (var mutex = new Mutex(true, @"Local\TTSRustStudio_0_1", out first)) {
            if (!first) { MessageBox.Show("TTS-Rust Studio đang mở.", "TTS-Rust"); return 0; }
            using (var form = new Studio()) {
                if (args.Contains("--ui-smoke")) {
                    var timer = new System.Windows.Forms.Timer { Interval = 1200 };
                    timer.Tick += (s,e) => { timer.Stop(); timer.Dispose(); form.Close(); };
                    form.Shown += (s,e) => timer.Start();
                }
                Application.Run(form);
            }
        }
        return 0;
    }
}
internal sealed class Studio : Form {
    static readonly Color Ink=Color.FromArgb(18,31,45), Sub=Color.FromArgb(83,100,114),
        Accent=Color.FromArgb(0,112,106), Paper=Color.FromArgb(244,247,249);
    static readonly string[] Voices = {
        "Hải Đăng · Nam · Bắc|hai_dang","Trúc Ly · Nữ · Bắc|truc_ly","Thiện Minh · Nam · Bắc|thien_minh",
        "Mai Anh · Nữ · Bắc|mai_anh","Thùy Dung · Nữ · Nam|thuy_dung","Thiền Tâm Đức · Nam · Bắc|thien_tam_duc",
        "Ngọc Huyền · Nữ · Bắc|ngoc_huyen","Quang Sơn · Nam · Trung|quang_son","Ngọc Trân · Nữ · Trung|ngoc_tran",
        "Adam bựa · Nam · Bắc|adam_bua","Adam · Nam · Nam|adam","Kim Thanh · Nữ · Nam|kim_thanh",
        "Minh Triết · Nam · Nam|minh_triet","Minh Đức · Nam · Bắc|minh_duc","Mỹ Duyên · Nữ · Nam|my_duyen",
        "Ngọc Linh · Nữ · Bắc|ngoc_linh","Phạm Tuyên · Nam · Bắc|pham_tuyen","Quốc Tuấn · Nam · Bắc|quoc_tuan",
        "Quỳnh Anh · Nữ · Bắc|quynh_anh","Thanh Bình · Nam · Bắc|thanh_binh","Thái Sơn · Nam · Nam|thai_son",
        "Thục Đoan · Nữ · Nam|thuc_doan","Xuân Vĩnh · Nam · Bắc|xuan_vinh","Đoan Trang · Nữ · Bắc|doan_trang","Đức Trí · Nam · Nam|duc_tri"
    };
    readonly string home = AppDomain.CurrentDomain.BaseDirectory;
    readonly string sessionDir;
    readonly TextBox script = new TextBox(), log = new TextBox();
    readonly ComboBox voice = new ComboBox();
    readonly Label state = new Label(), chars = new Label(), result = new Label();
    readonly Button prepare, synth, cancel, play, save, stop, open, clear, selectRef;
    readonly CheckBox useRef = new CheckBox();
    readonly Label refName = new Label();
    readonly ProgressBar progress = new ProgressBar();
    readonly SoundPlayer player = new SoundPlayer();
    readonly Engine engine;
    string current = "", reference = "";
    bool busy, closing;
    CancellationTokenSource cts;
    public Studio() {
        Text="TTS-Rust Studio"; Font=new Font("Segoe UI",10f); ForeColor=Ink; BackColor=Paper;
        StartPosition=FormStartPosition.CenterScreen; MinimumSize=new Size(820,710); Size=new Size(1000,810);
        AutoScaleMode=AutoScaleMode.Dpi;
        Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        sessionDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TTS-Rust","Sessions",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sessionDir);
        engine=new Engine(home);
        var root=new TableLayoutPanel { Dock=DockStyle.Fill,Padding=new Padding(24),ColumnCount=1,RowCount=6,BackColor=Paper };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,78));
        root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,110));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,58));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,88));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,87));
        Controls.Add(root);
        var head=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=2,Margin=new Padding(0)};
        head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,260));
        head.RowStyles.Add(new RowStyle(SizeType.Absolute,43));head.RowStyles.Add(new RowStyle(SizeType.Absolute,29));
        head.Controls.Add(Label("TTS-Rust Studio",23,Ink,true),0,0);
        head.Controls.Add(Label("VieNeu v3 Turbo  •  CPU / 48 kHz",10,Sub,false),0,1);
        state.Dock=DockStyle.Fill;state.TextAlign=ContentAlignment.MiddleRight;state.ForeColor=Accent;state.Font=new Font(Font,FontStyle.Bold);head.Controls.Add(state,1,0);
        head.Controls.Add(Label("Windows  •  v0.1.0",10,Sub,false),1,1);
        root.Controls.Add(head,0,0);
        var editor=new TableLayoutPanel { Dock=DockStyle.Fill, BackColor=Color.White,Padding=new Padding(17),ColumnCount=1,RowCount=3,Margin=new Padding(0,0,0,10)};
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute,32));editor.RowStyles.Add(new RowStyle(SizeType.Percent,100));editor.RowStyles.Add(new RowStyle(SizeType.Absolute,38));
        editor.Controls.Add(Label("Văn bản tiếng Việt",12,Ink,true),0,0);
        script.Multiline=true;script.AcceptsReturn=true;script.ScrollBars=ScrollBars.Vertical;script.Dock=DockStyle.Fill;script.MaxLength=6000;
        script.Font=new Font("Segoe UI",13);script.BorderStyle=BorderStyle.FixedSingle;script.Text="Xin chào! Đây là TTS-Rust Studio, giọng đọc tiếng Việt tự nhiên.";
        editor.Controls.Add(script,0,1);
        var editActions=Flow();open=Btn("Mở TXT",false,()=>OpenTxt());clear=Btn("Xóa",false,()=>script.Clear());
        editActions.Controls.Add(open);editActions.Controls.Add(clear);chars.AutoSize=true;chars.ForeColor=Sub;chars.Padding=new Padding(12,9,0,0);editActions.Controls.Add(chars);editor.Controls.Add(editActions,0,2);
        root.Controls.Add(editor,0,1);
        script.TextChanged+=(s,e)=>Count();Count();
        var options=new TableLayoutPanel {Dock=DockStyle.Fill,BackColor=Color.White,Padding=new Padding(13),ColumnCount=2,RowCount=2,Margin=new Padding(0,0,0,10)};
        options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        options.RowStyles.Add(new RowStyle(SizeType.Absolute,26));options.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        options.Controls.Add(Label("Giọng dựng sẵn · 25 lựa chọn",10,Ink,true),0,0);
        voice.DropDownStyle=ComboBoxStyle.DropDownList;voice.Dock=DockStyle.Top;
        voice.Items.AddRange(Voices.Select(v=>v.Split('|')[0]).Cast<object>().ToArray());voice.SelectedIndex=0;options.Controls.Add(voice,0,1);
        useRef.Text="Nhân bản giọng (WAV được phép sử dụng)";useRef.AutoSize=true;useRef.Dock=DockStyle.Fill;options.Controls.Add(useRef,1,0);
        var refFlow=Flow();selectRef=Btn("Chọn WAV",false,()=>PickReference());refFlow.Controls.Add(selectRef);
        refName.Text="Chưa chọn";refName.AutoEllipsis=true;refName.Width=180;refName.Height=34;refName.TextAlign=ContentAlignment.MiddleLeft;refFlow.Controls.Add(refName);options.Controls.Add(refFlow,1,1);
        useRef.CheckedChanged+=(s,e)=>UpdateControls();root.Controls.Add(options,0,2);
        var actions=Flow();prepare=Btn("Chuẩn bị AI",false,async()=>await Prepare());synth=Btn("Tạo giọng đọc",true,async()=>await Render());
        cancel=Btn("Hủy tác vụ",false,()=>Cancel());actions.Controls.Add(prepare);actions.Controls.Add(synth);actions.Controls.Add(cancel);
        progress.Width=180;progress.Height=23;progress.Margin=new Padding(8,9,0,0);actions.Controls.Add(progress);root.Controls.Add(actions,0,3);
        var audio=new TableLayoutPanel {Dock=DockStyle.Fill,BackColor=Color.White,Padding=new Padding(12),ColumnCount=1,RowCount=2,Margin=new Padding(0,0,0,10)};
        audio.RowStyles.Add(new RowStyle(SizeType.Absolute,22));audio.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        result.Text="Chưa có âm thanh";result.Dock=DockStyle.Fill;result.ForeColor=Sub;audio.Controls.Add(result,0,0);
        var audioActions=Flow();play=Btn("Nghe",true,()=>TryUi(()=> {player.SoundLocation=current;player.Play();}));
        stop=Btn("Dừng nghe",false,()=>player.Stop());save=Btn("Lưu WAV",false,()=>SaveWav());audioActions.Controls.Add(play);audioActions.Controls.Add(stop);audioActions.Controls.Add(save);audio.Controls.Add(audioActions,0,1);root.Controls.Add(audio,0,4);
        log.Multiline=true;log.ReadOnly=true;log.ScrollBars=ScrollBars.Vertical;log.Dock=DockStyle.Fill;log.BackColor=Color.White;log.ForeColor=Sub;log.Font=new Font("Consolas",9);
        root.Controls.Add(log,0,5);
        Log("Dữ liệu nằm trên PC; không mở máy chủ mạng. Lần đầu cần Internet để tải trọng số.");
        UpdateControls();
        FormClosing+=(s,e)=>{ closing=true; Cancel(); engine.Dispose(); player.Stop();player.Dispose();
            if (!busy) Clean(sessionDir); };
    }
    static Label Label(string text,float size,Color color,bool bold) {
        return new Label {Text=text,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=color,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular)};
    }
    static FlowLayoutPanel Flow(){return new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,AutoScroll=true,Margin=new Padding(0)};}
    Button Btn(string text,bool primary,Action action){
        var b=new Button{Text=text,AutoSize=true,MinimumSize=new Size(90,34),Height=34,Padding=new Padding(9,0,9,0),FlatStyle=FlatStyle.Flat,Margin=new Padding(0,3,8,3),BackColor=primary?Accent:Color.White,ForeColor=primary?Color.White:Ink,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderColor=primary?Accent:Color.FromArgb(205,218,223); b.Click+=(s,e)=>action();return b;
    }
    void Count(){chars.Text=script.TextLength+" / 6.000 ký tự";}
    void Log(string msg){if(closing||IsDisposed)return; if(InvokeRequired){try{BeginInvoke(new Action<string>(Log),msg);}catch(InvalidOperationException){}return;} if(log.TextLength>18000)log.Clear(); log.AppendText(DateTime.Now.ToString("HH:mm:ss")+"  "+msg+Environment.NewLine);}
    void SetProgress(int done,int total){if(closing||IsDisposed)return;if(InvokeRequired){try{BeginInvoke(new Action<int,int>(SetProgress),done,total);}catch(InvalidOperationException){}return;}progress.Style=ProgressBarStyle.Continuous;progress.Maximum=Math.Max(total,1);progress.Value=Math.Min(done,total);}
    void UpdateControls(){
        bool ready=engine.Ready;state.Text=busy?"Đang xử lý…":ready?"● AI sẵn sàng":"○ Chưa tải model";
        prepare.Enabled=!busy&&!ready;synth.Enabled=!busy;cancel.Enabled=busy;voice.Enabled=!busy&&!useRef.Checked;script.ReadOnly=busy;useRef.Enabled=!busy;selectRef.Enabled=!busy&&useRef.Checked;
        open.Enabled=clear.Enabled=!busy;play.Enabled=save.Enabled=!busy&&File.Exists(current);stop.Enabled=!busy&&File.Exists(current);
    }
    void TryUi(Action action){try{action();}catch(Exception ex){Log(ex.Message);MessageBox.Show(ex.Message,"TTS-Rust",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
    void OpenTxt(){TryUi(()=>{using(var d=new OpenFileDialog{Filter="Văn bản UTF-8|*.txt"})if(d.ShowDialog(this)==DialogResult.OK){if(new FileInfo(d.FileName).Length>100000)throw new IOException("Tệp quá lớn.");var t=File.ReadAllText(d.FileName,new UTF8Encoding(false,true));if(t.Length>script.MaxLength)throw new IOException("Tối đa 6.000 ký tự mỗi lượt.");script.Text=t;}});}
    void PickReference(){using(var d=new OpenFileDialog{Filter="WAV|*.wav"})if(d.ShowDialog(this)==DialogResult.OK){reference=d.FileName;refName.Text=Path.GetFileName(reference);}}
    void SaveWav(){TryUi(()=>{using(var d=new SaveFileDialog{Filter="WAV 48 kHz|*.wav",DefaultExt="wav",FileName="tts-rust.wav"})if(d.ShowDialog(this)==DialogResult.OK){File.Copy(current,d.FileName,true);Log("Đã lưu: "+d.FileName);}});}
    void Cancel(){if(cts!=null)cts.Cancel();engine.Stop();}
    bool ConfirmDownload(){return MessageBox.Show(this,"Lần đầu cần tải model VieNeu v3 Turbo và codec từ nguồn chính thức. Dung lượng trọng số lớn (có thể trên 1 GB). Không cần tài khoản. Sau đó tổng hợp offline.\n\nBạn có muốn tải ngay?","Chuẩn bị AI",MessageBoxButtons.YesNo,MessageBoxIcon.Information)==DialogResult.Yes;}
    async Task Prepare(){ if(busy||engine.Ready||!ConfirmDownload())return;await RunJob(token=>engine.Download(token,Log)); }
    async Task Render(){
        if(busy)return;
        var text=script.Text.Trim();
        if(text.Length==0){MessageBox.Show(this,"Nhập văn bản cần đọc.");return;}
        if(text.Contains("<|")||text.Contains("|>")){MessageBox.Show(this,"Văn bản có ký hiệu điều khiển nội bộ không hợp lệ.");return;}
        var refFile=useRef.Checked?reference:null;
        if(useRef.Checked && (!File.Exists(refFile)||MessageBox.Show(this,"Xác nhận bạn sở hữu giọng hoặc có sự đồng ý của người nói để nhân bản.","Quyền sử dụng giọng",MessageBoxButtons.YesNo)!=DialogResult.Yes))return;
        if(!engine.Ready&&!ConfirmDownload())return;
        var id=Voices[voice.SelectedIndex].Split('|')[1];var dir=Path.Combine(sessionDir,Guid.NewGuid().ToString("N"));
        await RunJob(token=>{
            if(!engine.Ready)engine.Download(token,Log);
            Directory.CreateDirectory(dir);
            try {
                var scenes=Checks.Split(text);engine.Generate(dir,id,refFile,scenes,token,Log,SetProgress);
                token.ThrowIfCancellationRequested();Checks.JoinWav(dir,scenes.Count,Path.Combine(dir,"result.wav"));
            } catch {Clean(dir);throw;}
        },()=>{ player.Stop(); if(File.Exists(current))Clean(Path.GetDirectoryName(current));current=Path.Combine(dir,"result.wav");result.Text="WAV PCM 16-bit · mono · 48 kHz · "+(new FileInfo(current).Length/1024)+" KiB";Log("Hoàn tất. Chọn Nghe hoặc Lưu WAV.");});
    }
    async Task RunJob(Action<CancellationToken> job,Action done=null){
        if(busy)return;busy=true;cts=new CancellationTokenSource();var token=cts.Token;player.Stop();progress.Style=ProgressBarStyle.Marquee;UpdateControls();
        try{await Task.Run(()=>job(token),token);if(!closing&&!token.IsCancellationRequested&&done!=null)done();}
        catch(Exception ex){if(!closing){Log(token.IsCancellationRequested?"Đã hủy tác vụ.":ex.Message);if(!token.IsCancellationRequested)MessageBox.Show(this,ex.Message,"Tác vụ chưa hoàn tất",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
        finally{busy=false;cts.Dispose();cts=null;if(!closing){progress.Style=ProgressBarStyle.Continuous;progress.Value=0;UpdateControls();}else Clean(sessionDir);}
    }
    static void Clean(string path){try{Directory.Delete(path,true);}catch(IOException){}catch(UnauthorizedAccessException){}}
}

internal sealed class Engine : IDisposable {
    readonly string home, exe, ort;
    readonly object gate=new object();
    Process active;
    public Engine(string path){home=path;exe=Path.Combine(home,"vieneu.exe");ort=Path.Combine(home,"runtime","onnxruntime.dll");}
    internal static readonly string[] Required={
        "models/sea_g2p.bin","models/voices_v3_turbo.json","models/vieneu-tts-v3-turbo/config.json","models/vieneu-tts-v3-turbo/denoiser.onnx","models/vieneu-tts-v3-turbo/speaker_encoder.onnx",
        "models/vieneu-tts-v3-turbo/onnx_update/config.json","models/vieneu-tts-v3-turbo/onnx_update/tokenizer.json","models/vieneu-tts-v3-turbo/onnx_update/vieneu_acoustic_cached.onnx",
        "models/vieneu-tts-v3-turbo/onnx_update/vieneu_backbone_shared.data","models/vieneu-tts-v3-turbo/onnx_update/vieneu_decode_step.onnx","models/vieneu-tts-v3-turbo/onnx_update/vieneu_prefill.onnx","models/vieneu-tts-v3-turbo/onnx_update/vieneu_v3_heads.npz",
        "models/moss-audio-tokenizer-nano/codec_browser_onnx_meta.json","models/moss-audio-tokenizer-nano/moss_audio_tokenizer_decode_full.onnx","models/moss-audio-tokenizer-nano/moss_audio_tokenizer_decode_shared.data",
        "models/moss-audio-tokenizer-nano/moss_audio_tokenizer_decode_step.onnx","models/moss-audio-tokenizer-nano/moss_audio_tokenizer_encode.data","models/moss-audio-tokenizer-nano/moss_audio_tokenizer_encode.onnx"
    };
    public bool Ready {get{try{
        return File.Exists(exe)&&File.Exists(ort)&&Required.All(s=>{var f=new FileInfo(Path.Combine(home,s));return f.Exists&&f.Length>0;})&&File.Exists(Path.Combine(home,"models","manifest.json"));
    }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}}}
    Process Start(string args,CancellationToken token,bool input,Action<string> log) {
        lock(gate){
            token.ThrowIfCancellationRequested();
            if(!File.Exists(exe)||!File.Exists(ort))throw new IOException("Thiếu Rust/ONNX Runtime. Hãy cài lại bộ cài chính thức.");
            var p=new Process{StartInfo=new ProcessStartInfo{FileName=exe,Arguments=args,WorkingDirectory=home,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=input,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8}};
            // Never run a shell, trust alternate model endpoint, or expose a local HTTP server.
            foreach(string key in p.StartInfo.EnvironmentVariables.Keys.Cast<string>().ToArray())if(key.StartsWith("VIENEU_",StringComparison.OrdinalIgnoreCase)||key.Equals("HF_TOKEN",StringComparison.OrdinalIgnoreCase)||key.Equals("HF_ENDPOINT",StringComparison.OrdinalIgnoreCase))p.StartInfo.EnvironmentVariables.Remove(key);
            p.StartInfo.EnvironmentVariables["ORT_DYLIB_PATH"]=ort;
            p.ErrorDataReceived+=(s,e)=>{if(!String.IsNullOrWhiteSpace(e.Data))log(e.Data);};
            try{p.Start();active=p;p.BeginErrorReadLine();return p;}catch{p.Dispose();active=null;throw;}
        }
    }
    // Home always comes from the trusted installed executable directory and is the working directory.
    public void Download(CancellationToken token,Action<string> log){
        log("Đang tải model base và codec (không tải CUDA hoặc checkpoint gated)...");
        Directory.CreateDirectory(Path.Combine(home,"models"));
        using(var p=Start("download --home . --model base --ort none --hf-endpoint https://huggingface.co",token,false,log)){
            try{p.StandardOutput.ReadToEnd();p.WaitForExit();token.ThrowIfCancellationRequested();if(p.ExitCode!=0||!Ready)throw new IOException("Tải model chưa hoàn tất. Kiểm tra Internet và dung lượng đĩa, sau đó thử lại.");}
            finally{Finish(p);}
        }
        log("Model và codec đã sẵn sàng.");
    }
    public void Generate(string dir,string voice,string reference,List<string> scenes,CancellationToken token,Action<string> log,Action<int,int> progress){
        var json=new JavaScriptSerializer{MaxJsonLength=1000000};
        var req=new Dictionary<string,object>{{"id",Guid.NewGuid().ToString("N")},{"directory",dir},{"voice",voice},{"stream",false},{"scenes",scenes.Select(s=>new {narration=s}).ToArray()}};
        if(reference!=null)req.Add("referenceAudio",reference);
        using(var p=Start("worker --home . --cpu --model base --idle-timeout 20",token,true,log)){
            try{
                var bytes=new UTF8Encoding(false).GetBytes(json.Serialize(req)+"\n");p.StandardInput.BaseStream.Write(bytes,0,bytes.Length);p.StandardInput.BaseStream.Flush();p.StandardInput.Close();
                bool complete=false;int count=0;string line;
                while((line=p.StandardOutput.ReadLine())!=null){
                    token.ThrowIfCancellationRequested();
                    Dictionary<string,object> ev;
                    try{ev=json.Deserialize<Dictionary<string,object>>(line);}catch(ArgumentException){continue;}catch(InvalidOperationException){continue;}
                    if(ev==null||!ev.ContainsKey("event")||!ev.ContainsKey("id")||!Equals(ev["id"],req["id"]))continue;
                    string kind=Convert.ToString(ev["event"]);
                    if(kind=="error")throw new IOException(Convert.ToString(ev["message"]));
                    if(kind=="loading")log("Đang nạp mô hình vào RAM…");
                    if(kind=="loaded")log("Model đã nạp · CPU");
                    if(kind=="scene"){progress(++count,scenes.Count);log("Đã tổng hợp "+count+"/"+scenes.Count+" đoạn.");}
                    if(kind=="complete")complete=true;
                }
                p.WaitForExit();token.ThrowIfCancellationRequested();if(p.ExitCode!=0||!complete||count!=scenes.Count)throw new IOException("Rust worker chưa hoàn tất. Xem nhật ký.");
            }finally{Finish(p);}
        }
    }
    void Finish(Process p){lock(gate){if(active==p)active=null;try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}}}
    public void Stop(){lock(gate){if(active!=null)try{if(!active.HasExited)active.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}}}
    public void Dispose(){Stop();}
}

internal static class Checks {
    public static List<string> Split(string text){
        var result=new List<string>();
        text=text.Trim();
        while(text.Length>500){
            int cut=text.LastIndexOfAny(new[]{' ','\n','\r','\t','.','!','?',';',','},499,350);
            if(cut<0)cut=500;else cut++;
            if(cut<text.Length&&Char.IsHighSurrogate(text[cut-1]))cut--;
            var part=text.Substring(0,cut).Trim();if(part.Length>0)result.Add(part);
            text=text.Substring(cut).TrimStart();
        }
        if(text.Length>0)result.Add(text);return result;
    }
    public static void JoinWav(string dir,int count,string dest){
        using(var output=new BinaryWriter(File.Create(dest))){
            WriteHeader(output,0);int length=0;
            for(int i=0;i<count;i++){
                using(var reader=new BinaryReader(File.OpenRead(Path.Combine(dir,"scene-"+i+".wav")))){
                    if(ReadId(reader)!="RIFF")throw new IOException("WAV không hợp lệ.");reader.ReadUInt32();if(ReadId(reader)!="WAVE")throw new IOException("WAV không hợp lệ.");
                    bool fmt=false,data=false;
                    while(reader.BaseStream.Position+8<=reader.BaseStream.Length){
                        var id=ReadId(reader);uint size=reader.ReadUInt32();long end=reader.BaseStream.Position+size;
                        if(end>reader.BaseStream.Length)throw new IOException("WAV bị thiếu dữ liệu.");
                        if(id=="fmt "){
                            if(size<16||reader.ReadUInt16()!=1||reader.ReadUInt16()!=1||reader.ReadUInt32()!=48000||reader.ReadUInt32()!=96000||reader.ReadUInt16()!=2||reader.ReadUInt16()!=16)throw new IOException("WAV không phải PCM mono 48 kHz 16-bit.");
                            fmt=true;
                        }else if(id=="data"){
                            if(!fmt||data||size==0||size%2!=0)throw new IOException("WAV dữ liệu không hợp lệ.");
                            var buffer=new byte[65536];uint remaining=size;while(remaining>0){int n=reader.Read(buffer,0,(int)Math.Min((uint)buffer.Length,remaining));if(n<=0)throw new EndOfStreamException();output.Write(buffer,0,n);remaining-=(uint)n;length=checked(length+n);}data=true;
                        }
                        reader.BaseStream.Position=end+(size%2);
                    }
                    if(!data)throw new IOException("WAV thiếu dữ liệu âm thanh.");
                }
            }
            output.BaseStream.Position=0;WriteHeader(output,length);
        }
    }
    static string ReadId(BinaryReader r){return Encoding.ASCII.GetString(r.ReadBytes(4));}
    static void Id(BinaryWriter w,string s){w.Write(Encoding.ASCII.GetBytes(s));}
    static void WriteHeader(BinaryWriter w,int length){Id(w,"RIFF");w.Write(checked(length+36));Id(w,"WAVE");Id(w,"fmt ");w.Write(16);w.Write((ushort)1);w.Write((ushort)1);w.Write(48000);w.Write(96000);w.Write((ushort)2);w.Write((ushort)16);Id(w,"data");w.Write(length);}
    public static int ModelSmoke(){
        string dir=Path.Combine(Path.GetTempPath(),"tts-model-"+Guid.NewGuid().ToString("N"));
        string home=AppDomain.CurrentDomain.BaseDirectory;
        string report=Path.Combine(home,"model-smoke.log");object sync=new object();
        Action<string> log=s=>{lock(sync)File.AppendAllText(report,s+Environment.NewLine,Encoding.UTF8);};
        try{Directory.CreateDirectory(dir);using(var e=new Engine(home)){
            if(!e.Ready)e.Download(CancellationToken.None,log);
            e.Generate(dir,"hai_dang",null,Split("Xin chào, đây là kiểm thử TTS-Rust."),CancellationToken.None,log,(a,b)=>{});
            string output=Path.Combine(dir,"result.wav");JoinWav(dir,1,output);
            if(new FileInfo(output).Length<=9644)throw new IOException("Inference output too short.");
            File.Copy(output,Path.Combine(home,"model-smoke.wav"),true);log("PASS: mono PCM 16-bit 48000 Hz");
        }return 0;}catch(Exception ex){log(ex.ToString());return 5;}finally{try{Directory.Delete(dir,true);}catch{}}
    }
    public static int Run(){
        string dir=Path.Combine(Path.GetTempPath(),"tts-test-"+Guid.NewGuid().ToString("N"));
        try{Directory.CreateDirectory(dir);var split=Split(new string('a',499)+"😀 "+new string('b',1000));
            if(split.Count<3||split.Any(x=>x.Length>500||Char.IsHighSurrogate(x[x.Length-1])||Char.IsLowSurrogate(x[0])))return 1;
            for(int i=0;i<2;i++)using(var w=new BinaryWriter(File.Create(Path.Combine(dir,"scene-"+i+".wav")))){WriteHeader(w,4);w.Write((short)100);w.Write((short)-100);}
            string dst=Path.Combine(dir,"result.wav");JoinWav(dir,2,dst);
            if(new FileInfo(dst).Length!=52)return 2;
            using(var r=new BinaryReader(File.OpenRead(dst))){r.BaseStream.Position=40;if(r.ReadInt32()!=8)return 3;}
            return 0;
        }catch{return 4;}finally{try{Directory.Delete(dir,true);}catch{}}
    }
}
